using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Services.Engine;
using DataToDecision.Web.Services.Storage;

namespace DataToDecision.Web.Services.Engine;

public sealed class TestEngineClient : IPythonEngineClient
{
    private readonly IFileStorageService _storage;

    public TestEngineClient(IFileStorageService storage)
    {
        _storage = storage;
    }

    public Task<bool> HealthAsync(CancellationToken ct = default) => Task.FromResult(true);

    public Task<ProfileResponse> ProfileAsync(ProfileRequest request, CancellationToken ct = default)
    {
        using var stream = _storage.OpenRead(request.FileRef);
        var table = TabularFile.Read(stream, request.FileRef);
        return Task.FromResult(new ProfileResponse
        {
            RowCount = table.Rows.Count,
            ColumnCount = table.Headers.Count,
            QualityScore = 50,
            Columns = table.Headers.Select((name, index) => new ColumnProfileDto
            {
                Name = name,
                DetectedType = "Text",
            }).ToList(),
        });
    }

    public Task<CleanPreviewResponse> PreviewCleanAsync(CleanPreviewRequest request, CancellationToken ct = default)
    {
        using var stream = _storage.OpenRead(request.FileRef);
        var table = TabularFile.Read(stream, request.FileRef);
        var before = new List<string?> { "2026-01", "10", null };
        var after = new List<string?> { "2026-01", "10", "11" };
        var columnIndex = string.IsNullOrEmpty(request.Step.ColumnName)
            ? -1
            : table.Headers.IndexOf(request.Step.ColumnName);
        if (columnIndex >= 0)
        {
            before = table.Rows
                .FirstOrDefault(row => string.IsNullOrWhiteSpace(row.Values[columnIndex]))?.Values.ToList()
                ?? table.Rows.FirstOrDefault()?.Values.ToList()
                ?? before;
            after = before.ToList();
            if (after.Count > columnIndex)
            {
                after[columnIndex] = "cleaned";
            }
        }
        return Task.FromResult(new CleanPreviewResponse
        {
            Columns = table.Headers,
            Before = new() { before },
            After = new() { after },
            HighlightColumn = request.Step.ColumnName,
            AffectedRows = 1,
            ProjectedScore = 80,
        });
    }

    public async Task<CleanApplyResponse> ApplyCleanAsync(CleanApplyRequest request, CancellationToken ct = default)
    {
        using var stream = _storage.OpenRead(request.FileRef);
        var table = TabularFile.Read(stream, request.FileRef);
        var active = request.Steps.OrderBy(s => s.Order).ToList();

        var headers = table.Headers.ToList();
        var rows = table.Rows.Select(row => row.Values.ToArray()).ToList();
        var stepResults = new List<StepResultDto>();

        foreach (var step in active)
        {
            var affected = 0;
            if (step.Action is "dedupe_keep_first" or "dedupe_keep_last")
            {
                var before = rows.Count;
                var seen = new HashSet<string>();
                rows = rows.Where(row => seen.Add(string.Join("\u001f", row))).ToList();
                affected = before - rows.Count;
            }
            else if (!string.IsNullOrEmpty(step.ColumnName))
            {
                var column = headers.IndexOf(step.ColumnName);
                if (column >= 0)
                {
                    foreach (var row in rows.Where(row => string.IsNullOrWhiteSpace(row[column])))
                    {
                        row[column] = "1";
                        affected++;
                    }
                }
            }
            stepResults.Add(new StepResultDto { Order = step.Order, AffectedRows = affected });
        }

        var outputRef = request.OutputRef;
        await using var output = _storage.OpenWrite(outputRef);
        await using var writer = new StreamWriter(output);
        await writer.WriteLineAsync(string.Join(",", headers));
        foreach (var row in rows)
        {
            await writer.WriteLineAsync(string.Join(",", row));
        }

        return new CleanApplyResponse
        {
            OutputRef = outputRef,
            RowCount = rows.Count,
            ColumnCount = headers.Count,
            QualityScore = 80,
            StepResults = stepResults,
        };
    }

    public Task<AnalyzeResponse> AnalyzeAsync(AnalyzeRequest request, CancellationToken ct = default)
    {
        return Task.FromResult(new AnalyzeResponse
        {
            Kpis = new KpiDto(),
            Monthly = new List<PeriodValueDto>(),
            ByCategory = new List<CategoryValueDto>(),
            Categories = new List<string>(),
            Regions = new List<string>(),
        });
    }

    public Task<InsightsResponse> InsightsAsync(InsightsRequest request, CancellationToken ct = default)
    {
        return Task.FromResult(new InsightsResponse { Insights = new() });
    }
}
