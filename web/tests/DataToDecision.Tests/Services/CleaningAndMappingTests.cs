using System.Security.Cryptography;
using System.Text;
using DataToDecision.Web.BackgroundJobs;
using DataToDecision.Web.Controllers;
using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Services.Engine;

namespace DataToDecision.Tests.Services;

/// <summary>Replay and undo semantics (CDC module 4.G) checked against the development engine,
/// plus the mapping rules of the controller.</summary>
public class CleaningAndMappingTests : IDisposable
{
    private const string Csv =
        "Date,Category,Amount,Qty\n" +
        "2026-01-05,Books,10,1\n" +
        "05/01/2026,books,10,1\n" +
        "2026-01-05,Books,10,1\n" +
        "2026-02-01,Toys,,2\n" +
        "2026-02-03,Toys,12,\n" +
        "2026-03-01,Home,9000,1\n" +
        "2026-03-02,Home,11,3\n";

    private readonly TempStorage _storage = new();
    private readonly TestEngineClient _engine;
    private readonly string _raw;

    public CleaningAndMappingTests()
    {
        _engine = new TestEngineClient(_storage.Service);
        _raw = _storage.Service.SaveRawAsync(new MemoryStream(Encoding.UTF8.GetBytes(Csv)), ".csv").Result;
    }

    public void Dispose() => _storage.Dispose();

    private static List<CleaningStep> Steps() => new()
    {
        new() { Order = 1, Action = "dedupe_keep_first" },
        new() { Order = 2, ColumnName = "Amount", Action = "fill_median" },
        new() { Order = 3, ColumnName = "Date", Action = "standardize_dates" },
        new() { Order = 4, ColumnName = "Amount", Action = "cap_iqr", IsActive = false },
    };

    private async Task<(CleanApplyResponse Result, string Hash)> ApplyAsync(List<CleaningStep> steps)
    {
        var output = _storage.Service.NewCleanedRef();
        var result = await _engine.ApplyCleanAsync(new CleanApplyRequest { FileRef = _raw, OutputRef = output, Steps = CleaningJob.ToDto(steps) });
        var hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(_storage.Service.ResolvePath(output))));
        return (result, hash);
    }

    [Fact]
    public async Task Replaying_the_same_active_steps_gives_the_same_file_and_never_touches_the_raw_file()
    {
        var rawBefore = await File.ReadAllBytesAsync(_storage.Service.ResolvePath(_raw));

        var first = await ApplyAsync(Steps());
        var second = await ApplyAsync(Steps());

        Assert.Equal(first.Hash, second.Hash);
        Assert.Equal(rawBefore, await File.ReadAllBytesAsync(_storage.Service.ResolvePath(_raw)));
        Assert.Equal(6, first.Result.RowCount);
        Assert.Equal(new[] { 1, 2, 3 }, first.Result.StepResults.Select(s => s.Order));
        Assert.Equal(1, first.Result.StepResults[0].AffectedRows);
    }

    [Fact]
    public void Undone_steps_are_not_sent_to_the_engine_and_order_is_kept()
    {
        var steps = Steps();
        steps.Reverse();

        var dto = CleaningJob.ToDto(steps);

        Assert.Equal(new[] { 1, 2, 3 }, dto.Select(s => s.Order));
        Assert.DoesNotContain(dto, s => s.Action == "cap_iqr");
    }

    [Fact]
    public async Task Preview_shows_the_effect_of_the_new_step_only()
    {
        var preview = await _engine.PreviewCleanAsync(new CleanPreviewRequest
        {
            FileRef = _raw,
            Steps = CleaningJob.ToDto(Steps().Take(1)),
            Step = new CleanStepDto { Order = 2, ColumnName = "Amount", Action = "fill_median" },
        });

        Assert.Equal(1, preview.AffectedRows);
        Assert.Equal("Amount", preview.HighlightColumn);
        var changed = preview.Before.Select((row, i) => (row, after: preview.After[i])).Single(p => p.row[2] is null);
        Assert.NotNull(changed.after![2]);
    }

    [Fact]
    public void Mapping_requires_a_date_and_a_revenue_each_role_once()
    {
        MappingColumnSaveModel Col(string name, string role) => new() { ColumnName = name, Role = role };

        Assert.Null(MappingController.Validate(new[] { Col("d", "Date"), Col("q", "Quantity"), Col("p", "UnitPrice") }));
        Assert.Contains("Date", MappingController.Validate(new[] { Col("a", "Amount"), Col("b", "Ignore") }));
        Assert.Contains("several columns", MappingController.Validate(new[] { Col("d", "Date"), Col("a", "Amount"), Col("p", "Amount") }));
        Assert.Equal("Unknown role.", MappingController.Validate(new[] { Col("d", "Weather") }));
        Assert.Null(MappingController.Validate(new[] { Col("d", "Date"), Col("a", "Amount"), Col("x", "Ignore"), Col("y", "Ignore") }));
    }

    [Fact]
    public void Roles_are_suggested_from_names_and_types()
    {
        var columns = new[]
        {
            new ColumnProfile { ColumnName = "Order_Date", DetectedType = "Date" },
            new ColumnProfile { ColumnName = "Unit_Price", DetectedType = "Number" },
            new ColumnProfile { ColumnName = "Quantity", DetectedType = "Number" },
            new ColumnProfile { ColumnName = "Product_Category", DetectedType = "Category" },
            new ColumnProfile { ColumnName = "Region", DetectedType = "Category" },
        };

        var roles = MappingController.SuggestRoles(columns);

        Assert.Equal("Date", roles["Order_Date"]);
        Assert.Equal("UnitPrice", roles["Unit_Price"]);
        Assert.Equal("Quantity", roles["Quantity"]);
        Assert.Equal("Category", roles["Product_Category"]);
        Assert.Equal("Region", roles["Region"]);
    }
}
