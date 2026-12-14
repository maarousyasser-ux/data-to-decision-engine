using System.Globalization;
using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Services.Storage;

namespace DataToDecision.Web.Services.Engine;

/// <summary>Descriptive statistics of a column (RF-17A), until the engine returns them itself.</summary>
public record ColumnStatistics(int Distinct, decimal? Min, decimal? Max, decimal? Mean, decimal? Median, decimal? StdDev, List<string> Frequent)
{
    public static Dictionary<string, ColumnStatistics> Compute(TabularData table, List<ColumnProfileDto> columns)
    {
        var result = new Dictionary<string, ColumnStatistics>();
        foreach (var column in columns)
        {
            var index = table.Headers.IndexOf(column.Name);
            if (index < 0) continue;
            var present = table.Rows.Select(r => r.Values[index]?.Trim()).Where(v => !string.IsNullOrEmpty(v)).Select(v => v!).ToList();
            var distinct = present.Distinct().Count();

            if (column.DetectedType == "Number")
            {
                var numbers = present
                    .Select(v => decimal.TryParse(v.Replace(" ", "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : (decimal?)null)
                    .Where(n => n is not null).Select(n => n!.Value).OrderBy(n => n).ToList();
                if (numbers.Count > 0)
                {
                    var mean = numbers.Average();
                    var variance = numbers.Count < 2 ? 0 : numbers.Sum(n => Math.Pow((double)(n - mean), 2)) / (numbers.Count - 1);
                    var median = (numbers[(numbers.Count - 1) / 2] + numbers[numbers.Count / 2]) / 2;
                    result[column.Name] = new(distinct, numbers[0], numbers[^1], Math.Round(mean, 2), Math.Round(median, 2),
                        Math.Round((decimal)Math.Sqrt(variance), 2), new());
                    continue;
                }
            }

            var frequent = present.GroupBy(v => v).OrderByDescending(g => g.Count()).Take(3).Select(g => $"{g.Key} ({g.Count()})").ToList();
            result[column.Name] = new(distinct, null, null, null, null, null, frequent);
        }

        return result;
    }
}
