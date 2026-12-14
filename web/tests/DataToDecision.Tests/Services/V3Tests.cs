using System.Text;
using ClosedXML.Excel;
using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Services.Engine;
using DataToDecision.Web.Services.Import;
using DataToDecision.Web.Services.Reports;

namespace DataToDecision.Tests.Services;

public class V3Tests : IDisposable
{
    private readonly TempStorage _storage = new();

    public void Dispose() => _storage.Dispose();

    private Task<string> SaveAsync(byte[] bytes, string extension = ".csv") =>
        _storage.Service.SaveRawAsync(new MemoryStream(bytes), extension);

    [Fact]
    public async Task A_windows_1252_semicolon_file_is_detected_and_normalized_without_touching_the_raw_file()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = Encoding.GetEncoding("windows-1252").GetBytes("Date;Catégorie;Montant\r\n2026-01-01;Électro;12,50\r\nTotal;;12,50\r\n");
        var dataset = new Dataset { RawFilePath = await SaveAsync(bytes), FileType = "CSV" };
        var service = new ImportService(_storage.Service);

        await service.PrepareAsync(dataset, new ReadSettings(null, null, null, 1));

        Assert.Equal("windows-1252", dataset.Encoding);
        Assert.Equal(";", dataset.Delimiter);
        var text = await File.ReadAllTextAsync(_storage.Service.ResolvePath(dataset.PreparedFilePath!));
        Assert.Contains("2026-01-01,Électro,\"12,50\"", text);
        Assert.DoesNotContain("Total", text);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_storage.Service.ResolvePath(dataset.RawFilePath)));
    }

    [Fact]
    public async Task An_excel_sheet_and_its_header_row_can_be_chosen()
    {
        using var buffer = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            workbook.Worksheets.Add("Notes").Cell(1, 1).Value = "nothing";
            var sheet = workbook.Worksheets.Add("Ventes");
            sheet.Cell(1, 1).Value = "Sales report 2026";
            sheet.Cell(3, 1).Value = "Date";
            sheet.Cell(3, 2).Value = "Amount";
            sheet.Cell(4, 1).Value = new DateTime(2026, 1, 5);
            sheet.Cell(4, 2).Value = 10.5;
            workbook.SaveAs(buffer);
        }

        var service = new ImportService(_storage.Service);
        var raw = await SaveAsync(buffer.ToArray(), ".xlsx");
        var preview = service.Read(raw, new ReadSettings(null, null, "Ventes", 3));

        Assert.Equal(new[] { "Notes", "Ventes" }, preview.Sheets);
        Assert.Equal(new[] { "Date", "Amount" }, preview.Table.Headers);
        Assert.Equal(new[] { "2026-01-05", "10.5" }, Assert.Single(preview.Table.Rows).Values);
    }

    [Theory]
    [InlineData("=HYPERLINK(\"x\")", "'=HYPERLINK(\"x\")")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("-12,5", "-12,5")]
    [InlineData("Books", "Books")]
    public void Exports_neutralize_formulas_but_keep_numbers(string value, string expected) =>
        Assert.Equal(expected, CsvSafety.Neutralize(value));

    [Fact]
    public void Only_small_real_png_images_are_accepted_in_the_pdf()
    {
        const string onePixel = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

        Assert.Single(ChartImages.Parse(new[] { onePixel, "" })!);
        Assert.Empty(ChartImages.Parse(null)!);
        Assert.Null(ChartImages.Parse(new[] { "data:image/png;base64," + Convert.ToBase64String(new byte[100]) }));
        Assert.Null(ChartImages.Parse(new[] { "data:text/html;base64,AAAA" }));
        Assert.Null(ChartImages.Parse(Enumerable.Repeat(onePixel, 5).ToList()));
    }

    [Fact]
    public async Task Rules_without_enough_data_are_reported_as_not_evaluated_and_kpi_need_their_columns()
    {
        var raw = await SaveAsync(Encoding.UTF8.GetBytes("Date,Amount\n2026-01-01,10\n2026-02-01,20\n"));
        var engine = new FakeEngineClient(_storage.Service);
        var mapping = new Dictionary<string, string> { ["Date"] = "Date", ["Amount"] = "Amount" };

        var insights = await engine.InsightsAsync(new InsightsRequest { FileRef = raw, Mapping = mapping });
        var analysis = await engine.AnalyzeAsync(new AnalyzeRequest { FileRef = raw, Mapping = mapping });

        Assert.Equal(5, insights.Insights.Count(i => i.EvaluationStatus == "NotEvaluated" && i.NotEvaluatedReason != null));
        Assert.Null(analysis.Kpis.Orders);
        Assert.Null(analysis.Kpis.AvgBasket);
        Assert.Equal(30, analysis.Kpis.Revenue);
    }
}
