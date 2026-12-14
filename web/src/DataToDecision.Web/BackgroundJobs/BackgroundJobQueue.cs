using System.Collections.Concurrent;
using System.Threading.Channels;

namespace DataToDecision.Web.BackgroundJobs;

public enum JobKind
{
    Profiling,
    Cleaning,
    Analysis,
}

public record JobRequest(JobKind Kind, int DatasetId, int JobId);

/// <summary>In-memory queue of long treatments. The status of each dataset is persisted in the database,
/// so jobs interrupted by a restart are queued again at startup (see BackgroundJobRunner).</summary>
public interface IBackgroundJobQueue
{
    ValueTask EnqueueAsync(JobRequest job, CancellationToken ct = default);
    IAsyncEnumerable<JobRequest> DequeueAllAsync(CancellationToken ct);
}

public class BackgroundJobQueue : IBackgroundJobQueue
{
    private readonly Channel<JobRequest> _channel = Channel.CreateUnbounded<JobRequest>(new UnboundedChannelOptions { SingleReader = false });

    public ValueTask EnqueueAsync(JobRequest job, CancellationToken ct = default) => _channel.Writer.WriteAsync(job, ct);

    public IAsyncEnumerable<JobRequest> DequeueAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

/// <summary>Approximate progress (0–100) of running jobs, read by GET /Datasets/Status/{id}.</summary>
public class JobProgressTracker
{
    private readonly ConcurrentDictionary<int, int> _progress = new();

    public void Set(int datasetId, int percent) => _progress[datasetId] = Math.Clamp(percent, 0, 100);
    public int? Get(int datasetId) => _progress.TryGetValue(datasetId, out var p) ? p : null;
    public void Clear(int datasetId) => _progress.TryRemove(datasetId, out _);
}
