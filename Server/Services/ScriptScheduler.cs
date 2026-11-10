using Zepwire.Shared.Utilities;
using Zepwire.Shared.Services;

namespace Zepwire.Server.Services;

public class ScriptScheduler : IHostedService, IDisposable
{
    private readonly TimeSpan _timerInterval = EnvironmentHelper.IsDebug ?
        TimeSpan.FromSeconds(30) :
        TimeSpan.FromMinutes(10);

    private readonly IJobQueue _jobQueue;
    private System.Timers.Timer? _schedulerTimer;

    public ScriptScheduler(IJobQueue jobQueue)
    {
        _jobQueue = jobQueue;
    }

    public void Dispose()
    {
        _schedulerTimer?.Dispose();
        GC.SuppressFinalize(this);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _schedulerTimer?.Dispose();
        _schedulerTimer = new System.Timers.Timer(_timerInterval);
        _schedulerTimer.Elapsed += SchedulerTimer_Elapsed;
        _schedulerTimer.Start();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _schedulerTimer?.Dispose();
        return Task.CompletedTask;
    }

    private void SchedulerTimer_Elapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        _ = PublishScriptDispatchJob();
    }

    public async Task PublishScriptDispatchJob()
    {
        try
        {
            await _jobQueue.PublishAsync(new JobMessage(
                ScriptDispatchJobWorker.ScriptDispatchJobType,
                "Dispatch due script runs."));
        }
        catch (Exception ex)
        {
            // Queue capacity is bounded; log and retry on the next timer tick.
            System.Console.WriteLine($"Failed to publish script dispatch job: {ex.Message}");
        }
    }
}
