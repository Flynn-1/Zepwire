using System;
using System.Threading.Tasks;
using Zepwire.Desktop.UI.Controls.Dialogs;

namespace Zepwire.Desktop.UI.Services;

public interface IDialogProvider
{
    Task<MessageBoxResult> Show(string message, string caption, MessageBoxType type, TimeSpan? timeout = null);
}

internal class DialogProvider : IDialogProvider
{
    public async Task<MessageBoxResult> Show(string message, string caption, MessageBoxType type, TimeSpan? timeout = null)
    {
        return await MessageBox.Show(message, caption, type, timeout);
    }
}

