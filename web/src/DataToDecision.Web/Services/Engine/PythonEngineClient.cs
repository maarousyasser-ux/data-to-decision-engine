using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Services.Storage;

namespace DataToDecision.Web.Services.Engine;

/// <summary>
/// Adapter between the web application and the Python service in engine/. It translates the web DTOs to the
/// JSON the engine accepts today (snake_case, "strategy/column/params" steps) and back.
/// BaseAddress, timeout and the X-API-Key header are configured in ServiceCollectionExtensions.
/// </summary>
public class PythonEngineClient : IPythonEngineClient
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions EngineJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
    };
    private const int PreviewPool = 1000;

    private readonly HttpClient _http;
    private readonly IFileStorageService _storage;
    private readonly ILogger<PythonEngineClient> _logger;

    public PythonEngineClient(HttpClient http, IFileStorageService storage, ILogger<PythonEngineClient> logger)
    {
        _http = http;
        _storage = storage;
        _logger = logger;
    }

    public async Task<bool> HealthAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await _http.GetAsync("health", ct);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "Engine health check failed");
            return false;
        }
    }

    public async Task<ProfileResponse> ProfileAsync(ProfileRequest request, CancellationToken ct = default)
    {
        var path = _storage.ResolvePath(request.FileRef);
        var root = await PostAsync("profile", new { file_path = path }, ct);
        return Read(() =>
        {
            var samples = ReadSamples(request.FileRef);
            var rows = root.GetProperty("row_count").GetInt32();
            var response = new ProfileResponse
            {
                RowCount = rows,
                ColumnCount = root.GetProperty("column_count").GetInt32(),
                DuplicateRows = root.GetProperty("duplicate_count").GetInt32(),
                QualityScore = Score(root.GetProperty("quality_score")),
            };

            foreach (var c in root.GetProperty("column_profiles_list").EnumerateArray())
            {
                var name = c.GetProperty("column").GetString()!;
                var type = request.TypeOverrides?.GetValueOrDefault(name) ?? c.GetProperty("type").GetString()!;
                var missing = c.GetProperty("missing").GetInt32();
                var issues = c.GetProperty("issues").EnumerateArray().Select(i => i.GetString()!).ToList();
                var outliers = c.TryGetProperty("outliers", out var o) ? o.GetInt32() : 0;
                var format = issues.Any(i => i is "Mixed date formats" or "Case differences" or "Inconsistent text whitespace");

                var column = new ColumnProfileDto
                {
                    Name = name,
                    DetectedType = type,
                    MissingPct = Math.Round((decimal)c.GetProperty("missing_pct").GetDouble(), 1),
                    IssueDetail = issues.Count == 0 ? null : string.Join("; ", issues),
                    SampleValues = samples.GetValueOrDefault(name) ?? new(),
                };
                (column.IssueType, column.SuggestedStrategy, column.SuggestedFix) =
                    outliers > 0 ? ("Outliers", "cap_iqr", "Cap outliers to IQR limits")
                    : issues.Contains("Mixed date formats") ? ("Format", "standardize_dates", "Standardize dates (YYYY-MM-DD)")
                    : issues.Contains("Case differences") ? ("Format", "normalize_case", "Normalize case")
                    : format ? ("Format", (string?)null, "Clean up spaces")
                    : missing > 0 ? ("Missing", type == "Number" ? "fill_median" : "fill_mode",
                        type == "Number" ? "Fill missing with median" : "Fill missing with mode")
                    : ("None", (string?)null, (string?)null);

                response.MissingCells += missing;
                response.OutlierCount += outliers;
                if (format) response.FormatIssues++;
                response.Columns.Add(column);
            }

            var cells = (long)rows * response.ColumnCount;
            response.MissingPct = cells == 0 ? 0 : Math.Round(100m * response.MissingCells / cells, 1);
            return response;
        });
    }

    public async Task<CleanPreviewResponse> PreviewCleanAsync(CleanPreviewRequest request, CancellationToken ct = default)
    {
        var path = _storage.ResolvePath(request.FileRef);
        var previous = request.Steps.Select(ToEngineStep).ToList();
        var all = previous.Append(ToEngineStep(request.Step)).ToList();

        // Same seed and size on both calls, so both samples contain the same rows.
        var before = await PostAsync("clean/preview", new { file_path = path, steps = previous, sample_size = PreviewPool }, ct);
        var after = await PostAsync("clean/preview", new { file_path = path, steps = all, sample_size = PreviewPool }, ct);

        return Read(() =>
        {
            var columns = after.GetProperty("columns").EnumerateArray().Select(x => x.GetString()!).ToList();
            var previousRows = before.GetProperty("rows").EnumerateArray().ToDictionary(r => r.GetProperty("index").ToString());
            var samples = new List<(List<string?> Before, List<string?>? After, bool Changed)>();

            foreach (var row in after.GetProperty("rows").EnumerateArray())
            {
                JsonElement? earlier = null;
                if (previousRows.TryGetValue(row.GetProperty("index").ToString(), out var p))
                {
                    if (p.GetProperty("after").ValueKind == JsonValueKind.Null) continue; // already removed
                    earlier = p.GetProperty("after");
                }

                var raw = row.GetProperty("before");
                var was = columns.Select(c => Text(earlier is { } e && e.TryGetProperty(c, out var v) ? v : raw.GetProperty(c))).ToList();
                var now = row.GetProperty("after");
                var will = now.ValueKind == JsonValueKind.Null ? null : columns.Select(c => Text(now.GetProperty(c))).ToList();
                samples.Add((was, will, will is null || !was.SequenceEqual(will)));
            }

            var shown = samples.OrderByDescending(s => s.Changed).Take(request.SampleSize).ToList();
            var logs = after.GetProperty("logs").EnumerateArray().ToList();
            return new CleanPreviewResponse
            {
                Columns = columns,
                Before = shown.Select(s => s.Before).ToList(),
                After = shown.Select(s => s.After).ToList(),
                HighlightColumn = request.Step.ColumnName,
                AffectedRows = logs.Count == 0 ? 0 : logs[^1].GetProperty("changed_count").GetInt32(),
                ProjectedScore = Score(after.GetProperty("score")),
            };
        });
    }

    public async Task<CleanApplyResponse> ApplyCleanAsync(CleanApplyRequest request, CancellationToken ct = default)
    {
        var steps = request.Steps.OrderBy(s => s.Order).ToList();
        var body = new { file_path = _storage.ResolvePath(request.FileRef), steps = steps.Select(ToEngineStep).ToList() };
        var result = await PostAsync("clean/apply", body, ct);

        // The engine chooses the file name; only the name is trusted and it must exist in our storage.
        var outputRef = Read(() => $"{FileStorageService.CleanedFolder}/{Path.GetFileName(result.GetProperty("output_path").GetString()!)}");
        if (!_storage.Exists(outputRef))
        {
            throw new EngineException("The analysis service does not use the same storage folder as the web application.");
        }
        var profile = await PostAsync("profile", new { file_path = _storage.ResolvePath(outputRef) }, ct);

        return Read(() => new CleanApplyResponse
        {
            OutputRef = outputRef,
            RowCount = result.GetProperty("rows_after").GetInt32(),
            ColumnCount = profile.GetProperty("column_count").GetInt32(),
            QualityScore = Score(result.GetProperty("score")),
            StepResults = result.GetProperty("logs").EnumerateArray()
                .Select((log, i) => new StepResultDto { Order = steps[i].Order, AffectedRows = log.GetProperty("changed_count").GetInt32() })
                .ToList(),
        });
    }

    public async Task<AnalyzeResponse> AnalyzeAsync(AnalyzeRequest request, CancellationToken ct = default)
    {
        var filters = request.Filters is null ? null : new
        {
            from = request.Filters.From,
            to = request.Filters.To,
            category = request.Filters.Category,
            region = request.Filters.Region,
        };
        var root = await PostAsync("analyze", new
        {
            file_path = _storage.ResolvePath(request.FileRef),
            mapping = request.Mapping,
            filters,
            one_row_per_order = request.OneRowPerOrder,
            comparison = request.Comparison ?? "previousMonth",
        }, ct);
        return Read(() =>
            JsonSerializer.Deserialize<AnalyzeResponse>(root.GetRawText(), EngineJson)
            ?? throw new JsonException("The analyze response was empty."));
    }

    public async Task<InsightsResponse> InsightsAsync(InsightsRequest request, CancellationToken ct = default)
    {
        var root = await PostAsync("insights", new
        {
            file_path = _storage.ResolvePath(request.FileRef),
            mapping = request.Mapping,
            rules = request.Rules.Select(rule => new
            {
                rule_key = rule.RuleKey,
                threshold = rule.Threshold,
                enabled = rule.Enabled,
            }),
            one_row_per_order = request.OneRowPerOrder,
        }, ct);
        return Read(() =>
            JsonSerializer.Deserialize<InsightsResponse>(root.GetRawText(), EngineJson)
            ?? throw new JsonException("The insights response was empty."));
    }

    /// <summary>Screen action keys (CleaningViewModel) to engine registry names.</summary>
    private static object ToEngineStep(CleanStepDto step)
    {
        var parameters = new Dictionary<string, object?>();
        var strategy = step.Action;
        switch (step.Action)
        {
            case "drop_missing_rows":
                strategy = "drop_rows";
                break;
            case "dedupe_keep_first" or "dedupe_keep_last":
                strategy = "remove_duplicates";
                parameters["keep"] = step.Action.EndsWith("last", StringComparison.Ordinal) ? "last" : "first";
                break;
            case "fill_constant":
                var value = step.Parameters.GetValueOrDefault("value");
                parameters["value"] = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                    && double.IsFinite(number) ? number : value;
                break;
            case "drop_outliers" or "trim_whitespace":
                throw new EngineException("The Python engine does not support this fix yet. Undo it or choose another one.") { IsInputError = true };
        }
        return new { strategy, column = step.ColumnName, @params = parameters };
    }

    private Dictionary<string, List<string?>> ReadSamples(string fileRef)
    {
        using var stream = _storage.OpenRead(fileRef);
        var table = TabularFile.Read(stream, fileRef);
        var samples = new Dictionary<string, List<string?>>();
        for (var i = 0; i < table.Headers.Count; i++)
        {
            samples[table.Headers[i]] = table.Rows.Select(r => r.Values[i])
                .Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().Take(5).ToList();
        }
        return samples;
    }

    private static int Score(JsonElement value) => (int)Math.Round(value.GetDouble(), MidpointRounding.AwayFromZero);

    private static string? Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.String => value.GetString(),
        _ => value.GetRawText(),
    };

    private T Read<T>(Func<T> map)
    {
        try
        {
            return map();
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException or ArgumentOutOfRangeException or JsonException)
        {
            _logger.LogError(ex, "Engine response does not match the expected shape");
            throw new EngineException("The analysis service returned an unexpected answer.", ex);
        }
    }

    private async Task<JsonElement> PostAsync(string path, object body, CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsJsonAsync(path, body, ct);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Engine call {Path} timed out", path);
            throw new EngineException("The analysis service took too long to answer. Please try again.", ex);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Engine call {Path} failed: service unreachable", path);
            throw new EngineException("The analysis service is not available. Please try again in a moment.", ex);
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                try
                {
                    return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                }
                catch (JsonException ex)
                {
                    _logger.LogError(ex, "Engine call {Path}: answer is not JSON", path);
                    throw new EngineException("The analysis service returned an unexpected answer.", ex);
                }
            }

            var detail = await ReadErrorAsync(response, ct);
            _logger.LogWarning("Engine call {Path} returned {Status}: {Detail}", path, (int)response.StatusCode, detail);

            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity or HttpStatusCode.NotFound)
            {
                throw new EngineException(detail ?? "The file could not be processed.") { IsInputError = true };
            }
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new EngineException("The web application is not authorized to call the analysis service (check the internal API key).");
            }
            throw new EngineException("The analysis service failed to process the request.");
        }
    }

    /// <summary>The engine answers { "detail": "text" } or { "detail": { "code", "message" } }.</summary>
    private static async Task<string?> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            var detail = body.GetProperty("detail");
            if (detail.ValueKind == JsonValueKind.String) return detail.GetString();
            return detail.ValueKind == JsonValueKind.Object ? detail.GetProperty("message").GetString() : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }
}
