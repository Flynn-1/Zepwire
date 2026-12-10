using System.Collections.Generic;

namespace Zepwire.Shared.Models;

public class OrganizationConfig
{
    public bool AllowApiLogin { get; set; }
    public bool Require2FA { get; set; }
    public bool EnforceAttendedAccess { get; set; }
    public bool RemoteControlRequiresAuthentication { get; set; } = true;
    public bool RemoteControlNotifyUser { get; set; } = true;
    public bool EnableRemoteControlRecording { get; set; }
    public int RecordingRetentionDays { get; set; } = 60;
    public bool EnableP2PCache { get; set; } = false;
    public string? P2PHmacKey { get; set; }
    public List<string> BannedDevices { get; set; } = [];
}
