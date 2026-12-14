using DataToDecision.Web.BackgroundJobs;
using DataToDecision.Web.Data;
using DataToDecision.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.Services.Jobs;

public interface IProcessingJobService
{
    /// <summary>Queues a job. Returns false when the dataset already has an active one (RF-64).</summary>
    Task<bool> TryStartAsync(int datasetId, JobKind kind, CancellationToken ct = default);

    Task<bool> HasActiveJobAsync(int datasetId, CancellationToken ct = default);
}

public class ProcessingJobService : IProcessingJobService
{
    public const string BusyMessage = "A treatment is already running on this dataset. Wait until it is finished.";

    private readonly AppDbContext _db;
    private readonly IBackgroundJobQueue _queue;

    public ProcessingJobService(AppDbContext db, IBackgroundJobQueue queue)
    {
        _db = db;
        _queue = queue;
    }

    public Task<bool> HasActiveJobAsync(int datasetId, CancellationToken ct = default) =>
        _db.ProcessingJobs.AnyAsync(j => j.DatasetId == datasetId && (j.Status == JobStatuses.Queued || j.Status == JobStatuses.Running), ct);

    public async Task<bool> TryStartAsync(int datasetId, JobKind kind, CancellationToken ct = default)
    {
        if (await HasActiveJobAsync(datasetId, ct)) return false;

        var job = new ProcessingJob { DatasetId = datasetId, JobType = kind.ToString() };
        _db.ProcessingJobs.Add(job);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Two requests at the same time: the unique index refused the second one.
            _db.Entry(job).State = EntityState.Detached;
            return false;
        }

        await _queue.EnqueueAsync(new JobRequest(kind, datasetId, job.Id), ct);
        return true;
    }
}
