using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Zepwire.Shared.Models;

namespace Zepwire.Desktop.UI.Controls;

/// <summary>
/// Selects an incoming, outgoing, or system-disconnected bubble template for <see cref="ChatMessage"/> items.
/// </summary>
public class ChatMessageTemplateSelector : IDataTemplate
{
    public IDataTemplate? OutgoingTemplate { get; set; }
    public IDataTemplate? IncomingTemplate { get; set; }
    public IDataTemplate? DisconnectedTemplate { get; set; }

    public Control? Build(object? param)
    {
        if (param is not ChatMessage message)
        {
            return null;
        }

        if (message.Disconnected && DisconnectedTemplate is not null)
        {
            return DisconnectedTemplate.Build(param);
        }

        if (string.Equals(message.SenderName, "You", StringComparison.OrdinalIgnoreCase) &&
            OutgoingTemplate is not null)
        {
            return OutgoingTemplate.Build(param);
        }

        return IncomingTemplate?.Build(param);
    }

    public bool Match(object? data) => data is ChatMessage;
}
