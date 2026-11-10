using Avalonia.Controls;
using System.Windows.Input;
using Microsoft.Extensions.Logging;
using Zepwire.Desktop.Shared.Reactive;
using Zepwire.Desktop.Shared.Services;

namespace Zepwire.Desktop.UI.ViewModels;

public interface IHostNamePromptViewModel : IBrandedViewModelBase
{
    string Host { get; set; }
    string OrganizationId { get; set; }
    ICommand OKCommand { get; }
}

public class HostNamePromptViewModel : BrandedViewModelBase, IHostNamePromptViewModel
{
    public HostNamePromptViewModel(
        IBrandingProvider brandingProvider,
        IUiDispatcher dispatcher,
        ILogger<HostNamePromptViewModel> logger)
        : base(brandingProvider, dispatcher, logger)
    {
        OKCommand = new RelayCommand<Window>(x => x?.Close());
    }

    public string Host
    {
        get => Get<string>() ?? "http://localhost:5000";
        set => Set(value);
    }

    public string OrganizationId
    {
        get => Get<string>() ?? "0";
        set => Set(value);
    }

    public ICommand OKCommand { get; }
}
