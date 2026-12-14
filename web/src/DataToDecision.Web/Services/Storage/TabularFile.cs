using System.Globalization;
using System.Text;
using ClosedXML.Excel;

namespace DataToDecision.Web.Services.Storage;

/// <summary>In-memory table read from a CSV or XLSX file. Used by the XLSX export and by the
/// development engine (FakeEngineClient); the real treatments are done by the Python engine.</summary>
public class TabularData
{
    public List<string> Headers { get; } = new();
    public List<TabularRow> Rows { get; } = new();

    public TabularData Clone()
    {
        var copy = new TabularData();
        copy.Headers.AddRange(Headers);
        copy.Rows.AddRange(Rows.Select(r => new TabularRow(r.Id, (string?[])r.Values.Clone())));
        return copy;
    }
}

/// <summary>A row keeps the index it had in the original file so that before/after samples can be matched.</summary>
public record TabularRow(int Id, string?[] Values);

public static class TabularFile
{
    public static TabularData Read(Stream stream, string fileRef)
    {
        return fileRef.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) ? ReadXlsx(stream) : ReadCsv(stream);
    }

    public static TabularData ReadCsv(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var bytes = buffer.ToArray();

        string text;
        try
        {
            text = new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            text = Encoding.Latin1.GetString(bytes);
        }
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];

        var delimiter = DetectDelimiter(text);
        var records = ParseCsv(text, delimiter);
        var table = new TabularData();
        if (records.Count == 0) return table;

        table.Headers.AddRange(records[0].Select((h, i) => string.IsNullOrWhiteSpace(h) ? $"Column{i + 1}" : h.Trim()));
        for (var r = 1; r < records.Count; r++)
        {
            var record = records[r];
            if (record.Count == 1 && string.IsNullOrEmpty(record[0])) continue; // blank line
            var values = new string?[table.Headers.Count];
            for (var c = 0; c < values.Length; c++)
            {
                values[c] = c < record.Count ? record[c] : null;
            }
            table.Rows.Add(new TabularRow(r - 1, values));
        }
        return table;
    }

    public static TabularData ReadXlsx(Stream stream)
    {
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheets.First();
        var table = new TabularData();
        var range = sheet.RangeUsed();
        if (range is null) return table;

        var firstRow = range.FirstRow().RowNumber();
        var firstCol = range.FirstColumn().ColumnNumber();
        var lastCol = range.LastColumn().ColumnNumber();
        for (var c = firstCol; c <= lastCol; c++)
        {
            var h = sheet.Cell(firstRow, c).GetString().Trim();
            table.Headers.Add(h.Length == 0 ? $"Column{c - firstCol + 1}" : h);
        }
        var id = 0;
        foreach (var row in range.RowsUsed().Skip(1))
        {
            var values = new string?[table.Headers.Count];
            for (var c = firstCol; c <= lastCol; c++)
            {
                var cell = sheet.Cell(row.RowNumber(), c);
                values[c - firstCol] = cell.IsEmpty() ? null : cell.Value.Type switch
                {
                    XLDataType.DateTime => cell.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    XLDataType.Number => cell.GetDouble().ToString(CultureInfo.InvariantCulture),
                    XLDataType.Boolean => cell.GetBoolean() ? "true" : "false",
                    _ => cell.GetString(),
                };
            }
            table.Rows.Add(new TabularRow(id++, values));
        }
        return table;
    }

    public static void WriteCsv(TabularData table, Stream stream)
    {
        using var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true);
        writer.WriteLine(string.Join(",", table.Headers.Select(Quote)));
        foreach (var row in table.Rows)
        {
            writer.WriteLine(string.Join(",", row.Values.Select(Quote)));
        }
    }

    public static void WriteXlsx(TabularData table, Stream stream, string sheetName = "Data")
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(sheetName);
        for (var c = 0; c < table.Headers.Count; c++)
        {
            sheet.Cell(1, c + 1).Value = table.Headers[c];
        }
        for (var r = 0; r < table.Rows.Count; r++)
        {
            var values = table.Rows[r].Values;
            for (var c = 0; c < values.Length; c++)
            {
                var v = values[c];
                if (string.IsNullOrEmpty(v)) continue;
                var cell = sheet.Cell(r + 2, c + 1);
                if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) cell.Value = number;
                else if (DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    cell.Value = date;
                    cell.Style.DateFormat.Format = "yyyy-mm-dd";
                }
                else cell.Value = v;
            }
        }
        var header = sheet.Row(1);
        header.Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
        sheet.Columns(1, Math.Max(1, table.Headers.Count)).AdjustToContents(1, Math.Min(200, table.Rows.Count + 1));
        workbook.SaveAs(stream);
    }

    private static string Quote(string? value)
    {
        if (value is null) return "";
        return value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    private static char DetectDelimiter(string text)
    {
        var firstLine = text.Split('\n', 2)[0];
        var candidates = new[] { ',', ';', '\t', '|' };
        return candidates.OrderByDescending(c => firstLine.Count(ch => ch == c)).First();
    }

    internal static List<List<string?>> ParseCsv(string text, char delimiter)
    {
        var records = new List<List<string?>>();
        var record = new List<string?>();
        var field = new StringBuilder();
        var inQuotes = false;
        var wasQuoted = false;

        void EndField()
        {
            var value = field.ToString();
            record.Add(!wasQuoted && value.Length == 0 ? null : value);
            field.Clear();
            wasQuoted = false;
        }

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else field.Append(ch);
            }
            else if (ch == '"' && field.Length == 0) { inQuotes = true; wasQuoted = true; }
            else if (ch == delimiter) EndField();
            else if (ch == '\r') { }
            else if (ch == '\n')
            {
                EndField();
                records.Add(record);
                record = new List<string?>();
            }
            else field.Append(ch);
        }
        if (field.Length > 0 || record.Count > 0)
        {
            EndField();
            records.Add(record);
        }
        return records;
    }
}
