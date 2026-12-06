using Zepwire.Shared.Models;

namespace Zepwire.Desktop.Shared.Abstractions;

public interface IChatUiService
{
    event EventHandler ChatWindowClosed;

    Task ShowChatWindowAsync(string organizationName, StreamWriter writer);
    Task ReceiveChat(ChatMessage chatMessage);
}
