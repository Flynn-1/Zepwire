using Avalonia.Controls;
using Avalonia.Threading;
using Zepwire.Desktop.Shared.Reactive;
using Microsoft.Extensions.Logging;
using System.Windows.Input;
using Zepwire.Desktop.Shared.Services;


namespace Zepwire.Desktop.UI.ViewModels;

public interface IPromptForAccessWindowViewModel : IBrandedViewModelBase
{
    string OrganizationName { get; set; }
    bool PromptResult { get; set; }
    string RequesterName { get; set; }
    string RequestMessage { get; }
    ICommand SetResultNo { get; }
    ICommand SetResultYes { get; }
    double CountdownFraction { get; }
    int SecondsRemaining { get; }
    void StartCountdown();
    void StopCountdown();
}

public class PromptForAccessWindowViewModel : BrandedViewModelBase, IPromptForAccessWindowViewModel
{
    public static readonly TimeSpan PromptTimeout = TimeSpan.FromSeconds(60);

    private DispatcherTimer? _countdownTimer;
    private DateTime _countdownDeadline;
    public PromptForAccessWindowViewModel(
        string requesterName,
        string organizationName,
        IBrandingProvider brandingProvider,
        IUiDispatcher dispatcher,
        ILogger<BrandedViewModelBase> logger)
        : base(brandingProvider, dispatcher, logger)
    {
        if (!string.IsNullOrWhiteSpace(requesterName))
        {
            RequesterName = requesterName;
        }

        if (!string.IsNullOrWhiteSpace(organizationName))
        {
            OrganizationName = organizationName;
        }
    }

    public string OrganizationName
    {
        get => Get<string>() ?? "your IT provider";
        set
        {
            Set(value);
            NotifyPropertyChanged(nameof(RequestMessage));
        }

    }

    public bool PromptResult { get; set; }

    public string RequesterName
    {
        get => Get<string>() ?? "a technician";
        set
        {
            Set(value);
            NotifyPropertyChanged(nameof(RequestMessage));
        }
    }

    public string RequestMessage
    {
        get
        {
            if ((string.IsNullOrWhiteSpace(RequesterName) || RequesterName == "a technician") &&
                (string.IsNullOrWhiteSpace(OrganizationName) || OrganizationName == "your IT provider"))
            {
                return "Would you like to allow a technician to take control?";
            }
            if (string.IsNullOrWhiteSpace(RequesterName) || RequesterName == "a technician")
            {
                return $"Would you like to allow a technician from {OrganizationName} to take control?";
            }
            return $"Would you like to allow {RequesterName} from {OrganizationName} to take control?";
        }
    }
    public double CountdownFraction
    {
        get => Get<double>(1d);
        private set => Set(value);
    }

    public int SecondsRemaining
    {
        get => Get<int>((int)PromptTimeout.TotalSeconds);
        private set => Set(value);
    }

    public void StartCountdown()
    {
        StopCountdown();
        CountdownFraction = 1d;
        SecondsRemaining = (int)PromptTimeout.TotalSeconds;
        _countdownDeadline = DateTime.UtcNow + PromptTimeout;
        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _countdownTimer.Tick += OnCountdownTick;
        _countdownTimer.Start();
    }

    public void StopCountdown()
    {
        if (_countdownTimer is null)
        {
            return;
        }

        _countdownTimer.Tick -= OnCountdownTick;
        _countdownTimer.Stop();
        _countdownTimer = null;
    }

    private void OnCountdownTick(object? sender, EventArgs e)
    {
        var remaining = _countdownDeadline - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            CountdownFraction = 0d;
            SecondsRemaining = 0;
            StopCountdown();
            return;
        }

        CountdownFraction = Math.Clamp(remaining.TotalSeconds / PromptTimeout.TotalSeconds, 0d, 1d);
        SecondsRemaining = (int)Math.Ceiling(remaining.TotalSeconds);
    }

    public ICommand SetResultNo => new RelayCommand<Window>(window =>
    {
        StopCountdown();
        PromptResult = false;
        if (window is not null)
        {
            window.Close();
        }
    });

    public ICommand SetResultYes => new RelayCommand<Window>(window =>
    {
        StopCountdown();
        PromptResult = true;
        if (window is not null)
        {
            window.Close();
        }
    });
}
