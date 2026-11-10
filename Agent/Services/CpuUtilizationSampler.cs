using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Zepwire.Shared.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services;

public interface ICpuUtilizationSampler : IHostedService
{
    double CurrentUtilization { get; }
}

internal class CpuUtilizationSampler : BackgroundService, ICpuUtilizationSampler
{
    private readonly HashSet<int> _ignoredProcesses = new();
    private readonly IElevationDetector _elevationDetector;
    private readonly ILogger<CpuUtilizationSampler> _logger;
    private readonly IServiceProvider _serviceProvider;
    private double _currentUtilization;
    private int _highCpuTicks;

    public CpuUtilizationSampler(
        IElevationDetector elevationDetector,
        IServiceProvider serviceProvider,
        ILogger<CpuUtilizationSampler> logger)
    {
        _elevationDetector = elevationDetector;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public double CurrentUtilization => _currentUtilization;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Allow host startup to continue immediately.
        await Task.Yield();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var currentUtil = await GetCpuUtilization(stoppingToken);
                Interlocked.Exchange(ref _currentUtilization, currentUtil);

                if (currentUtil > 0.90) // 90% threshold
                {
                    _highCpuTicks++;
                    if (_highCpuTicks == 3) // 15 seconds sustained
                    {
                        _logger.LogWarning("CPU utilization is critically high ({Util}%). Sending telemetry alert.", (currentUtil * 100).ToString("F1"));
                        try 
                        {
                            var hubConnection = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<IAgentHubConnection>(_serviceProvider);
                            await hubConnection.SendTelemetryAlert($"High CPU Utilization Detected: {(currentUtil * 100):F1}%");
                        }
                        catch { }
                    }
                }
                else
                {
                    _highCpuTicks = 0;
                }

                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (TaskCanceledException)
            {
                _logger.LogInformation("Task canceled while taking CPU utilization sample.  Application may be shutting down.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while getting CPU utilization sample.");
            }
        }
    }

    private async Task<double> GetCpuUtilization(CancellationToken cancelToken)
    {
        double totalUtilization = 0;
        var utilizations = new Dictionary<int, Tuple<DateTimeOffset, TimeSpan>>();
        var processes = Process.GetProcesses();

        // If we're on Windows and not running in an elevated process,
        // don't try to get CPU utilization for session 0 processes. It
        // will throw.
        if (OperatingSystem.IsWindows() &&
            !_elevationDetector.IsElevated())
        {

            processes = processes.Where(x => x.SessionId != 0).ToArray();
        }

        foreach (var proc in processes)
        {
            if (cancelToken.IsCancellationRequested)
            {
                return 0;
            }


            try
            {
                // Processes in other sessions (e.g. session 0) will be inaccessible
                // when debugging in a non-privileged process.  This prevents errors
                // from clogging up the output window.
                if (_ignoredProcesses.Contains(proc.Id))
                {
                    continue;
                }

                var startTime = DateTimeOffset.Now;
                var startCpuUsage = proc.TotalProcessorTime;
                utilizations.Add(proc.Id, new Tuple<DateTimeOffset, TimeSpan>(startTime, startCpuUsage));
            }
            catch
            {
                _ignoredProcesses.Add(proc.Id);
                continue;
            }
        }

        await Task.Delay(1_000, cancelToken);

        foreach (var kvp in utilizations)
        {
            if (cancelToken.IsCancellationRequested)
            {
                return 0;
            }

            var endTime = DateTimeOffset.Now;
            try
            {
                var proc = Process.GetProcessById(kvp.Key);
                var startTime = kvp.Value.Item1;
                var startCpuUsage = kvp.Value.Item2;
                var endCpuUsage = proc.TotalProcessorTime;
                var cpuUsedMs = (endCpuUsage - startCpuUsage).TotalMilliseconds;
                var totalMsPassed = (endTime - startTime).TotalMilliseconds;
                var cpuUsageTotal = cpuUsedMs / (Environment.ProcessorCount * totalMsPassed);
                totalUtilization += cpuUsageTotal;
            }
            catch
            {
                continue;
            }
        }

        return totalUtilization;
    }
}