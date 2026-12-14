using System.Net;
using System.Text;
using System.Text.Json;
using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Services.Engine;
using DataToDecision.Web.Services.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace DataToDecision.Tests.Services;

public class PythonEngineClientTests
{
    private static readonly FileStorageService Storage = new(Path.Combine(Path.GetTempPath(), "d2d-client-tests"));

    private static string RawFile()
    {
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("Price\n10\n\n20\n"));
        return Storage.SaveRawAsync(content, ".csv").GetAwaiter().GetResult();
    }

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastRequest = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return await respond(request);
        }
    }

    private static (PythonEngineClient Client, StubHandler Handler) Create(HttpStatusCode status, string json) =>
        Create(_ => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") }));

    private static (PythonEngineClient Client, StubHandler Handler) Create(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond)
    {
        var handler = new StubHandler(respond);
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://engine:8000/") };
        return (new PythonEngineClient(http, Storage, NullLogger<PythonEngineClient>.Instance), handler);
    }

    [Fact]
    public async Task Profile_sends_the_file_path_and_maps_the_engine_answer()
    {
        var (client, handler) = Create(HttpStatusCode.OK, """
            { "row_count": 100, "column_count": 1, "duplicate_count": 3, "quality_score": 61.6,
              "column_profiles_list": [ { "column": "Price", "type": "Number", "missing": 5, "missing_pct": 5.0,
                                          "issues": ["Missing values", "IQR outliers"], "outliers": 2 } ] }
            """);
        var fileRef = RawFile();

        var result = await client.ProfileAsync(new ProfileRequest(fileRef));

        Assert.Equal("http://engine:8000/profile", handler.LastRequest!.RequestUri!.ToString());
        using var body = JsonDocument.Parse(handler.LastBody!);
        Assert.Equal(Storage.ResolvePath(fileRef), body.RootElement.GetProperty("file_path").GetString());
        Assert.Equal(62, result.QualityScore);
        Assert.Equal(5, result.MissingCells);
        Assert.Equal(2, result.OutlierCount);
        var column = Assert.Single(result.Columns);
        Assert.Equal("cap_iqr", column.SuggestedStrategy);
        Assert.Equal(new[] { "10", "20" }, column.SampleValues);
    }

    [Fact]
    public async Task Screen_actions_are_translated_to_engine_strategies()
    {
        var (client, handler) = Create(HttpStatusCode.BadRequest, """{ "detail": "stop here" }""");
        var request = new CleanApplyRequest { FileRef = RawFile(), Steps = { new CleanStepDto { Order = 1, Action = "dedupe_keep_last" } } };

        await Assert.ThrowsAsync<EngineException>(() => client.ApplyCleanAsync(request));

        using var body = JsonDocument.Parse(handler.LastBody!);
        var step = body.RootElement.GetProperty("steps")[0];
        Assert.Equal("remove_duplicates", step.GetProperty("strategy").GetString());
        Assert.Equal("last", step.GetProperty("params").GetProperty("keep").GetString());
    }

    [Theory]
    [InlineData("""{ "detail": { "code": "EMPTY_FILE", "message": "No header row found." } }""")]
    [InlineData("""{ "detail": "No header row found." }""")]
    public async Task Input_errors_carry_the_engine_message(string body)
    {
        var (client, _) = Create(HttpStatusCode.BadRequest, body);

        var ex = await Assert.ThrowsAsync<EngineException>(() => client.ProfileAsync(new ProfileRequest(RawFile())));

        Assert.True(ex.IsInputError);
        Assert.Equal("No header row found.", ex.Message);
    }

    [Fact]
    public async Task Server_errors_do_not_leak_details()
    {
        var (client, _) = Create(HttpStatusCode.InternalServerError, """{ "error": "Traceback (most recent call last): ..." }""");

        var ex = await Assert.ThrowsAsync<EngineException>(() => client.ProfileAsync(new ProfileRequest(RawFile())));

        Assert.False(ex.IsInputError);
        Assert.DoesNotContain("Traceback", ex.Message);
    }

    [Fact]
    public async Task Unreachable_engine_gives_a_readable_error()
    {
        var (client, _) = Create(_ => throw new HttpRequestException("Connection refused"));

        var ex = await Assert.ThrowsAsync<EngineException>(() => client.ProfileAsync(new ProfileRequest(RawFile())));

        Assert.Contains("not available", ex.Message);
    }

    [Fact]
    public async Task Timeout_gives_a_readable_error()
    {
        var (client, _) = Create(_ => throw new TaskCanceledException("timeout"));

        var ex = await Assert.ThrowsAsync<EngineException>(() => client.ProfileAsync(new ProfileRequest(RawFile())));

        Assert.Contains("too long", ex.Message);
    }

    [Fact]
    public async Task Invalid_json_is_reported_as_an_unexpected_answer()
    {
        var (client, _) = Create(HttpStatusCode.OK, "<html>proxy error</html>");

        var ex = await Assert.ThrowsAsync<EngineException>(() => client.ProfileAsync(new ProfileRequest(RawFile())));

        Assert.Contains("unexpected", ex.Message);
    }

    [Fact]
    public async Task Health_returns_false_when_the_engine_is_down()
    {
        var (client, _) = Create(_ => throw new HttpRequestException("down"));

        Assert.False(await client.HealthAsync());
    }

    [Fact]
    public async Task Analyze_posts_snake_case_request_and_deserializes_engine_response()
    {
        var (client, handler) = Create(HttpStatusCode.OK, """
            {
              "current_period": "2025-01",
              "previous_period": null,
              "kpis": { "revenue": 12.5, "orders": 1, "avg_basket": 12.5 },
              "monthly": [{ "period": "2025-01", "value": 12.5 }],
              "by_category": [],
              "categories": ["Books"],
              "regions": []
            }
            """);
        var fileRef = RawFile();

        var result = await client.AnalyzeAsync(new AnalyzeRequest
        {
            FileRef = fileRef,
            Mapping = new() { ["Date"] = "Date", ["Amount"] = "Amount" },
            Filters = new AnalyzeFilters
            {
                From = "2025-01-01",
                To = "2025-01-31",
                Category = "Books",
                Region = "Rabat",
            },
            OneRowPerOrder = true,
            Comparison = "previousYear",
        });

        Assert.EndsWith("/analyze", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.Equal("2025-01", result.CurrentPeriod);
        Assert.Equal(12.5m, result.Kpis.Revenue);
        Assert.Equal(1, result.Kpis.Orders);
        using var body = JsonDocument.Parse(handler.LastBody!);
        var root = body.RootElement;
        Assert.Equal(Storage.ResolvePath(fileRef), root.GetProperty("file_path").GetString());
        Assert.Equal("2025-01-01", root.GetProperty("filters").GetProperty("from").GetString());
        Assert.True(root.GetProperty("one_row_per_order").GetBoolean());
        Assert.Equal("previousYear", root.GetProperty("comparison").GetString());
    }

    [Fact]
    public async Task Insights_posts_rule_configuration_and_maps_not_evaluated_status()
    {
        var (client, handler) = Create(HttpStatusCode.OK, """
            {
              "insights": [{
                "rule_key": "returns_rising",
                "title": "Return rate rising",
                "severity": "Info",
                "evidence": "",
                "recommendation": "",
                "evaluation_status": "NotEvaluated",
                "not_evaluated_reason": "No ReturnStatus column is mapped."
              }]
            }
            """);
        var fileRef = RawFile();

        var result = await client.InsightsAsync(new InsightsRequest
        {
            FileRef = fileRef,
            Mapping = new() { ["Date"] = "Date", ["Amount"] = "Amount" },
            Rules = new()
            {
                new RuleConfigDto
                {
                    RuleKey = "returns_rising",
                    Threshold = 3,
                    Enabled = true,
                },
            },
        });

        Assert.EndsWith("/insights", handler.LastRequest!.RequestUri!.AbsolutePath);
        var insight = Assert.Single(result.Insights);
        Assert.Equal("NotEvaluated", insight.EvaluationStatus);
        Assert.Equal("No ReturnStatus column is mapped.", insight.NotEvaluatedReason);
        using var body = JsonDocument.Parse(handler.LastBody!);
        var rule = body.RootElement.GetProperty("rules")[0];
        Assert.Equal("returns_rising", rule.GetProperty("rule_key").GetString());
        Assert.Equal(3, rule.GetProperty("threshold").GetDecimal());
    }
}
