using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Zepwire.Desktop.UI.ViewModels;

namespace Zepwire.Desktop.UI.Views;

public partial class PromptForAccessWindow : Window
{
    public PromptForAccessWindow()
    {
        InitializeComponent();
        Loaded += Window_Loaded;
        Closed += Window_Closed;
    }

    private void Window_Loaded(object? sender, RoutedEventArgs e)
    {
        Topmost = true;
        if (DataContext is IPromptForAccessWindowViewModel viewModel)
        {
            viewModel.StartCountdown();
        }
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        if (DataContext is IPromptForAccessWindowViewModel viewModel)
        {
            viewModel.StopCountdown();
        }
    }

    private void Header_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void CloseButton_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
