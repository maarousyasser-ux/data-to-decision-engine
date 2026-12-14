using DataToDecision.Web.Data;
using DataToDecision.Web.Services.Datasets;
using DataToDecision.Web.Services.Engine;

namespace DataToDecision.Web.BackgroundJobs;

/// <summary>"Recalculate": rebuilds KPI and insights of the current cleaned data (RF-57).</summary>
public class AnalysisJob
{
    private readonly AppDbContext _db;
    private readonly IDatasetService _datasets;
    private readonly ILogger<AnalysisJob> _logger;

    public AnalysisJob(AppDbContext db, IDatasetService datasets, ILogger<AnalysisJob> logger)
    {
        _db = db;
        _datasets = datasets;
        _logger = logger;
    }

    /// <returns>The user message when the job failed, null on success.</returns>
    public async Task<string?> RunAsync(int datasetId, CancellationToken ct)
    {
        var dataset = await _db.Datasets.FindAsync(new object[] { datasetId }, ct);
        if (dataset is null) return null;
        try
        {
            await _datasets.RefreshAnalyticsAsync(dataset, ct);
            return null;
        }
        catch (EngineException ex)
        {
            _logger.LogWarning(ex, "Recalculation failed for dataset {DatasetId}", datasetId);
            return ex.Message;
        }
    }
}
