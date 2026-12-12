namespace Zepwire.Shared.Interfaces;

public interface IViewerHubClient
{
    Task ConnectionFailed();

    Task ConnectionRequestDenied();

    Task<string> PingViewer(CancellationToken cancellationToken);

    Task ReconnectFailed();

    Task Reconnecting();

    Task RelaunchedScreenCasterReady(Guid newSessionId, string newAccessKey);

    Task ScreenCasterDisconnected();

    Task SendDtoToViewer(byte[] dtoWrapper);
    Task ShowMessage(string message);

    Task ViewerRemoved();

    /// <summary>
    /// The live desktop stream for this session is hosted by another server
    /// instance; the client should reconnect its hub connection to the
    /// given base URL and re-join the session there.
    /// </summary>
    Task StreamRedirect(string ownerUrl);
    Task ChatReceived(string deviceId, string deviceName, string messageText, bool disconnected);
    Task TerminalSessionStarted(string sessionId);
    Task TerminalDataReceived(string data);
    Task TerminalOutput(string data, string className);
}
