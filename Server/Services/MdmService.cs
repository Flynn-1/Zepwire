using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Services;

public class MdmService
{
    private readonly ILogger<MdmService> _logger;

    public MdmService(ILogger<MdmService> logger)
    {
        _logger = logger;
    }

    private static X509KeyStorageFlags GetKeyStorageFlags() =>
        OperatingSystem.IsMacOS()
            ? X509KeyStorageFlags.Exportable
            : X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet;

    public (bool Success, string? Topic, string? Subject, DateTimeOffset? ExpiresAt, string? Error) InspectPushCertificate(byte[] p12Bytes, string? password)
    {
        try
        {
            using var cert = new X509Certificate2(
                p12Bytes,
                password ?? string.Empty,
                GetKeyStorageFlags());

            if (!cert.HasPrivateKey)
            {
                return (false, null, null, null, "The uploaded .p12 file does not contain a private key.");
            }

            var subject = cert.Subject ?? string.Empty;
            string? topic = null;

            // Apple MDM Push Certificates encode the topic as UID=com.apple.mgmt.External.<uuid> or OID 0.9.2342.19200300.100.1.1=...
            var match = Regex.Match(subject, @"(?:UID|0\.9\.2342\.19200300\.100\.1\.1)=([^,/\s]+)", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                topic = match.Groups[1].Value.Trim();
            }

            if (string.IsNullOrEmpty(topic))
            {
                var cnMatch = Regex.Match(subject, @"CN=APSP:([^,/\s]+)", RegexOptions.IgnoreCase);
                if (cnMatch.Success)
                {
                    topic = "com.apple.mgmt.External." + cnMatch.Groups[1].Value.Trim();
                }
            }

            if (string.IsNullOrEmpty(topic))
            {
                var extMatch = Regex.Match(subject, @"(com\.apple\.mgmt\.[A-Za-z0-9.\-]+)", RegexOptions.IgnoreCase);
                if (extMatch.Success)
                {
                    topic = extMatch.Groups[1].Value.Trim();
                }
            }

            return (true, topic, subject, new DateTimeOffset(cert.NotAfter.ToUniversalTime()), null);
        }
        catch (Exception ex)
        {
            return (false, null, null, null, $"Invalid .p12 certificate or password: {ex.Message}");
        }
    }

    public void EnsureIdentityCa(MdmConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.IdentityCaP12Base64) && !string.IsNullOrWhiteSpace(config.IdentityCaPassword))
        {
            return;
        }

        var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=Zepwire MDM Identity CA, O=Zepwire", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));

        var now = DateTimeOffset.UtcNow;
        using var caCert = req.CreateSelfSigned(now.AddDays(-1), now.AddYears(10));
        var p12Bytes = caCert.Export(X509ContentType.Pfx, password);

        config.IdentityCaP12Base64 = Convert.ToBase64String(p12Bytes);
        config.IdentityCaPassword = password;
        config.UpdatedAt = DateTimeOffset.UtcNow;
    }

    public (byte[] ClientP12, string ClientPassword, byte[] CaCertDer) IssueEnrollmentIdentity(MdmConfig config, string orgId)
    {
        EnsureIdentityCa(config);

        var caP12Bytes = Convert.FromBase64String(config.IdentityCaP12Base64!);
        using var caCert = new X509Certificate2(
            caP12Bytes,
            config.IdentityCaPassword,
            GetKeyStorageFlags());

        var clientPassword = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        using var clientRsa = RSA.Create(2048);
        var deviceReq = new CertificateRequest($"CN=Zepwire-MDM-{orgId}-{Guid.NewGuid():N}", clientRsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        deviceReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        deviceReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        deviceReq.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.2") }, false));

        var serial = new byte[16];
        RandomNumberGenerator.Fill(serial);
        serial[0] &= 0x7F;

        var now = DateTimeOffset.UtcNow;
        using var signedCert = deviceReq.Create(caCert, now.AddMinutes(-5), now.AddYears(3), serial);
        using var withKey = signedCert.CopyWithPrivateKey(clientRsa);
        var clientP12 = withKey.Export(X509ContentType.Pfx, clientPassword);
        var caDer = caCert.Export(X509ContentType.Cert);

        return (clientP12, clientPassword, caDer);
    }

    public string BuildEnrollmentProfile(string serverBaseUrl, string orgId, string pushTopic, byte[] clientP12, string clientPassword, byte[] caCertDer)
    {
        var baseUrl = serverBaseUrl.TrimEnd('/');
        var orgParam = Uri.EscapeDataString(orgId ?? string.Empty);
        var checkInUrl = $"{baseUrl}/api/mdm/checkin?orgId={orgParam}";
        var serverUrl = $"{baseUrl}/api/mdm/server?orgId={orgParam}";

        var identityPayloadUuid = Guid.NewGuid().ToString().ToUpperInvariant();
        var caPayloadUuid = Guid.NewGuid().ToString().ToUpperInvariant();
        var mdmPayloadUuid = Guid.NewGuid().ToString().ToUpperInvariant();
        var profileUuid = Guid.NewGuid().ToString().ToUpperInvariant();

        var clientP12B64 = Convert.ToBase64String(clientP12);
        var caDerB64 = Convert.ToBase64String(caCertDer);

        return $"""
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>PayloadContent</key>
    <array>
        <dict>
            <key>PayloadCertificateFileName</key>
            <string>zepwire-ca.cer</string>
            <key>PayloadContent</key>
            <data>{caDerB64}</data>
            <key>PayloadDescription</key>
            <string>Zepwire MDM Identity CA Certificate</string>
            <key>PayloadDisplayName</key>
            <string>Zepwire MDM Identity CA</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm.ca</string>
            <key>PayloadType</key>
            <string>com.apple.security.root</string>
            <key>PayloadUUID</key>
            <string>{caPayloadUuid}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
        </dict>
        <dict>
            <key>Password</key>
            <string>{SecurityElement.Escape(clientPassword)}</string>
            <key>PayloadCertificateFileName</key>
            <string>zepwire-device-identity.p12</string>
            <key>PayloadContent</key>
            <data>{clientP12B64}</data>
            <key>PayloadDescription</key>
            <string>Zepwire MDM Device Identity</string>
            <key>PayloadDisplayName</key>
            <string>Zepwire MDM Device Identity</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm.identity</string>
            <key>PayloadType</key>
            <string>com.apple.security.pkcs12</string>
            <key>PayloadUUID</key>
            <string>{identityPayloadUuid}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
        </dict>
        <dict>
            <key>AccessRights</key>
            <integer>8191</integer>
            <key>CheckInURL</key>
            <string>{SecurityElement.Escape(checkInUrl)}</string>
            <key>CheckOutWhenRemoved</key>
            <true/>
            <key>IdentityCertificateUUID</key>
            <string>{identityPayloadUuid}</string>
            <key>PayloadDescription</key>
            <string>Enrolls this Mac into Zepwire MDM for device management and zero-touch privacy permissions.</string>
            <key>PayloadDisplayName</key>
            <string>Zepwire MDM Enrollment</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm</string>
            <key>PayloadOrganization</key>
            <string>Zepwire</string>
            <key>PayloadType</key>
            <string>com.apple.mdm</string>
            <key>PayloadUUID</key>
            <string>{mdmPayloadUuid}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
            <key>ServerCapabilities</key>
            <array>
                <string>com.apple.mdm.per-user-connections</string>
                <string>com.apple.mdm.bootstraptoken</string>
            </array>
            <key>ServerURL</key>
            <string>{SecurityElement.Escape(serverUrl)}</string>
            <key>SignMessage</key>
            <false/>
            <key>Topic</key>
            <string>{SecurityElement.Escape(pushTopic)}</string>
        </dict>
    </array>
    <key>PayloadDescription</key>
    <string>Install this profile in System Settings to enroll this Mac in Zepwire MDM.</string>
    <key>PayloadDisplayName</key>
    <string>Zepwire MDM</string>
    <key>PayloadIdentifier</key>
    <string>com.zepwire.mdm.profile</string>
    <key>PayloadOrganization</key>
    <string>Zepwire</string>
    <key>PayloadRemovalDisallowed</key>
    <false/>
    <key>PayloadScope</key>
    <string>System</string>
    <key>PayloadType</key>
    <string>Configuration</string>
    <key>PayloadUUID</key>
    <string>{profileUuid}</string>
    <key>PayloadVersion</key>
    <integer>1</integer>
</dict>
</plist>
""";
    }

    public static string BuildPppcProfileXml()
    {
        return """
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>PayloadContent</key>
    <array>
        <dict>
            <key>PayloadDescription</key>
            <string>Grants Full Disk Access, Accessibility, and Screen Recording authorization for Zepwire Agent.</string>
            <key>PayloadDisplayName</key>
            <string>Zepwire Agent Privacy Preferences</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.agent.pppc</string>
            <key>PayloadOrganization</key>
            <string>Zepwire</string>
            <key>PayloadType</key>
            <string>com.apple.TCC.configuration-profile-policy</string>
            <key>PayloadUUID</key>
            <string>7A3B2C1D-8E4F-4A5B-9C6D-1E2F3A4B5C6D</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
            <key>Services</key>
            <dict>
                <key>SystemPolicyAllFiles</key>
                <array>
                    <dict>
                        <key>Allowed</key>
                        <true/>
                        <key>CodeRequirement</key>
                        <string>identifier "com.zepwire.agent"</string>
                        <key>Comment</key>
                        <string>Full Disk Access for Zepwire Agent</string>
                        <key>Identifier</key>
                        <string>com.zepwire.agent</string>
                        <key>IdentifierType</key>
                        <string>bundleID</string>
                        <key>StaticCode</key>
                        <false/>
                    </dict>
                    <dict>
                        <key>Allowed</key>
                        <true/>
                        <key>CodeRequirement</key>
                        <string>identifier "com.zepwire.agent"</string>
                        <key>Comment</key>
                        <string>Full Disk Access for Zepwire Agent executable</string>
                        <key>Identifier</key>
                        <string>/Applications/Zepwire Agent.app/Contents/MacOS/Zepwire_Agent</string>
                        <key>IdentifierType</key>
                        <string>path</string>
                        <key>StaticCode</key>
                        <false/>
                    </dict>
                </array>
                <key>Accessibility</key>
                <array>
                    <dict>
                        <key>Allowed</key>
                        <true/>
                        <key>CodeRequirement</key>
                        <string>identifier "com.zepwire.agent"</string>
                        <key>Comment</key>
                        <string>Accessibility control for Zepwire Agent</string>
                        <key>Identifier</key>
                        <string>com.zepwire.agent</string>
                        <key>IdentifierType</key>
                        <string>bundleID</string>
                        <key>StaticCode</key>
                        <false/>
                    </dict>
                </array>
                <key>ScreenCapture</key>
                <array>
                    <dict>
                        <key>Authorization</key>
                        <string>AllowStandardUserToSetSystemService</string>
                        <key>CodeRequirement</key>
                        <string>identifier "com.zepwire.agent"</string>
                        <key>Comment</key>
                        <string>Allow standard users to enable Screen Recording for Zepwire Agent</string>
                        <key>Identifier</key>
                        <string>com.zepwire.agent</string>
                        <key>IdentifierType</key>
                        <string>bundleID</string>
                        <key>StaticCode</key>
                        <false/>
                    </dict>
                </array>
            </dict>
        </dict>
    </array>
    <key>PayloadDescription</key>
    <string>Grants Full Disk Access and Accessibility for Zepwire Agent on MDM-enrolled Macs.</string>
    <key>PayloadDisplayName</key>
    <string>Zepwire Agent Permissions (PPPC)</string>
    <key>PayloadIdentifier</key>
    <string>com.zepwire.agent.permissions</string>
    <key>PayloadOrganization</key>
    <string>Zepwire</string>
    <key>PayloadRemovalDisallowed</key>
    <false/>
    <key>PayloadScope</key>
    <string>System</string>
    <key>PayloadType</key>
    <string>Configuration</string>
    <key>PayloadUUID</key>
    <string>9E8D7C6B-5A4F-4E3D-2C1B-0A9F8E7D6C5B</string>
    <key>PayloadVersion</key>
    <integer>1</integer>
</dict>
</plist>
""";
    }

    public static string BuildFileVaultProfileXml()
    {
        var fvUuid = Guid.NewGuid().ToString().ToUpperInvariant();
        var escrowUuid = Guid.NewGuid().ToString().ToUpperInvariant();
        var topUuid = Guid.NewGuid().ToString().ToUpperInvariant();

        return $"""
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>PayloadContent</key>
    <array>
        <dict>
            <key>Defer</key>
            <true/>
            <key>Enable</key>
            <string>On</string>
            <key>ForceEnableInSetupAssistant</key>
            <true/>
            <key>ShowRecoveryKey</key>
            <false/>
            <key>UseRecoveryKey</key>
            <true/>
            <key>PayloadDisplayName</key>
            <string>FileVault 2</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm.filevault</string>
            <key>PayloadType</key>
            <string>com.apple.MCX.FileVault2</string>
            <key>PayloadUUID</key>
            <string>{fvUuid}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
        </dict>
        <dict>
            <key>Location</key>
            <string>Zepwire MDM</string>
            <key>PayloadDisplayName</key>
            <string>FileVault Recovery Key Escrow</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm.filevault.escrow</string>
            <key>PayloadType</key>
            <string>com.apple.security.FDERecoveryKeyEscrow</string>
            <key>PayloadUUID</key>
            <string>{escrowUuid}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
        </dict>
    </array>
    <key>PayloadDisplayName</key>
    <string>Zepwire FileVault Enforcement</string>
    <key>PayloadIdentifier</key>
    <string>com.zepwire.mdm.filevault.profile</string>
    <key>PayloadOrganization</key>
    <string>Zepwire</string>
    <key>PayloadScope</key>
    <string>System</string>
    <key>PayloadType</key>
    <string>Configuration</string>
    <key>PayloadUUID</key>
    <string>{topUuid}</string>
    <key>PayloadVersion</key>
    <integer>1</integer>
</dict>
</plist>
""";
    }

    public static string BuildCommandPlist(string commandUuid, string requestType, string extraKeysXml = "")
    {
        return $"""
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CommandUUID</key>
    <string>{SecurityElement.Escape(commandUuid)}</string>
    <key>Command</key>
    <dict>
        <key>RequestType</key>
        <string>{SecurityElement.Escape(requestType)}</string>
        {extraKeysXml}
    </dict>
</dict>
</plist>
""";
    }

    public static string BuildSecurityProfileXml(
        bool enableFirewall,
        bool enableStealthMode,
        bool enforceGatekeeper,
        int minPasscodeLength,
        int maxInactivityMinutes,
        bool lockAgentLoginItem)
    {
        var payloads = new List<string>();

        if (enableFirewall)
        {
            payloads.Add($"""
        <dict>
            <key>EnableFirewall</key>
            <true/>
            <key>EnableStealthMode</key>
            <{(enableStealthMode ? "true" : "false")}/>
            <key>PayloadDisplayName</key>
            <string>macOS Firewall</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm.firewall</string>
            <key>PayloadType</key>
            <string>com.apple.security.firewall</string>
            <key>PayloadUUID</key>
            <string>{Guid.NewGuid().ToString().ToUpperInvariant()}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
        </dict>
""");
        }

        if (enforceGatekeeper)
        {
            payloads.Add($"""
        <dict>
            <key>AllowIdentifiedDevelopers</key>
            <true/>
            <key>EnableAssessment</key>
            <true/>
            <key>PayloadDisplayName</key>
            <string>Gatekeeper</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm.gatekeeper</string>
            <key>PayloadType</key>
            <string>com.apple.systempolicy.control</string>
            <key>PayloadUUID</key>
            <string>{Guid.NewGuid().ToString().ToUpperInvariant()}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
        </dict>
""");
        }

        if (minPasscodeLength > 0 || maxInactivityMinutes > 0)
        {
            var minLenXml = minPasscodeLength > 0 ? $"<key>minLength</key><integer>{minPasscodeLength}</integer>" : "";
            var maxInactXml = maxInactivityMinutes > 0 ? $"<key>maxInactivity</key><integer>{maxInactivityMinutes}</integer>" : "";
            payloads.Add($"""
        <dict>
            {minLenXml}
            {maxInactXml}
            <key>PayloadDisplayName</key>
            <string>Passcode Policy</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm.passcode</string>
            <key>PayloadType</key>
            <string>com.apple.mobiledevice.passwordpolicy</string>
            <key>PayloadUUID</key>
            <string>{Guid.NewGuid().ToString().ToUpperInvariant()}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
        </dict>
""");
        }

        if (lockAgentLoginItem)
        {
            payloads.Add($"""
        <dict>
            <key>Rules</key>
            <array>
                <dict>
                    <key>RuleType</key>
                    <string>BundleIdentifierPrefix</string>
                    <key>RuleValue</key>
                    <string>com.zepwire.</string>
                    <key>Comment</key>
                    <string>Keep Zepwire Agent running as a managed background login item</string>
                </dict>
            </array>
            <key>PayloadDisplayName</key>
            <string>Zepwire Managed Login Items</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm.servicemanagement</string>
            <key>PayloadType</key>
            <string>com.apple.servicemanagement</string>
            <key>PayloadUUID</key>
            <string>{Guid.NewGuid().ToString().ToUpperInvariant()}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
        </dict>
""");
        }

        return $"""
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>PayloadContent</key>
    <array>
{string.Join("\n", payloads)}
    </array>
    <key>PayloadDisplayName</key>
    <string>Zepwire Security &amp; Compliance</string>
    <key>PayloadIdentifier</key>
    <string>com.zepwire.mdm.security.profile</string>
    <key>PayloadOrganization</key>
    <string>Zepwire</string>
    <key>PayloadScope</key>
    <string>System</string>
    <key>PayloadType</key>
    <string>Configuration</string>
    <key>PayloadUUID</key>
    <string>{Guid.NewGuid().ToString().ToUpperInvariant()}</string>
    <key>PayloadVersion</key>
    <integer>1</integer>
</dict>
</plist>
""";
    }

    public static string BuildRestrictionsProfileXml(
        bool allowAirDrop,
        bool allowCloudDocumentSync,
        bool allowCamera,
        bool allowSafariAutoFill,
        int osUpdateDeferralDays)
    {
        var deferralXml = osUpdateDeferralDays > 0
            ? $"<key>forceDelayedSoftwareUpdates</key><true/><key>enforcedSoftwareUpdateDelay</key><integer>{Math.Clamp(osUpdateDeferralDays, 1, 90)}</integer>"
            : "<key>forceDelayedSoftwareUpdates</key><false/>";

        return $"""
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>PayloadContent</key>
    <array>
        <dict>
            <key>allowAirDrop</key>
            <{(allowAirDrop ? "true" : "false")}/>
            <key>allowCloudDocumentSync</key>
            <{(allowCloudDocumentSync ? "true" : "false")}/>
            <key>allowCamera</key>
            <{(allowCamera ? "true" : "false")}/>
            <key>allowSafariAutoFill</key>
            <{(allowSafariAutoFill ? "true" : "false")}/>
            {deferralXml}
            <key>PayloadDisplayName</key>
            <string>Device Restrictions</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm.restrictions</string>
            <key>PayloadType</key>
            <string>com.apple.applicationaccess</string>
            <key>PayloadUUID</key>
            <string>{Guid.NewGuid().ToString().ToUpperInvariant()}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
        </dict>
    </array>
    <key>PayloadDisplayName</key>
    <string>Zepwire Device Restrictions</string>
    <key>PayloadIdentifier</key>
    <string>com.zepwire.mdm.restrictions.profile</string>
    <key>PayloadOrganization</key>
    <string>Zepwire</string>
    <key>PayloadScope</key>
    <string>System</string>
    <key>PayloadType</key>
    <string>Configuration</string>
    <key>PayloadUUID</key>
    <string>{Guid.NewGuid().ToString().ToUpperInvariant()}</string>
    <key>PayloadVersion</key>
    <integer>1</integer>
</dict>
</plist>
""";
    }

    public static string BuildWifiProfileXml(string ssid, string encryptionType, string? password, bool autoJoin, bool isHidden)
    {
        var passXml = !string.IsNullOrEmpty(password) && encryptionType != "None"
            ? $"<key>Password</key><string>{SecurityElement.Escape(password)}</string>"
            : "";

        return $"""
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>PayloadContent</key>
    <array>
        <dict>
            <key>AutoJoin</key>
            <{(autoJoin ? "true" : "false")}/>
            <key>EncryptionType</key>
            <string>{SecurityElement.Escape(encryptionType)}</string>
            <key>HIDDEN_NETWORK</key>
            <{(isHidden ? "true" : "false")}/>
            <key>SSID_STR</key>
            <string>{SecurityElement.Escape(ssid)}</string>
            {passXml}
            <key>PayloadDisplayName</key>
            <string>Wi-Fi ({SecurityElement.Escape(ssid)})</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm.wifi.{Guid.NewGuid():N}</string>
            <key>PayloadType</key>
            <string>com.apple.wifi.managed</string>
            <key>PayloadUUID</key>
            <string>{Guid.NewGuid().ToString().ToUpperInvariant()}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
        </dict>
    </array>
    <key>PayloadDisplayName</key>
    <string>Zepwire Wi-Fi ({SecurityElement.Escape(ssid)})</string>
    <key>PayloadIdentifier</key>
    <string>com.zepwire.mdm.wifi.profile</string>
    <key>PayloadOrganization</key>
    <string>Zepwire</string>
    <key>PayloadScope</key>
    <string>System</string>
    <key>PayloadType</key>
    <string>Configuration</string>
    <key>PayloadUUID</key>
    <string>{Guid.NewGuid().ToString().ToUpperInvariant()}</string>
    <key>PayloadVersion</key>
    <integer>1</integer>
</dict>
</plist>
""";
    }

    public async Task<(bool Success, string? Error)> SendApnsWakeupAsync(MdmConfig config, MdmDevice device)
    {
        if (string.IsNullOrWhiteSpace(config.PushCertP12Base64) || string.IsNullOrWhiteSpace(config.PushTopic))
        {
            return (false, "APNs Push Certificate is not configured yet. Upload your .p12 certificate in the MDM tab.");
        }

        if (string.IsNullOrWhiteSpace(device.DeviceTokenBase64) || string.IsNullOrWhiteSpace(device.PushMagic))
        {
            return (false, "Device does not have an active APNs Push Token yet.");
        }

        try
        {
            var p12Bytes = Convert.FromBase64String(config.PushCertP12Base64);
            using var pushCert = new X509Certificate2(
                p12Bytes,
                config.PushCertPassword ?? string.Empty,
                GetKeyStorageFlags());

            var tokenHex = Convert.ToHexString(Convert.FromBase64String(device.DeviceTokenBase64)).ToLowerInvariant();
            var handler = new SocketsHttpHandler
            {
                SslOptions = new SslClientAuthenticationOptions
                {
                    ClientCertificates = new X509CertificateCollection { pushCert }
                }
            };

            using var client = new HttpClient(handler)
            {
                DefaultRequestVersion = HttpVersion.Version20,
                DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact,
                Timeout = TimeSpan.FromSeconds(15)
            };

            var url = $"https://api.push.apple.com/3/device/{tokenHex}";
            var payload = $"{{\"mdm\":\"{device.PushMagic}\"}}";
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Version = HttpVersion.Version20,
                VersionPolicy = HttpVersionPolicy.RequestVersionExact,
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            req.Headers.TryAddWithoutValidation("apns-topic", config.PushTopic);
            req.Headers.TryAddWithoutValidation("apns-push-type", "mdm");

            using var resp = await client.SendAsync(req);
            if (resp.IsSuccessStatusCode)
            {
                return (true, null);
            }

            var errBody = await resp.Content.ReadAsStringAsync();
            _logger.LogWarning("APNs push failed for device {UDID} ({Status}): {Body}", device.UDID, resp.StatusCode, errBody);
            return (false, $"APNs returned {(int)resp.StatusCode}: {errBody}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending APNs push to device {UDID}", device.UDID);
            return (false, $"APNs push error: {ex.Message}");
        }
    }

    public static Dictionary<string, object?> ParsePlistDict(string xml)
    {
        var doc = XDocument.Parse(xml);
        var rootDict = doc.Root?.Element("dict");
        if (rootDict == null) return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        return ParseDictElement(rootDict);
    }

    private static Dictionary<string, object?> ParseDictElement(XElement dictEl)
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var children = dictEl.Elements().ToList();
        for (int i = 0; i < children.Count - 1; i += 2)
        {
            if (children[i].Name.LocalName != "key") continue;
            var key = children[i].Value;
            var val = ParseValueElement(children[i + 1]);
            result[key] = val;
        }
        return result;
    }

    private static object? ParseValueElement(XElement el)
    {
        return el.Name.LocalName switch
        {
            "string" or "date" => el.Value,
            "integer" => long.TryParse(el.Value, out var l) ? l : el.Value,
            "real" => double.TryParse(el.Value, out var d) ? d : el.Value,
            "true" => true,
            "false" => false,
            "data" => Convert.FromBase64String(Regex.Replace(el.Value, @"\s+", "")),
            "dict" => ParseDictElement(el),
            "array" => el.Elements().Select(ParseValueElement).ToList(),
            _ => el.Value
        };
    }
}
