using Zepwire.Desktop.Shared.Abstractions;
using System.ComponentModel;
using Microsoft.Extensions.Logging;
using Zepwire.Desktop.UI.Controls.Dialogs;
using Zepwire.Shared.Models;

namespace Zepwire.Desktop.UI.Services;

public class ChatUiService : IChatUiService
{
    private readonly IUiDispatcher _dispatcher;
    private readonly IDialogProvider _dialogProvider;
    private readonly IViewModelFactory _viewModelFactory;
    private readonly ILogger<ChatUiService> _logger;
    private IChatWindowViewModel? _chatViewModel;

    public ChatUiService(
        IUiDispatcher dispatcher,
        IDialogProvider dialogProvider,
        IViewModelFactory viewModelFactory,
        ILogger<ChatUiService> logger)
    {
        _dispatcher = dispatcher;
        _dialogProvider = dialogProvider;
        _viewModelFactory = viewModelFactory;
        _logger = logger;
    }

    public event EventHandler? ChatWindowClosed;

    public async Task ReceiveChat(ChatMessage chatMessage)
    {
        await _dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (chatMessage.Disconnected)
                {
                    await _dialogProvider.Show("Your partner has disconnected from the chat.", "Partner Disconnected", MessageBoxType.OK);
                    Environment.Exit(0);
                    return;
                }

                if (_chatViewModel != null)
                {
                    _chatViewModel.SenderName = chatMessage.SenderName;
                    _chatViewModel.ChatMessages.Add(chatMessage);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error receiving chat message on UI thread.");
            }
        });
    }

    public async Task ShowChatWindowAsync(string organizationName, StreamWriter writer)
    {
        await _dispatcher.InvokeAsync(() =>
        {
            try
            {
                _chatViewModel = _viewModelFactory.CreateChatWindowViewModel(organizationName, writer);
                var chatWindow = new ChatWindow()
                {
                    DataContext = _chatViewModel
                };

                chatWindow.Closing += ChatWindow_Closing;
                if (OperatingSystem.IsMacOS())
                {
                    Zepwire.Desktop.Native.MacOS.AppKit.ActivateApp(true);
                }
                _dispatcher.ShowMainWindow(chatWindow);
                if (OperatingSystem.IsMacOS())
                {
                    chatWindow.Activate();
                }
                else if (_chatViewModel.WindowIcon is not null)
                {
                    chatWindow.Icon = _chatViewModel.WindowIcon;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error displaying chat window.");
            }
        });
    }

    private void ChatWindow_Closing(object? sender, CancelEventArgs e)
    {
        ChatWindowClosed?.Invoke(this, e);
    }
}
