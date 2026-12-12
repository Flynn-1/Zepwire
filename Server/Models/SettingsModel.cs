using Zepwire.Shared.Enums;

namespace Zepwire.Server.Models;

public class SettingsModel
{
    public static Guid DbKey { get; } = Guid.Parse("a35d6212-c0b7-49b2-89e1-7ba497f94a35");

    public bool AllowApiLogin { get; set; }
    public bool AllowPublicRegistration { get; set; }
    public List<string> BannedDevices { get; set; } = [];
    public double DataRetentionInDays { get; set; } = 90;
    public string DbProvider { get; set; } = "SQLite";
    public bool EnableRemoteControlRecording { get; set; }
    public bool EnableWindowsEventLog { get; set; }
    // F-07: secure defaults for NEW installs/orgs. Existing stored settings
    // (persisted as JSON) keep their saved values; admins can tighten anytime.
    public bool EnforceAttendedAccess { get; set; } = true;
    // F-02/F-07: new installs default to forcing HTTPS in generated client
    // URLs. Existing installs keep their stored value (settings are persisted
    // as JSON; this default only applies when no record exists yet).
    public bool ForceClientHttps { get; set; } = true;
    public List<string> KnownProxies { get; set; } = [];
    public int MaxConcurrentUpdates { get; set; } = 10;
    public int MaxOrganizationCount { get; set; } = 1;
    public string MessageOfTheDay { get; set; } = string.Empty;
    public bool EnableMspFeatures { get; set; } = true;
    public bool RedirectToHttps { get; set; } = true;
    public bool RemoteControlNotifyUser { get; set; } = true;
    public bool RemoteControlRequiresAuthentication { get; set; } = true;
    public bool Require2FA { get; set; } = true;
    public string ServerUrl { get; set; } = string.Empty;
    public bool SmtpCheckCertificateRevocation { get; set; } = true;
    public string SmtpDisplayName { get; set; } = string.Empty;
    public string SmtpEmail { get; set; } = string.Empty;
    public string SmtpHost { get; set; } = string.Empty;
    public string SmtpLocalDomain { get; set; } = string.Empty;
    public string SmtpPassword { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = 587;
    public string SmtpUserName { get; set; } = string.Empty;
    public string StorageProvider { get; set; } = "local";
    public string StorageBucket { get; set; } = string.Empty;
    public string StorageEndpoint { get; set; } = string.Empty;
    public string StorageRegion { get; set; } = "us-east-1";
    public string StorageAccessKey { get; set; } = string.Empty;
    public string StorageSecretKey { get; set; } = string.Empty;
    public string StorageLocalRoot { get; set; } = string.Empty;
    public Theme Theme { get; set; } = Theme.Dark;
    public List<string> TrustedCorsOrigins { get; set; } = [];
    public bool UseHsts { get; set; } = true;
    public bool UseHttpLogging { get; set; }
    public bool EnableSwaggerInProduction { get; set; }

    public double CpuThreshold { get; set; } = 90;
    public double MemoryThreshold { get; set; } = 90;
    public double DiskThreshold { get; set; } = 90;

    /// <summary>Enables the daily automatic database backup service.</summary>
    public bool BackupEnabled { get; set; } = true;

    /// <summary>How many days of database backups to retain on disk.</summary>
    public int BackupRetentionDays { get; set; } = 7;

    /// <summary>Interval (hours) between automatic database backups. Defaults to 24h (daily).</summary>
    public double BackupIntervalHours { get; set; } = 24;
}
