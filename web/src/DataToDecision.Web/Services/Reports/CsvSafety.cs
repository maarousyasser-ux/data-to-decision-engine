using System.Globalization;
using DataToDecision.Web.Services.Storage;

namespace DataToDecision.Web.Services.Reports;

/// <summary>A spreadsheet runs a cell starting with = + - @ as a formula: exports neutralize it (RF-41).</summary>
public static class CsvSafety
{
    public static string? Neutralize(string? value)
    {
        if (string.IsNullOrEmpty(value) || "=+-@\t\r".IndexOf(value[0]) < 0) return value;
        // Negative and signed numbers are data, not formulas.
        return decimal.TryParse(value.Replace(" ", "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _)
            ? value
            : "'" + value;
    }

    public static TabularData Neutralize(TabularData table)
    {
        var safe = new TabularData();
        safe.Headers.AddRange(table.Headers.Select(h => Neutralize(h) ?? ""));
        safe.Rows.AddRange(table.Rows.Select(r => new TabularRow(r.Id, r.Values.Select(Neutralize).ToArray())));
        return safe;
    }
}
