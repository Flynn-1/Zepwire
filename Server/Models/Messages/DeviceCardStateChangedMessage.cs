using Zepwire.Server.Enums;

namespace Zepwire.Server.Models.Messages;

public record DeviceCardStateChangedMessage(string DeviceId, DeviceCardState State);