using System;
using System.Collections.Generic;

namespace Zepwire.Shared.Models;

public class AuthenticationPolicy
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string OrganizationID { get; set; } = string.Empty;
    public string Name { get; set; } = "Default Policy";
    public string Description { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    public bool Require2FA { get; set; } = true;
    public bool AllowAuthenticatorApp { get; set; } = true;
    public bool AllowEmailOtp { get; set; } = true;
    public bool AllowPasskey { get; set; } = true;
    public bool AllowSelfService2FAReset { get; set; } = false;
    public int RememberDeviceDays { get; set; } = 30;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class UserPasskeyCredential
{
    public string CredentialId { get; set; } = string.Empty;
    public string Name { get; set; } = "Security Key / Passkey";
    public int Algorithm { get; set; } = -7; // -7 = ES256, -257 = RS256
    public string PublicKeyBase64 { get; set; } = string.Empty; // SubjectPublicKeyInfo DER
    public uint SignCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastUsedAt { get; set; }
}

public class UserAuthPreferences
{
    public string? AuthPolicyId { get; set; }
    public bool EmailTwoFactorEnabled { get; set; }
    public List<UserPasskeyCredential> Passkeys { get; set; } = [];
}
