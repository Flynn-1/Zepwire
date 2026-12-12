namespace Zepwire.Shared.Models;

public class ScreenCastRequest
{
    public bool NotifyUser { get; set; }
    public string RequesterName { get; set; } = string.Empty;
    public string ViewerId { get; set; } = string.Empty;
    public Guid StreamId { get; set; }

    /// <summary>
    /// Optional media relay assignment. When set, the desktop streams media
    /// to the relay WebSocket at this URL using the single-use token instead
    /// of streaming through the server.
    /// </summary>
    public string? RelayUrl { get; set; }
    public string? RelayToken { get; set; }
}
