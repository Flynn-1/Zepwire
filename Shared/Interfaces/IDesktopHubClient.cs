using Zepwire.Shared.Enums;
using Zepwire.Shared.Models;

namespace Zepwire.Shared.Interfaces;

public interface IDesktopHubClient
{
    Task Disconnect(string reason);

    Task GetScreenCast(
        string viewerId,
        string requesterName,
        bool notifyUser,
        Guid streamId);

    Task<PromptForAccessResult> PromptForAccess(RemoteControlAccessRequest accessRequest);

    Task RequestScreenCast(
        string viewerId,
        string requesterName,
        bool notifyUser,
        Guid streamId);

    Task SendDtoToClient(byte[] dtoWrapper, string viewerConnectionId);

    Task ViewerDisconnected(string viewerId);

    Task LaunchDiagnosticTool(string toolName, bool asSystem = true);

    /// <summary>
    /// The core assigned a media relay for this session. Connect the media
    /// stream to the relay WebSocket at <paramref name="relayUrl"/> using
    /// the single-use <paramref name="token"/> instead of streaming through
    /// the server.
    /// </summary>
    Task RelayAssigned(string relayUrl, string token);

    /// <summary>
    /// The viewer wrapped its media encryption key for this desktop
    /// (Base64). Unwrap with the session private key to enable encrypted
    /// media frames.
    /// </summary>
    Task MediaKeyWrapped(string wrappedKeyBase64);

    Task SetCaptureEngine(string engine);
    Task SetVideoCodec(string codec);
}
