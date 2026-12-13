using DataToDecision.Web.Data;
using DataToDecision.Web.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.BackgroundJobs;

/// <summary>Hosted service that executes the queued jobs, a few at a time, each in its own DI scope.</summary>
public class BackgroundJobRunner : BackgroundService
{
    private const int MaxParallelJobs = 2;

    private readonly IBackgroundJobQueue _queue;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<BackgroundJobRunner> _logger;

    public BackgroundJobRunner(IBackgroundJobQueue queue, IServiceScopeFactory scopes, ILogger<BackgroundJobRunner> logger)
    {
        _queue = queue;
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RequeueInterruptedJobsAsync(stoppingToken);

        await Parallel.ForEachAsync(_queue.DequeueAllAsync(stoppingToken),
            new ParallelOptions { MaxDegreeOfParallelism = MaxParallelJobs, CancellationToken = stoppingToken },
            async (job, ct) =>
            {
                using var scope = _scopes.CreateScope();
                try
                {
                    switch (job.Kind)
                    {
                        case JobKind.Profiling:
                            await scope.ServiceProvider.GetRequiredService<ProfilingJob>().RunAsync(job.DatasetId, ct);
                            break;
                        case JobKind.Cleaning:
                            await scope.ServiceProvider.GetRequiredService<CleaningJob>().RunAsync(job.DatasetId, ct);
                            break;
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    // Shutdown: the dataset keeps its busy status and is queued again at the next start.
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "{Kind} job failed for dataset {DatasetId}", job.Kind, job.DatasetId);
                }
            });
    }

    private async Task RequeueInterruptedJobsAsync(CancellationToken ct)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var busy = await db.Datasets
                .Where(d => d.Status == DatasetStatuses.Uploaded || d.Status == DatasetStatuses.Profiling || d.Status == DatasetStatuses.Cleaning)
                .Select(d => new { d.Id, d.Status })
                .ToListAsync(ct);
            foreach (var d in busy)
            {
                var kind = d.Status == DatasetStatuses.Cleaning ? JobKind.Cleaning : JobKind.Profiling;
                await _queue.EnqueueAsync(new JobRequest(kind, d.Id), ct);
            }
            if (busy.Count > 0)
            {
                _logger.LogInformation("Re-queued {Count} interrupted job(s)", busy.Count);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Could not re-queue interrupted jobs");
        }
    }
}
