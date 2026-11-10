using Zepwire.Shared.Services;

namespace Zepwire.Server.Services;

public class ScriptDispatchJobWorker : BackgroundService
{
    public const string ScriptDispatchJobType = "script-dispatch";

    private static readonly SemaphoreSlim _dispatchLock = new(1, 1);
    private const string DispatchLockKey = "Zepwire_ScriptDispatch_Lock";
    private static readonly TimeSpan DispatchLockTtl = TimeSpan.FromMinutes(5);

    private readonly IJobQueue _jobQueue;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<ScriptDispatchJobWorker> _logger;
    private readonly StackExchange.Redis.IDatabase? _redisDb;

    public ScriptDispatchJobWorker(
        IJobQueue jobQueue,
        IServiceProvider serviceProvider,
        ILogger<ScriptDispatchJobWorker> logger,
        StackExchange.Redis.IConnectionMultiplexer? redis = null)
    {
        _jobQueue = jobQueue;
        _serviceProvider = serviceProvider;
        _logger = logger;
        _redisDb = redis?.GetDatabase();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in _jobQueue.ConsumeAllAsync(stoppingToken))
        {
            if (!string.Equals(job.Type, ScriptDispatchJobType, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                await DispatchPendingScriptRunsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while processing script dispatch job.");
            }
        }
    }

    public async Task DispatchPendingScriptRunsAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _serviceProvider.CreateScope();
        var scriptScheduleDispatcher = scope.ServiceProvider.GetRequiredService<IScriptScheduleDispatcher>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<ScriptDispatchJobWorker>>();

        // Use a distributed lock when Redis is configured so only one server
        // instance dispatches due schedules; fall back to the process-local
        // semaphore for single-node deployments.
        var redisToken = Guid.NewGuid().ToString("N");

        if (_redisDb is not null)
        {
            if (!await _redisDb.LockTakeAsync(DispatchLockKey, redisToken, DispatchLockTtl))
            {
                logger.LogWarning("Script schedule dispatch skipped - another server instance is already dispatching.");
                return;
            }
        }
        else if (!await _dispatchLock.WaitAsync(0, cancellationToken))
        {
            logger.LogWarning("Script schedule dispatch skipped - another dispatch is already in progress.");
            return;
        }

        try
        {
            await scriptScheduleDispatcher.DispatchPendingScriptRuns();
        }
        finally
        {
            if (_redisDb is not null)
            {
                await _redisDb.LockReleaseAsync(DispatchLockKey, redisToken);
            }
            else
            {
                _dispatchLock.Release();
            }
        }
    }
}
