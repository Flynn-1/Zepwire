using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Zepwire.Desktop.UI.ViewModels;

namespace Zepwire.Desktop.UI.Views;

public partial class ChatWindow : Window
{
    private INotifyCollectionChanged? _subscribedMessages;

    public ChatWindow()
    {
        InitializeComponent();

        InputTextBox.AddHandler(KeyDownEvent, InputTextBox_KeyDown, RoutingStrategies.Tunnel);
        MessagesListBox.Loaded += MessageListBox_Loaded;
        MessagesListBox.SizeChanged += MessagesListBox_SizeChanged;
        DataContextChanged += ChatWindow_DataContextChanged;
    }

    private void ChatWindow_Closed(object? sender, EventArgs e)
    {
        if (_subscribedMessages is not null)
        {
            _subscribedMessages.CollectionChanged -= ChatMessages_CollectionChanged;
            _subscribedMessages = null;
        }

        Environment.Exit(0);
    }

    private void ChatWindow_DataContextChanged(object? sender, EventArgs e)
    {
        if (_subscribedMessages is not null)
        {
            _subscribedMessages.CollectionChanged -= ChatMessages_CollectionChanged;
            _subscribedMessages = null;
        }

        if (DataContext is IChatWindowViewModel viewModel &&
            viewModel.ChatMessages is INotifyCollectionChanged notifyCollection)
        {
            _subscribedMessages = notifyCollection;
            _subscribedMessages.CollectionChanged += ChatMessages_CollectionChanged;
        }
    }

    private void ChatMessages_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ScrollToBottom();
    }

    private void MessagesListBox_SizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (e.HeightChanged)
        {
            ScrollToBottom();
        }
    }

    private void ScrollToBottom()
    {
        Dispatcher.UIThread.Post(() =>
        {
            MessagesScrollViewer.UpdateLayout();
            MessagesScrollViewer.ScrollToEnd();
        }, DispatcherPriority.Render);
    }

    private async void InputTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter &&
            !e.KeyModifiers.HasFlag(KeyModifiers.Shift) &&
            DataContext is IChatWindowViewModel viewModel)
        {
            e.Handled = true;
            await viewModel.SendChatMessage();
        }
    }

    private async void SendButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is IChatWindowViewModel viewModel)
        {
            await viewModel.SendChatMessage();
            InputTextBox.Focus();
        }
    }

    private void ChatWindow_Opened(object? sender, EventArgs e)
    {
        try
        {
            Topmost = false;
            InputTextBox.Focus();
        }
        catch { }
    }

    private void MessageListBox_Loaded(object? sender, RoutedEventArgs e)
    {
        ScrollToBottom();
    }
}
