using Zepwire.Desktop.Shared.Reactive;
using System.Windows.Input;

namespace Zepwire.Desktop.UI.ViewModels.Fakes;

public class FakeHostNamePromptViewModel : FakeBrandedViewModelBase, IHostNamePromptViewModel
{
    public string Host { get; set; } = "https://localhost:7024";
    public string OrganizationId { get; set; } = "0";

    public ICommand OKCommand => new RelayCommand(() => { });
}
