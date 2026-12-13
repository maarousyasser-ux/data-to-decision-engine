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

    public async Task<Report> GenerateAsync(Dataset dataset, string format, string userId, CancellationToken ct = default)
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
                    await using (var input = _storage.OpenRead(dataset.CleanedFilePath))
                    {
                        await input.CopyToAsync(output, ct);
                    }
                    break;
                case "XLSX":
                    TabularData table;
                    await using (var input = _storage.OpenRead(dataset.CleanedFilePath))
                    {
                        table = TabularFile.Read(input, dataset.CleanedFilePath);
                    }
                    TabularFile.WriteXlsx(table, output, "Cleaned data");
                    break;
                default:
                    var document = await BuildPdfAsync(dataset, ct);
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
            GeneratedAt = DateTime.UtcNow,
        };
        _db.Reports.Add(report);
        await _db.SaveChangesAsync(ct);
        return report;
    }

    public (string ContentType, string FileName) DescribeDownload(Report report, Dataset dataset)
    {
        var baseName = Path.GetFileNameWithoutExtension(dataset.Name);
        var stamp = report.GeneratedAt.ToString("yyyyMMdd-HHmm", Inv);
        return report.Format switch
        {
            "CSV" => ("text/csv", $"{baseName}-cleaned-{stamp}.csv"),
            "XLSX" => ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{baseName}-cleaned-{stamp}.xlsx"),
            _ => ("application/pdf", $"{baseName}-report-{stamp}.pdf"),
        };
    }

    // ------------------------------------------------------------------ PDF

    private async Task<IDocument> BuildPdfAsync(Dataset dataset, CancellationToken ct)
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
                row.ConstantItem(150).AlignRight().Text($"Generated {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC").FontSize(8).FontColor("#6B7280");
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
                    Line("Uploaded", dataset.UploadedAt.ToString("yyyy-MM-dd HH:mm", Inv) + " UTC");
                    Line("Rows × columns (cleaned)", $"{dataset.RowCount:N0} × {dataset.ColumnCount}");
                });

                col.Item().Element(Section("2. Data quality")).Row(row =>
                {
                    ScoreBox(row.RelativeItem(), "Initial score", dataset.InitialQualityScore);
                    ScoreBox(row.RelativeItem(), "Final score", dataset.QualityScore);
                    if (summary is not null)
                    {
                        row.RelativeItem().PaddingLeft(10).Column(c =>
                        {
                            c.Item().Text($"Missing values: {summary.MissingCells:N0} ({summary.MissingPct:0.#} %)");
                            c.Item().Text($"Duplicate rows: {summary.DuplicateRows:N0}");
                            c.Item().Text($"Outliers: {summary.OutlierCount:N0}");
                            c.Item().Text($"Format issues: {summary.FormatIssues:N0}");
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
                        KpiBox(row.RelativeItem(), "Total revenue", snapshot.Revenue.ToString("N0", Inv), analysis?.Kpis.RevenueDeltaPct);
                        KpiBox(row.RelativeItem(), "Orders", snapshot.Orders.ToString("N0", Inv), analysis?.Kpis.OrdersDeltaPct);
                        KpiBox(row.RelativeItem(), "Average basket", snapshot.AvgBasket.ToString("N2", Inv), analysis?.Kpis.AvgBasketDeltaPct);
                        KpiBox(row.RelativeItem(), "Return rate", snapshot.ReturnRate is { } r ? r.ToString("0.#", Inv) + " %" : "N/A", analysis?.Kpis.ReturnRateDeltaPct);
                    });
                });

                if (analysis is not null && analysis.Monthly.Count > 0)
                {
                    col.Item().Element(Section("4. Charts")).Column(c =>
                    {
                        c.Spacing(8);
                        c.Item().Text("Monthly revenue").SemiBold();
                        c.Item().Height(170).Svg(LineChartSvg(analysis.Monthly, 520, 170));
                        if (analysis.ByCategory.Count > 0)
                        {
                            var bars = analysis.ByCategory.Take(8).ToList();
                            c.Item().Text("Revenue by category").SemiBold();
                            c.Item().Height(26 * bars.Count + 10).Svg(BarChartSvg(bars, 520, 26 * bars.Count + 10));
                        }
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
                        foreach (var i in insights)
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
                            t.Cell().PaddingVertical(2).AlignRight().Text(s.AffectedRows.ToString("N0", Inv)).FontColor(color);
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

    internal static string LineChartSvg(List<PeriodValueDto> points, int width, int height)
    {
        const int left = 50, right = 10, top = 10, bottom = 22;
        var max = Math.Max(1, points.Max(p => p.Value));
        double X(int i) => left + (points.Count == 1 ? 0 : (double)i / (points.Count - 1) * (width - left - right));
        double Y(decimal v) => top + (1 - (double)(v / max)) * (height - top - bottom);

        var sb = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\">");
        for (var g = 0; g <= 4; g++)
        {
            var v = max * g / 4;
            var y = Y(v).ToString("0.#", Inv);
            sb.Append($"<line x1=\"{left}\" x2=\"{width - right}\" y1=\"{y}\" y2=\"{y}\" stroke=\"#EEF0F3\"/>");
            sb.Append($"<text x=\"{left - 6}\" y=\"{y}\" font-size=\"8\" fill=\"#6B7280\" text-anchor=\"end\" dominant-baseline=\"middle\">{Compact(v)}</text>");
        }
        var path = string.Join(" ", points.Select((p, i) => $"{(i == 0 ? "M" : "L")}{X(i).ToString("0.#", Inv)},{Y(p.Value).ToString("0.#", Inv)}"));
        sb.Append($"<path d=\"{path}\" fill=\"none\" stroke=\"{Indigo}\" stroke-width=\"2\"/>");
        var step = (int)Math.Ceiling(points.Count / 8.0);
        for (var i = 0; i < points.Count; i += step)
        {
            var label = DateTime.TryParseExact(points[i].Period, "yyyy-MM", Inv, DateTimeStyles.None, out var month) ? month.ToString("MMM yy", Inv) : points[i].Period;
            sb.Append($"<text x=\"{X(i).ToString("0.#", Inv)}\" y=\"{height - 6}\" font-size=\"8\" fill=\"#6B7280\" text-anchor=\"middle\">{label}</text>");
        }
        return sb.Append("</svg>").ToString();
    }

    internal static string BarChartSvg(List<CategoryValueDto> bars, int width, int height)
    {
        const int labelWidth = 110, right = 60;
        var max = Math.Max(1, bars.Max(b => b.Value));
        var sb = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\">");
        for (var i = 0; i < bars.Count; i++)
        {
            var y = 4 + i * 26;
            var w = (double)(bars[i].Value / max) * (width - labelWidth - right);
            var label = System.Security.SecurityElement.Escape(bars[i].Category.Length > 18 ? bars[i].Category[..17] + "…" : bars[i].Category);
            sb.Append($"<text x=\"{labelWidth - 6}\" y=\"{y + 10}\" font-size=\"9\" fill=\"#374151\" text-anchor=\"end\" dominant-baseline=\"middle\">{label}</text>");
            sb.Append($"<rect x=\"{labelWidth}\" y=\"{y}\" width=\"{Math.Max(1, w).ToString("0.#", Inv)}\" height=\"18\" rx=\"3\" fill=\"{Indigo}\"/>");
            sb.Append($"<text x=\"{(labelWidth + w + 4).ToString("0.#", Inv)}\" y=\"{y + 10}\" font-size=\"8\" fill=\"#6B7280\" dominant-baseline=\"middle\">{Compact(bars[i].Value)}</text>");
        }
        return sb.Append("</svg>").ToString();
    }

    private static string Compact(decimal v) => v switch
    {
        >= 1_000_000 => (v / 1_000_000).ToString("0.#", Inv) + "M",
        >= 1_000 => (v / 1_000).ToString("0.#", Inv) + "k",
        _ => v.ToString("0", Inv),
    };
}
