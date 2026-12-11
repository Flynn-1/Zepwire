using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Services;

public class MdmService
{
    private const int MaxDecompressedPkgXmlBytes = 10 * 1024 * 1024; // 10 MB max decompressed metadata XML

    private readonly ILogger<MdmService> _logger;
    private readonly ISecretProtectionService _secretProtection;

    public MdmService(ILogger<MdmService> logger, ISecretProtectionService? secretProtection = null)
    {
        _logger = logger;
        _secretProtection = secretProtection ?? SecretProtectionService.Fallback;
    }

    public ISecretProtectionService SecretProtection => _secretProtection;

    private static X509KeyStorageFlags GetKeyStorageFlags() =>
        OperatingSystem.IsMacOS()
            ? X509KeyStorageFlags.Exportable
            : X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet;

    public (bool Success, string? Topic, string? Subject, DateTimeOffset? ExpiresAt, string? Error) InspectPushCertificate(byte[] p12Bytes, string? password)
    {
        try
        {
            using var cert = X509CertificateLoader.LoadPkcs12(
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
            var match = Regex.Match(subject, @"(?:UID|0\.9\.2342\.19200300\.100\.1\.1)=([^,/\s]+)", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            if (match.Success)
            {
                topic = match.Groups[1].Value.Trim();
            }

            if (string.IsNullOrEmpty(topic))
            {
                var cnMatch = Regex.Match(subject, @"CN=APSP:([^,/\s]+)", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
                if (cnMatch.Success)
                {
                    topic = "com.apple.mgmt.External." + cnMatch.Groups[1].Value.Trim();
                }
            }

            if (string.IsNullOrEmpty(topic))
            {
                var extMatch = Regex.Match(subject, @"(com\.apple\.mgmt\.[A-Za-z0-9.\-]+)", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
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
        var existingCaB64 = _secretProtection.Unprotect(config.IdentityCaP12Base64);
        var existingCaPass = _secretProtection.Unprotect(config.IdentityCaPassword);
        if (!string.IsNullOrWhiteSpace(existingCaB64) && !string.IsNullOrWhiteSpace(existingCaPass))
        {
            // Ensure stored values are encrypted at rest
            config.IdentityCaP12Base64 = _secretProtection.Protect(existingCaB64);
            config.IdentityCaPassword = _secretProtection.Protect(existingCaPass);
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

        config.IdentityCaP12Base64 = _secretProtection.Protect(Convert.ToBase64String(p12Bytes));
        config.IdentityCaPassword = _secretProtection.Protect(password);
        config.UpdatedAt = DateTimeOffset.UtcNow;
    }

    public (byte[] ClientP12, string ClientPassword, byte[] CaCertDer) IssueEnrollmentIdentity(MdmConfig config, string orgId)
    {
        EnsureIdentityCa(config);

        var caB64 = _secretProtection.Unprotect(config.IdentityCaP12Base64)!;
        var caPass = _secretProtection.Unprotect(config.IdentityCaPassword);
        var caP12Bytes = Convert.FromBase64String(caB64);
        using var caCert = X509CertificateLoader.LoadPkcs12(
            caP12Bytes,
            caPass,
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

    public X509Certificate2? LoadIdentityCaCertificate(MdmConfig? config)
    {
        if (config == null || string.IsNullOrWhiteSpace(config.IdentityCaP12Base64))
        {
            return null;
        }

        try
        {
            var caB64 = _secretProtection.Unprotect(config.IdentityCaP12Base64);
            var caPass = _secretProtection.Unprotect(config.IdentityCaPassword);
            if (string.IsNullOrWhiteSpace(caB64))
            {
                return null;
            }
            var caBytes = Convert.FromBase64String(caB64);
            return X509CertificateLoader.LoadPkcs12(caBytes, caPass ?? string.Empty, GetKeyStorageFlags());
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load MDM Identity CA certificate.");
            return null;
        }
    }

    public string BuildEnrollmentProfile(string serverBaseUrl, string orgId, string pushTopic, byte[] clientP12, string clientPassword, byte[] caCertDer)
    {
        var baseUrl = serverBaseUrl.TrimEnd('/');
        var enrollToken = _secretProtection.SignToken(orgId ?? string.Empty);
        var tokenParam = Uri.EscapeDataString(enrollToken);
        var checkInUrl = $"{baseUrl}/api/mdm/checkin?enrollToken={tokenParam}";
        var serverUrl = $"{baseUrl}/api/mdm/server?enrollToken={tokenParam}";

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
            <true/>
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

    public static string BuildVpnProfileXml(
        string name,
        string serverAddress,
        string remoteIdentifier,
        string? localIdentifier,
        string? sharedSecret)
    {
        var outerUuid = Guid.NewGuid().ToString().ToUpperInvariant();
        var innerUuid = Guid.NewGuid().ToString().ToUpperInvariant();
        var safeName = System.Security.SecurityElement.Escape(string.IsNullOrWhiteSpace(name) ? "Zepwire VPN" : name.Trim()) ?? "Zepwire VPN";
        var safeServer = System.Security.SecurityElement.Escape(serverAddress.Trim()) ?? "";
        var safeRemoteId = System.Security.SecurityElement.Escape(string.IsNullOrWhiteSpace(remoteIdentifier) ? serverAddress.Trim() : remoteIdentifier.Trim()) ?? "";
        var safeLocalId = System.Security.SecurityElement.Escape(string.IsNullOrWhiteSpace(localIdentifier) ? "zepwire-client" : localIdentifier.Trim()) ?? "zepwire-client";
        var safeSecret = System.Security.SecurityElement.Escape(sharedSecret ?? "") ?? "";

        return $"""
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>PayloadContent</key>
    <array>
        <dict>
            <key>IKEv2</key>
            <dict>
                <key>AuthenticationMethod</key>
                <string>SharedSecret</string>
                <key>LocalIdentifier</key>
                <string>{safeLocalId}</string>
                <key>RemoteAddress</key>
                <string>{safeServer}</string>
                <key>RemoteIdentifier</key>
                <string>{safeRemoteId}</string>
                <key>SharedSecret</key>
                <string>{safeSecret}</string>
            </dict>
            <key>PayloadDescription</key>
            <string>Configures IKEv2 VPN settings</string>
            <key>PayloadDisplayName</key>
            <string>{safeName}</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm.vpn.{innerUuid}</string>
            <key>PayloadType</key>
            <string>com.apple.vpn.managed</string>
            <key>PayloadUUID</key>
            <string>{innerUuid}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
            <key>UserDefinedName</key>
            <string>{safeName}</string>
            <key>VPNType</key>
            <string>IKEv2</string>
        </dict>
    </array>
    <key>PayloadDescription</key>
    <string>Zepwire MDM IKEv2 VPN Configuration</string>
    <key>PayloadDisplayName</key>
    <string>Zepwire VPN ({safeName})</string>
    <key>PayloadIdentifier</key>
    <string>com.zepwire.mdm.vpn.profile.{outerUuid}</string>
    <key>PayloadOrganization</key>
    <string>Zepwire MDM</string>
    <key>PayloadRemovalDisallowed</key>
    <false/>
    <key>PayloadType</key>
    <string>Configuration</string>
    <key>PayloadUUID</key>
    <string>{outerUuid}</string>
    <key>PayloadVersion</key>
    <integer>1</integer>
</dict>
</plist>
""";
    }

    public static string BuildHttpProxyProfileXml(
        string proxyType,
        string? proxyServer,
        int? proxyPort,
        string? pacUrl)
    {
        var outerUuid = Guid.NewGuid().ToString().ToUpperInvariant();
        var innerUuid = Guid.NewGuid().ToString().ToUpperInvariant();
        var isAuto = string.Equals(proxyType?.Trim(), "Auto", StringComparison.OrdinalIgnoreCase);

        string proxyBody;
        if (isAuto)
        {
            var safePac = System.Security.SecurityElement.Escape(pacUrl?.Trim() ?? "") ?? "";
            proxyBody = $"""
            <key>ProxyAutoConfigURLString</key>
            <string>{safePac}</string>
            <key>ProxyType</key>
            <string>Auto</string>
""";
        }
        else
        {
            var safeServer = System.Security.SecurityElement.Escape(proxyServer?.Trim() ?? "") ?? "";
            var port = proxyPort is > 0 and <= 65535 ? proxyPort.Value : 8080;
            proxyBody = $"""
            <key>ProxyServer</key>
            <string>{safeServer}</string>
            <key>ProxyServerPort</key>
            <integer>{port}</integer>
            <key>ProxyType</key>
            <string>Manual</string>
""";
        }

        return $"""
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>PayloadContent</key>
    <array>
        <dict>
{proxyBody}
            <key>PayloadDescription</key>
            <string>Configures Global HTTP Proxy settings</string>
            <key>PayloadDisplayName</key>
            <string>Global HTTP Proxy</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.mdm.proxy.{innerUuid}</string>
            <key>PayloadType</key>
            <string>com.apple.proxy.http.global</string>
            <key>PayloadUUID</key>
            <string>{innerUuid}</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
        </dict>
    </array>
    <key>PayloadDescription</key>
    <string>Zepwire MDM Global HTTP Proxy Configuration</string>
    <key>PayloadDisplayName</key>
    <string>Zepwire Global HTTP Proxy</string>
    <key>PayloadIdentifier</key>
    <string>com.zepwire.mdm.proxy.profile.{outerUuid}</string>
    <key>PayloadOrganization</key>
    <string>Zepwire MDM</string>
    <key>PayloadRemovalDisallowed</key>
    <false/>
    <key>PayloadType</key>
    <string>Configuration</string>
    <key>PayloadUUID</key>
    <string>{outerUuid}</string>
    <key>PayloadVersion</key>
    <integer>1</integer>
</dict>
</plist>
""";
    }

    private static async Task<string?> ReadBoundedUtf8Async(Stream stream, int maxBytes = MaxDecompressedPkgXmlBytes)
    {
        using var ms = new MemoryStream();
        var buf = new byte[16384];
        int total = 0;
        while (true)
        {
            int read = await stream.ReadAsync(buf, 0, buf.Length);
            if (read <= 0) break;
            total += read;
            if (total > maxBytes)
            {
                return null;
            }
            ms.Write(buf, 0, read);
        }
        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    private static XDocument ParseXmlSafely(string xml, DtdProcessing dtdProcessing = DtdProcessing.Prohibit)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = dtdProcessing,
            XmlResolver = null,
            MaxCharactersFromEntities = 1024,
            MaxCharactersInDocument = MaxDecompressedPkgXmlBytes
        };
        using var stringReader = new StringReader(xml);
        using var xmlReader = XmlReader.Create(stringReader, settings);
        return XDocument.Load(xmlReader);
    }

    public static async Task<(string? BundleId, string? Version, string? Title)> TryExtractPkgMetadataAsync(string pkgUrl)
    {
        try
        {
            var (isValidUrl, _, validatedUri) = await SafeOutboundHttpValidator.ValidateUrlAsync(pkgUrl, requireHttps: true);
            if (!isValidUrl || validatedUri == null)
            {
                return (null, null, null);
            }

            using var client = SafeOutboundHttpValidator.CreateSafeHttpClient(TimeSpan.FromSeconds(15));
            using var req = new HttpRequestMessage(HttpMethod.Get, validatedUri);
            req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 524287);
            using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
            if (!resp.IsSuccessStatusCode) return (null, null, null);

            await using var stream = await resp.Content.ReadAsStreamAsync();
            using var ms = new MemoryStream();
            var buffer = new byte[16384];
            int totalRead = 0;
            while (totalRead < 524288)
            {
                var read = await stream.ReadAsync(buffer, 0, Math.Min(buffer.Length, 524288 - totalRead));
                if (read <= 0) break;
                ms.Write(buffer, 0, read);
                totalRead += read;
            }

            var bytes = ms.ToArray();
            if (bytes.Length < 28 || bytes[0] != (byte)'x' || bytes[1] != (byte)'a' || bytes[2] != (byte)'r' || bytes[3] != (byte)'!')
            {
                return (null, null, null);
            }

            static ushort ReadU16(byte[] b, int o) => (ushort)((b[o] << 8) | b[o + 1]);
            static ulong ReadU64(byte[] b, int o)
            {
                ulong v = 0;
                for (int i = 0; i < 8; i++) v = (v << 8) | b[o + i];
                return v;
            }

            var headerSize = ReadU16(bytes, 4);
            var tocCompLenLong = ReadU64(bytes, 8);
            if (tocCompLenLong == 0 || tocCompLenLong > (ulong)bytes.Length) return (null, null, null);
            var tocCompLen = (int)tocCompLenLong;
            var heapStart = headerSize + tocCompLen;
            if (heapStart > bytes.Length || tocCompLen <= 0) return (null, null, null);

            string? tocXml;
            using (var tocSlice = new MemoryStream(bytes, headerSize, tocCompLen))
            using (var z = new ZLibStream(tocSlice, CompressionMode.Decompress))
            {
                tocXml = await ReadBoundedUtf8Async(z, MaxDecompressedPkgXmlBytes);
            }
            if (string.IsNullOrWhiteSpace(tocXml)) return (null, null, null);

            var tocDoc = ParseXmlSafely(tocXml, DtdProcessing.Ignore);
            var files = tocDoc.Descendants("file").ToList();
            string? foundBundleId = null;
            string? foundVersion = null;
            string? foundTitle = null;

            foreach (var targetName in new[] { "Distribution", "PackageInfo" })
            {
                var fileEl = files.FirstOrDefault(f => string.Equals(f.Element("name")?.Value, targetName, StringComparison.OrdinalIgnoreCase));
                var dataEl = fileEl?.Element("data");
                if (dataEl == null) continue;

                if (!int.TryParse(dataEl.Element("offset")?.Value, out var offset) ||
                    !int.TryParse(dataEl.Element("length")?.Value, out var length) ||
                    length <= 0)
                {
                    continue;
                }

                var absStart = heapStart + offset;
                if (absStart < 0 || absStart + length > bytes.Length) continue;

                var encodingStyle = dataEl.Element("encoding")?.Attribute("style")?.Value ?? string.Empty;
                string? xmlContent;
                using (var slice = new MemoryStream(bytes, absStart, length))
                {
                    if (encodingStyle.Contains("gzip", StringComparison.OrdinalIgnoreCase) || encodingStyle.Contains("zlib", StringComparison.OrdinalIgnoreCase))
                    {
                        if (length >= 2 && bytes[absStart] == 0x1f && bytes[absStart + 1] == 0x8b)
                        {
                            using var gz = new GZipStream(slice, CompressionMode.Decompress);
                            xmlContent = await ReadBoundedUtf8Async(gz, MaxDecompressedPkgXmlBytes);
                        }
                        else
                        {
                            using var zs = new ZLibStream(slice, CompressionMode.Decompress);
                            xmlContent = await ReadBoundedUtf8Async(zs, MaxDecompressedPkgXmlBytes);
                        }
                    }
                    else
                    {
                        xmlContent = await ReadBoundedUtf8Async(slice, MaxDecompressedPkgXmlBytes);
                    }
                }
                if (string.IsNullOrWhiteSpace(xmlContent)) continue;

                var doc = ParseXmlSafely(xmlContent, DtdProcessing.Ignore);
                if (targetName == "Distribution")
                {
                    foundTitle ??= doc.Descendants("title").FirstOrDefault()?.Value;
                    var bundleEl = doc.Descendants("bundle").FirstOrDefault(b => b.Attribute("id") != null);
                    if (bundleEl != null)
                    {
                        foundBundleId ??= bundleEl.Attribute("id")?.Value;
                        foundVersion ??= bundleEl.Attribute("CFBundleShortVersionString")?.Value ?? bundleEl.Attribute("CFBundleVersion")?.Value;
                    }
                    var pkgRef = doc.Descendants("pkg-ref").FirstOrDefault(p => p.Attribute("id") != null && !string.IsNullOrWhiteSpace(p.Attribute("version")?.Value));
                    if (pkgRef != null)
                    {
                        foundBundleId ??= pkgRef.Attribute("id")?.Value;
                        foundVersion ??= pkgRef.Attribute("version")?.Value;
                    }
                }
                else
                {
                    var pkgInfo = doc.Root;
                    foundBundleId ??= pkgInfo?.Attribute("identifier")?.Value;
                    foundVersion ??= pkgInfo?.Attribute("version")?.Value;
                    var bundleEl = doc.Descendants("bundle").FirstOrDefault(b => b.Attribute("id") != null);
                    if (bundleEl != null)
                    {
                        foundBundleId = bundleEl.Attribute("id")?.Value ?? foundBundleId;
                        foundVersion = bundleEl.Attribute("CFBundleShortVersionString")?.Value ?? foundVersion;
                    }
                }

                if (!string.IsNullOrWhiteSpace(foundBundleId)) break;
            }

            return (foundBundleId, foundVersion, foundTitle);
        }
        catch
        {
            return (null, null, null);
        }
    }

    public static string BuildInstallApplicationCommandExtraXml(string manifestUrl)
    {
        return $"""
            <key>ManifestURL</key>
            <string>{SecurityElement.Escape(manifestUrl.Trim())}</string>
            <key>ManagementFlags</key>
            <integer>0</integer>
            """;
    }

    public static string BuildSoftwareManifestPlist(
        string pkgUrl,
        string title = "Managed Package",
        string bundleId = "com.zepwire.pkg.managed",
        string bundleVersion = "1.0",
        string? sha256 = null)
    {
        var escapedUrl = SecurityElement.Escape(pkgUrl.Trim());
        var escapedTitle = SecurityElement.Escape(string.IsNullOrWhiteSpace(title) ? "Managed Package" : title.Trim());
        var escapedBundleId = SecurityElement.Escape(string.IsNullOrWhiteSpace(bundleId) ? "com.zepwire.pkg.managed" : bundleId.Trim());
        var escapedVersion = SecurityElement.Escape(string.IsNullOrWhiteSpace(bundleVersion) ? "1.0" : bundleVersion.Trim());

        var shaXml = string.IsNullOrWhiteSpace(sha256)
            ? string.Empty
            : $"""
                                <key>sha256s</key>
                                <array>
                                    <string>{SecurityElement.Escape(sha256.Trim().ToLowerInvariant())}</string>
                                </array>
            """;

        return $"""
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>items</key>
    <array>
        <dict>
            <key>assets</key>
            <array>
                <dict>
                    <key>kind</key>
                    <string>software-package</string>
                    <key>url</key>
                    <string>{escapedUrl}</string>
{shaXml}
                </dict>
            </array>
            <key>metadata</key>
            <dict>
                <key>bundle-identifier</key>
                <string>{escapedBundleId}</string>
                <key>bundle-version</key>
                <string>{escapedVersion}</string>
                <key>kind</key>
                <string>software</string>
                <key>title</key>
                <string>{escapedTitle}</string>
            </dict>
        </dict>
    </array>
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
            var pushCertB64 = _secretProtection.Unprotect(config.PushCertP12Base64);
            var pushCertPass = _secretProtection.Unprotect(config.PushCertPassword);
            if (string.IsNullOrWhiteSpace(pushCertB64))
            {
                return (false, "APNs Push Certificate could not be decrypted.");
            }
            var p12Bytes = Convert.FromBase64String(pushCertB64);
            using var pushCert = X509CertificateLoader.LoadPkcs12(
                p12Bytes,
                pushCertPass ?? string.Empty,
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
        var doc = ParseXmlSafely(xml, DtdProcessing.Ignore);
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
            "data" => Convert.FromBase64String(Regex.Replace(el.Value, @"\s+", "", RegexOptions.None, TimeSpan.FromSeconds(1))),
            "dict" => ParseDictElement(el),
            "array" => el.Elements().Select(ParseValueElement).ToList(),
            _ => el.Value
        };
    }
}
