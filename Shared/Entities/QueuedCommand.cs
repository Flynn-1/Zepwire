using System;
using Zepwire.Shared.Enums;

namespace Zepwire.Shared.Entities;

public class QueuedCommand
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string DeviceId { get; set; } = string.Empty;
    public string OrganizationId { get; set; } = string.Empty;
    public ScriptingShell Shell { get; set; }
    public string Command { get; set; } = string.Empty;
    public bool RunAsSystem { get; set; } = true;
    public string SenderUsername { get; set; } = string.Empty;
    public string SenderConnectionId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsExecuted { get; set; }
    public DateTimeOffset? ExecutedAt { get; set; }
}
