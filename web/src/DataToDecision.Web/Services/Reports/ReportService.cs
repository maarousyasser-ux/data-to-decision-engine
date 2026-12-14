using DataToDecision.Web.Infrastructure;
using System.Globalization;
using System.Text;
using System.Text.Json;
using DataToDecision.Web.Data;
using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Services.Engine;
using DataToDecision.Web.Services.Storage;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DataToDecision.Web.Services.Reports;

public class ReportService : IReportService
{
    private const string Indigo = "#4F46E5";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly AppDbContext _db;
    private readonly IFileStorageService _storage;

    public ReportService(AppDbContext db, IFileStorageService storage)
    {
        _db = db;
        _storage = storage;
    }

    public async Task<Report> GenerateAsync(Dataset dataset, string format, string userId, IReadOnlyList<ChartImage>? charts = null, CancellationToken ct = default)
    {
        format = format.ToUpperInvariant();
        if (!IReportService.Formats.Contains(format))
        {
            throw new ArgumentException("Unknown format.", nameof(format));
        }
        if (dataset.CleanedFilePath is null)
        {
            throw new InvalidOperationException("The dataset must be cleaned before it can be exported.");
        }

        var fileRef = _storage.NewReportRef(format.ToLowerInvariant());
        await using (var output = _storage.OpenWrite(fileRef))
        {
            switch (format)
            {
                case "CSV":
                case "XLSX":
                    TabularData table;
                    await using (var input = _storage.OpenRead(dataset.CleanedFilePath))
                    {
                        table = CsvSafety.Neutralize(TabularFile.Read(input, dataset.CleanedFilePath));
                    }

                    if (format == "CSV") TabularFile.WriteCsv(table, output);
                    else TabularFile.WriteXlsx(table, output, "Cleaned data");
                    break;
                default:
                    var document = await BuildPdfAsync(dataset, charts ?? Array.Empty<ChartImage>(), ct);
                    document.GeneratePdf(output);
                    break;
            }
        }

        var report = new Report
        {
            DatasetId = dataset.Id,
            Format = format,
            FilePath = fileRef,
            FileSizeBytes = _storage.GetSize(fileRef),
            GeneratedByUserId = userId,
            CleaningVersion = dataset.CleaningVersion,
            MappingVersion = dataset.MappingVersion,
            GeneratedAt = DateTime.UtcNow,
        };
        _db.Reports.Add(report);
        await _db.SaveChangesAsync(ct);
        return report;
    }

    public (string ContentType, string FileName) DescribeDownload(Report report, Dataset dataset)
    {
        var baseName = Path.GetFileNameWithoutExtension(dataset.Name);
        var author = report.GeneratedBy?.Email?.Split('@')[0];
        var stamp = report.GeneratedAt.ToString("yyyyMMdd-HHmm", Inv)
                    + (string.IsNullOrEmpty(author) ? "" : "-" + author)
                    + $"-c{report.CleaningVersion}-m{report.MappingVersion}";
        return report.Format switch
        {
            "CSV" => ("text/csv", $"{baseName}-cleaned-{stamp}.csv"),
            "XLSX" => ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{baseName}-cleaned-{stamp}.xlsx"),
            _ => ("application/pdf", $"{baseName}-report-{stamp}.pdf"),
        };
    }

    // ------------------------------------------------------------------ PDF

    private async Task<IDocument> BuildPdfAsync(Dataset dataset, IReadOnlyList<ChartImage> charts, CancellationToken ct)
    {
        var owner = await _db.Users.Where(u => u.Id == dataset.UserId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        var summary = await _db.ProfileSummaries.FirstOrDefaultAsync(p => p.DatasetId == dataset.Id, ct);
        var snapshot = await _db.KpiSnapshots.Where(k => k.DatasetId == dataset.Id).OrderByDescending(k => k.CreatedAt).FirstOrDefaultAsync(ct);
        var analysis = snapshot is null ? null : JsonSerializer.Deserialize<AnalyzeResponse>(snapshot.PayloadJson, PythonEngineClient.Json);
        var insights = await _db.Insights.Where(i => i.DatasetId == dataset.Id).ToListAsync(ct);
        var steps = await _db.CleaningSteps.Where(s => s.DatasetId == dataset.Id).OrderBy(s => s.Order).ToListAsync(ct);
        var severityOrder = new[] { "High", "Medium", "Info" };
        insights = insights.OrderBy(i => Array.IndexOf(severityOrder, i.Severity)).ToList();

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.DefaultTextStyle(t => t.FontSize(10).FontColor("#111827"));

            page.Header().Row(row =>
            {
                row.RelativeItem().Column(col =>
                {
                    col.Item().Text("DataToDecision — Decision report").FontSize(18).Bold().FontColor(Indigo);
                    col.Item().Text(dataset.Name).FontSize(12).SemiBold();
                });
                row.ConstantItem(150).AlignRight().Text($"Generated {Fmt.DateTime(DateTime.UtcNow)}").FontSize(8).FontColor("#6B7280");
            });

            page.Content().PaddingVertical(12).Column(col =>
            {
                col.Spacing(14);

                col.Item().Element(Section("1. Dataset")).Table(t =>
                {
                    t.ColumnsDefinition(c => { c.ConstantColumn(140); c.RelativeColumn(); });
                    void Line(string k, string v) { t.Cell().Text(k).FontColor("#6B7280"); t.Cell().Text(v); }
                    Line("File", dataset.Name);
                    Line("Owner", owner ?? "—");
                    Line("Data version", $"cleaning v{dataset.CleaningVersion}, mapping v{dataset.MappingVersion}");
                    if (snapshot?.IsStale == true)
                        Line("Warning", $"KPI and insights are outdated: they were computed with cleaning v{snapshot.CleaningVersion}, mapping v{snapshot.MappingVersion}.");
                    Line("Uploaded", Fmt.DateTime(dataset.UploadedAt));
                    Line("Rows × columns (cleaned)", $"{Fmt.Int(dataset.RowCount)} × {dataset.ColumnCount}");
                });

                col.Item().Element(Section("2. Data quality")).Row(row =>
                {
                    ScoreBox(row.RelativeItem(), "Initial score", dataset.InitialQualityScore);
                    ScoreBox(row.RelativeItem(), "Final score", dataset.QualityScore);
                    if (summary is not null)
                    {
                        row.RelativeItem().PaddingLeft(10).Column(c =>
                        {
                            c.Item().Text($"Missing values: {Fmt.Int(summary.MissingCells)} ({Fmt.Number(summary.MissingPct, 1)} %)");
                            c.Item().Text($"Duplicate rows: {Fmt.Int(summary.DuplicateRows)}");
                            c.Item().Text($"Outliers: {Fmt.Int(summary.OutlierCount)}");
                            c.Item().Text($"Format issues: {Fmt.Int(summary.FormatIssues)}");
                        });
                    }
                });

                col.Item().Element(Section("3. Key indicators")).Element(e =>
                {
                    if (snapshot is null)
                    {
                        e.Text("No dashboard built yet (column mapping missing).").Italic().FontColor("#6B7280");
                        return;
                    }
                    e.Row(row =>
                    {
                        KpiBox(row.RelativeItem(), "Total revenue", Fmt.Number(snapshot.Revenue, 0) + " MAD", analysis?.Kpis.RevenueDeltaPct);
                        KpiBox(row.RelativeItem(), "Orders", snapshot.Orders is { } o ? Fmt.Int(o) : "N/A", analysis?.Kpis.OrdersDeltaPct);
                        KpiBox(row.RelativeItem(), "Average basket", snapshot.AvgBasket is { } ab ? Fmt.Number(ab) + " MAD" : "N/A", analysis?.Kpis.AvgBasketDeltaPct);
                        KpiBox(row.RelativeItem(), "Return rate", snapshot.ReturnRate is { } r ? Fmt.Number(r, 1) + " %" : "N/A", analysis?.Kpis.ReturnRateDeltaPct);
                    });
                });

                if (charts.Count > 0)
                {
                    col.Item().Element(Section("4. Charts")).Column(c =>
                    {
                        c.Spacing(8);
                        foreach (var chart in charts)
                        {
                            c.Item().ShowEntire().Column(x =>
                            {
                                x.Item().Text(chart.Title).SemiBold();
                                x.Item().MaxHeight(230).Image(chart.Png).FitArea();
                            });
                        }
                    });
                }
                else if (analysis is not null && analysis.Monthly.Count > 0)
                {
                    // Export started without the dashboard: values as tables, and say so (RF-47).
                    col.Item().Element(Section("4. Charts")).Column(c =>
                    {
                        c.Spacing(8);
                        c.Item().Text("No chart image was provided by the browser: the values are shown as tables. "
                                      + "Export from the dashboard to include the charts.").Italic().FontColor("#6B7280");
                        ValueTable(c.Item(), "Month", analysis.Monthly.Select(m => (m.Period, m.Value)));
                        if (analysis.ByCategory.Count > 0)
                            ValueTable(c.Item(), "Category", analysis.ByCategory.Take(10).Select(x => (x.Category, x.Value)));
                    });
                }

                col.Item().Element(Section("5. Insights")).Element(e =>
                {
                    if (insights.Count == 0)
                    {
                        e.Text("No insight generated.").Italic().FontColor("#6B7280");
                        return;
                    }
                    e.Column(c =>
                    {
                        c.Spacing(6);
                        foreach (var i in insights.Where(i => i.EvaluationStatus == "Evaluated"))
                        {
                            c.Item().ShowEntire().BorderLeft(3).BorderColor(SeverityColor(i.Severity)).PaddingLeft(8).Column(x =>
                            {
                                x.Item().Text(t =>
                                {
                                    t.Span($"[{i.Severity}] ").Bold().FontColor(SeverityColor(i.Severity));
                                    t.Span(i.Title).SemiBold();
                                    if (i.Status == "Done") t.Span("  (done)").FontColor("#047857");
                                });
                                x.Item().Text("Evidence: " + i.Evidence).FontSize(9);
                                x.Item().Text("Action: " + i.Recommendation).FontSize(9);
                            });
                        }

                        foreach (var i in insights.Where(i => i.EvaluationStatus == "NotEvaluated"))
                        {
                            c.Item().Text($"Not evaluated — {i.Title}: {i.NotEvaluatedReason}").FontSize(9).FontColor("#6B7280");
                        }
                    });
                });

                col.Item().Element(Section("6. Cleaning log")).Element(e =>
                {
                    if (steps.Count == 0)
                    {
                        e.Text("No cleaning step.").Italic().FontColor("#6B7280");
                        return;
                    }
                    e.Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.ConstantColumn(24); c.RelativeColumn(2); c.RelativeColumn(2); c.RelativeColumn(2); c.ConstantColumn(60); c.ConstantColumn(50); });
                        foreach (var h in new[] { "#", "Action", "Column", "Parameters", "Rows", "Status" })
                        {
                            t.Cell().BorderBottom(1).BorderColor("#E5E7EB").PaddingBottom(3).PaddingLeft(h == "Status" ? 8 : 0).Text(h).SemiBold().FontSize(9);
                        }
                        foreach (var s in steps)
                        {
                            var color = s.IsActive ? "#111827" : "#9CA3AF";
                            t.Cell().PaddingVertical(2).Text(s.Order.ToString(Inv)).FontColor(color);
                            t.Cell().PaddingVertical(2).Text(s.Action).FontColor(color);
                            t.Cell().PaddingVertical(2).Text(s.ColumnName ?? "(all rows)").FontColor(color);
                            t.Cell().PaddingVertical(2).Text(StepParameters.Describe(s.Parameters) ?? "—").FontColor(color);
                            t.Cell().PaddingVertical(2).AlignRight().Text(Fmt.Int(s.AffectedRows)).FontColor(color);
                            t.Cell().PaddingVertical(2).PaddingLeft(8).Text(s.IsActive ? "active" : "undone").FontColor(color);
                        }
                    });
                });
            });

            page.Footer().AlignCenter().Text(t =>
            {
                t.Span("Page ").FontSize(8);
                t.CurrentPageNumber().FontSize(8);
                t.Span(" / ").FontSize(8);
                t.TotalPages().FontSize(8);
            });
        }));
    }

    private static Func<IContainer, IContainer> Section(string title) => container =>
    {
        IContainer body = null!;
        container.Column(c =>
        {
            c.Item().PaddingBottom(4).BorderBottom(1).BorderColor("#E5E7EB").Text(title).FontSize(12).Bold();
            body = c.Item().PaddingTop(6);
        });
        return body;
    };

    private static void ScoreBox(IContainer container, string label, int? score)
    {
        var color = score >= 80 ? "#047857" : score >= 60 ? "#B45309" : "#B91C1C";
        container.Border(1).BorderColor("#E5E7EB").Padding(8).Column(c =>
        {
            c.Item().Text(label).FontSize(9).FontColor("#6B7280");
            c.Item().Text(score is null ? "—" : $"{score} / 100").FontSize(16).Bold().FontColor(color);
        });
    }

    private static void KpiBox(IContainer container, string label, string value, decimal? delta)
    {
        container.Padding(2).Border(1).BorderColor("#E5E7EB").Padding(8).Column(c =>
        {
            c.Item().Text(label).FontSize(9).FontColor("#6B7280");
            c.Item().Text(value).FontSize(13).Bold();
            if (delta is { } d)
            {
                c.Item().Text($"{(d > 0 ? "+" : "")}{d:0.#} % vs previous month").FontSize(8).FontColor("#6B7280");
            }
        });
    }

    private static string SeverityColor(string severity) => severity switch
    {
        "High" => "#B91C1C",
        "Medium" => "#B45309",
        _ => "#1D4ED8",
    };

    private static void ValueTable(IContainer container, string label, IEnumerable<(string Name, decimal Value)> rows) =>
        container.Table(t =>
        {
            t.ColumnsDefinition(c => { c.RelativeColumn(); c.ConstantColumn(120); });
            t.Cell().BorderBottom(1).BorderColor("#E5E7EB").Text(label).SemiBold().FontSize(9);
            t.Cell().BorderBottom(1).BorderColor("#E5E7EB").AlignRight().Text("Revenue (MAD)").SemiBold().FontSize(9);
            foreach (var row in rows)
            {
                t.Cell().Text(row.Name).FontSize(9);
                t.Cell().AlignRight().Text(Fmt.Number(row.Value, 0)).FontSize(9);
            }
        });
}
