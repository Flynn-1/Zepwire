using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using CommunityToolkit.Diagnostics;
using Zepwire.Desktop.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace Zepwire.Desktop.UI.Controls.Dialogs;

public partial class MessageBox : Window
{
    public MessageBox()
    {
        InitializeComponent();
    }

    public static async Task<MessageBoxResult> Show(string message, string caption, MessageBoxType type, TimeSpan? timeout = null)
    {
        Guard.IsNotNull(StaticServiceProvider.Instance, nameof(StaticServiceProvider.Instance));

        var dispatcher = StaticServiceProvider.Instance.GetRequiredService<IUiDispatcher>();

        return await dispatcher.InvokeAsync(async () =>
        {
            var viewModel = StaticServiceProvider.Instance.GetRequiredService<IMessageBoxViewModel>();
            var messageBox = new MessageBox()
            {
                DataContext = viewModel
            };
            viewModel.Caption = caption;
            viewModel.Message = message;

            switch (type)
            {
                case MessageBoxType.OK:
                    viewModel.IsOkButtonVisible = true;
                    break;
                case MessageBoxType.YesNo:
                    viewModel.AreYesNoButtonsVisible = true;
                    break;
                default:
                    break;
            }

            if (timeout.HasValue)
            {
                await dispatcher.Show(messageBox, timeout.Value);
            }
            else
            {
                await dispatcher.ShowDialog(messageBox);
            }

            return viewModel.Result;
        });
    }
}