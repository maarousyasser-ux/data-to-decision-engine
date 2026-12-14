using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Services.Storage;

namespace DataToDecision.Web.Services.Import;

public record ReadSettings(string? Encoding, string? Delimiter, string? SheetName, int HeaderRow);

public class ImportPreview
{
    public ReadSettings Settings { get; set; } = new(null, null, null, 1);
    public List<string> Sheets { get; set; } = new();
    public TabularData Table { get; set; } = new();
}

public interface IImportService
{
    /// <summary>Reads the raw file with the given settings; missing settings are detected (RF-48, RF-49, RF-51).</summary>
    ImportPreview Read(string rawRef, ReadSettings? settings = null);

    /// <summary>
    /// Stores the settings on the dataset and, when the raw file is not already a plain UTF-8 comma CSV,
    /// writes a normalized copy that profiling and every replay read (RF-53). The raw file is untouched.
    /// </summary>
    Task PrepareAsync(Dataset dataset, ReadSettings settings, CancellationToken ct = default);
}

public class ImportService : IImportService
{
    public static readonly string[] Encodings = { "utf-8", "windows-1252", "iso-8859-1" };
    public static readonly (string Value, string Label)[] Delimiters = { (",", "Comma ,"), (";", "Semicolon ;"), ("\t", "Tab"), ("|", "Pipe |") };
    private static readonly string[] TotalLabels = { "total", "totaux", "grand total", "sous-total", "subtotal", "total général" };

    private readonly IFileStorageService _storage;

    static ImportService() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public ImportService(IFileStorageService storage) => _storage = storage;

    public ImportPreview Read(string rawRef, ReadSettings? settings = null)
    {
        using var stream = _storage.OpenRead(rawRef);
        return rawRef.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) ? ReadXlsx(stream, settings) : ReadCsv(stream, settings);
    }

    public async Task PrepareAsync(Dataset dataset, ReadSettings settings, CancellationToken ct = default)
    {
        var preview = Read(dataset.RawFilePath, settings);
        var used = preview.Settings;
        dataset.Encoding = used.Encoding;
        dataset.Delimiter = used.Delimiter;
        dataset.SheetName = used.SheetName;
        dataset.HeaderRow = used.HeaderRow;

        if (preview.Table.Headers.Count == 0 || preview.Table.Rows.Count == 0)
            throw new InvalidDataException("No data found with these settings. Check the sheet and the header row.");

        var plain = dataset.FileType == "CSV" && used.Encoding == "utf-8" && used.Delimiter == "," && used.HeaderRow == 1
                    && !HasSkippedRows(dataset.RawFilePath);
        if (plain)
        {
            dataset.PreparedFilePath = null;
            return;
        }

        var target = _storage.NewCleanedRef();
        await using (var output = _storage.OpenWrite(target))
        {
            TabularFile.WriteCsv(preview.Table, output);
        }

        dataset.PreparedFilePath = target;
    }

    private bool HasSkippedRows(string rawRef)
    {
        using var stream = _storage.OpenRead(rawRef);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            var first = line.Split(',').FirstOrDefault(c => c.Trim().Length > 0)?.Trim().Trim('"');
            if (first is not null && TotalLabels.Contains(first.ToLowerInvariant())) return true;
        }

        return false;
    }

    private static ImportPreview ReadCsv(Stream stream, ReadSettings? settings)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var bytes = buffer.ToArray();

        var encoding = Encodings.Contains(settings?.Encoding) ? settings!.Encoding! : DetectEncoding(bytes);
        var text = Encoding.GetEncoding(encoding).GetString(bytes).TrimStart('﻿');
        var delimiter = Delimiters.Any(d => d.Value == settings?.Delimiter) ? settings!.Delimiter! : DetectDelimiter(text);

        var records = TabularFile.ParseCsv(text, delimiter[0]);
        var headerRow = Math.Clamp(settings?.HeaderRow ?? DetectHeaderRow(records), 1, Math.Max(1, records.Count));

        return new ImportPreview
        {
            Settings = new ReadSettings(encoding, delimiter, null, headerRow),
            Table = BuildTable(records, headerRow),
        };
    }

    private static ImportPreview ReadXlsx(Stream stream, ReadSettings? settings)
    {
        using var workbook = new XLWorkbook(stream);
        var names = workbook.Worksheets.Select(w => w.Name).ToList();
        var name = settings?.SheetName is { } wanted && names.Contains(wanted) ? wanted : names[0];
        var sheet = workbook.Worksheet(name);

        var records = new List<List<string?>>();
        var last = sheet.LastRowUsed()?.RowNumber() ?? 0;
        var width = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        for (var r = 1; r <= last; r++)
        {
            var record = new List<string?>(width);
            for (var c = 1; c <= width; c++)
            {
                var cell = sheet.Cell(r, c);
                record.Add(cell.IsEmpty() ? null : cell.Value.Type switch
                {
                    XLDataType.DateTime => cell.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    XLDataType.Number => cell.GetDouble().ToString(CultureInfo.InvariantCulture),
                    XLDataType.Boolean => cell.GetBoolean() ? "true" : "false",
                    _ => cell.GetString(),
                });
            }

            records.Add(record);
        }

        var headerRow = Math.Clamp(settings?.HeaderRow ?? DetectHeaderRow(records), 1, Math.Max(1, records.Count));
        var table = BuildTable(records, headerRow);
        return new ImportPreview { Settings = new ReadSettings(null, null, name, headerRow), Sheets = names, Table = table };
    }

    /// <summary>First row that fills most of the columns: title lines above the header are skipped.</summary>
    private static int DetectHeaderRow(List<List<string?>> records)
    {
        var head = records.Take(15).Select(r => r.Count(v => !string.IsNullOrWhiteSpace(v))).ToList();
        if (head.Count == 0) return 1;
        var needed = Math.Max(1, (int)Math.Ceiling(head.Max() * 0.7));
        return head.FindIndex(n => n >= needed) + 1;
    }

    private static TabularData BuildTable(List<List<string?>> records, int headerRow)
    {
        var table = new TabularData();
        if (records.Count < headerRow) return table;
        var header = records[headerRow - 1];
        var width = header.Count;
        while (width > 0 && string.IsNullOrWhiteSpace(header[width - 1]) && records.Skip(headerRow).All(r => r.Count < width || string.IsNullOrWhiteSpace(r[width - 1]))) width--;
        table.Headers.AddRange(Enumerable.Range(0, width).Select(i => string.IsNullOrWhiteSpace(header[i]) ? $"Column{i + 1}" : header[i]!.Trim()));

        var id = 0;
        foreach (var record in records.Skip(headerRow))
        {
            var first = record.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
            if (first is null || TotalLabels.Contains(first.Trim().ToLowerInvariant())) continue; // empty or total line
            table.Rows.Add(new TabularRow(id++, Enumerable.Range(0, width).Select(i => i < record.Count ? record[i] : null).ToArray()));
        }

        return table;
    }

    private static string DetectEncoding(byte[] bytes)
    {
        try
        {
            new UTF8Encoding(false, true).GetString(bytes);
            return "utf-8";
        }
        catch (DecoderFallbackException)
        {
            return "windows-1252";
        }
    }

    private static string DetectDelimiter(string text)
    {
        var lines = text.Split('\n').Where(l => l.Trim().Length > 0).Take(10).ToList();
        return Delimiters.Select(d => d.Value)
            .OrderByDescending(d => lines.Sum(l => l.Count(ch => ch == d[0])))
            .First();
    }
}
