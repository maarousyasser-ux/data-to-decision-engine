using DataToDecision.Web.Infrastructure;
using DataToDecision.Web.Models.Entities;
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
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var record = await db.ProcessingJobs.FindAsync(new object[] { job.JobId }, ct);
                if (record is null) return; // dataset deleted while the job was waiting

                Correlation.Id = record.CorrelationId;
                using var log = _logger.BeginScope("CorrelationId:{CorrelationId}", record.CorrelationId);
                string? error = null;
                try
                {
                    record.Status = JobStatuses.Running;
                    record.StartedAt = DateTime.UtcNow;
                    record.ProgressPct = 10;
                    await db.SaveChangesAsync(ct);

                    var sp = scope.ServiceProvider;
                    error = job.Kind switch
                    {
                        JobKind.Profiling => await sp.GetRequiredService<ProfilingJob>().RunAsync(job.DatasetId, ct),
                        JobKind.Cleaning => await sp.GetRequiredService<CleaningJob>().RunAsync(job.DatasetId, ct),
                        _ => await sp.GetRequiredService<AnalysisJob>().RunAsync(job.DatasetId, ct),
                    };
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return; // Shutdown: the job stays active and is queued again at the next start.
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "{Kind} job failed for dataset {DatasetId}", job.Kind, job.DatasetId);
                    error = "Unexpected error while processing the file.";
                }

                try
                {
                    record.Status = error is null ? JobStatuses.Succeeded : JobStatuses.Failed;
                    record.ProgressPct = 100;
                    record.FinishedAt = DateTime.UtcNow;
                    record.ErrorCode = error is null ? null : $"{job.Kind}Failed";
                    record.ErrorMessage = error is { Length: > 500 } ? error[..500] : error;
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateException ex)
                {
                    _logger.LogWarning(ex, "Could not close job {JobId}", job.JobId);
                }
            });
    }

    private async Task RequeueInterruptedJobsAsync(CancellationToken ct)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var active = await db.ProcessingJobs
                .Where(j => j.Status == JobStatuses.Queued || j.Status == JobStatuses.Running)
                .ToListAsync(ct);

            foreach (var j in active)
            {
                if (Enum.TryParse<JobKind>(j.JobType, out var kind))
                    await _queue.EnqueueAsync(new JobRequest(kind, j.DatasetId, j.Id), ct);
            }

            if (active.Count > 0)
            {
                _logger.LogInformation("Re-queued {Count} interrupted job(s)", active.Count);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Could not re-queue interrupted jobs");
        }
    }
}
