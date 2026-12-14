using System.Globalization;
using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Services.Storage;

namespace DataToDecision.Web.Services.Engine;

/// <summary>
/// DEVELOPMENT ENGINE (Engine:Mode = "Fake"). Implements the same contract as the Python FastAPI service,
/// in-process and simplified, so that the web application, its tests and the demo run without Python.
/// It is NOT the reference implementation: the Python engine (engine/) owns the real algorithms,
/// the score formula and the performance targets.
/// </summary>
public class FakeEngineClient : IPythonEngineClient
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] MissingTokens = { "", "na", "n/a", "nan", "null", "none", "-", "?" };
    private static readonly (string Key, string Format)[] DateFormats =
    {
        ("iso", "yyyy-MM-dd"), ("iso-time", "yyyy-MM-dd HH:mm:ss"), ("iso-t", "yyyy-MM-ddTHH:mm:ss"),
        ("slash-ymd", "yyyy/MM/dd"), ("dmy-slash", "dd/MM/yyyy"), ("dmy-slash", "d/M/yyyy"),
        ("dmy-dash", "dd-MM-yyyy"), ("dmy-dot", "dd.MM.yyyy"),
    };

    private readonly IFileStorageService _storage;

    public FakeEngineClient(IFileStorageService storage)
    {
        _storage = storage;
    }

    public Task<bool> HealthAsync(CancellationToken ct = default) => Task.FromResult(true);

    // ------------------------------------------------------------------ profile

    public Task<ProfileResponse> ProfileAsync(ProfileRequest request, CancellationToken ct = default)
    {
        var table = Load(request.FileRef);
        if (table.Headers.Count == 0)
        {
            throw new EngineException("No header row found.") { IsInputError = true };
        }
        return Task.FromResult(Profile(table, request.TypeOverrides));
    }

    private static ProfileResponse Profile(TabularData table, Dictionary<string, string>? overrides = null)
    {
        var rows = table.Rows.Count;
        var response = new ProfileResponse { RowCount = rows, ColumnCount = table.Headers.Count };
        var outlierRows = new HashSet<int>();
        var formatColumns = 0;

        for (var c = 0; c < table.Headers.Count; c++)
        {
            var name = table.Headers[c];
            var values = table.Rows.Select(r => r.Values[c]).ToList();
            var present = values.Where(v => !IsMissing(v)).Select(v => v!.Trim()).ToList();
            var missing = rows - present.Count;
            response.MissingCells += missing;

            var type = overrides is not null && overrides.TryGetValue(name, out var forced) ? forced : DetectType(present, rows);
            var col = new ColumnProfileDto
            {
                Name = name,
                DetectedType = type,
                MissingPct = rows == 0 ? 0 : Math.Round(100m * missing / rows, 1),
                SampleValues = present.Distinct().Take(5).Cast<string?>().ToList(),
            };

            string? formatIssue = null, formatFix = null, formatStrategy = null;
            var outliers = 0;
            if (type == "Number")
            {
                var bad = present.Count(v => !TryNumber(v, out _));
                if (bad > 0) { formatIssue = $"{bad} value(s) are not numbers"; formatFix = "Trim spaces / fix the values"; formatStrategy = "trim_whitespace"; }
                var bounds = IqrBounds(present);
                if (bounds is { } b)
                {
                    for (var r = 0; r < rows; r++)
                    {
                        if (!IsMissing(values[r]) && TryNumber(values[r]!, out var x) && (x < b.Low || x > b.High))
                        {
                            outliers++;
                            outlierRows.Add(r);
                        }
                    }
                    if (outliers > 0) col.IssueDetail = $"{outliers} value(s) outside [{Fmt(b.Low)} ; {Fmt(b.High)}]";
                }
            }
            else if (type == "Date")
            {
                var formats = present.Select(DateFormatKey).Where(k => k is not null).Distinct().Count();
                if (formats > 1) { formatIssue = $"{formats} date formats"; formatFix = "Standardize dates (YYYY-MM-DD)"; formatStrategy = "standardize_dates"; }
            }
            else if (type == "Category")
            {
                var variants = present.GroupBy(v => v.ToLowerInvariant()).FirstOrDefault(g => g.Distinct().Count() > 1);
                if (variants is not null)
                {
                    formatIssue = "'" + string.Join("' / '", variants.Distinct().Take(3)) + "'";
                    formatFix = "Normalize case";
                    formatStrategy = "normalize_case";
                }
            }

            if (outliers > 0)
            {
                col.IssueType = "Outliers";
                col.SuggestedFix = "Cap outliers to IQR limits";
                col.SuggestedStrategy = "cap_iqr";
                response.OutlierCount += outliers;
            }
            else if (formatIssue is not null)
            {
                col.IssueType = "Format";
                col.IssueDetail = formatIssue;
                col.SuggestedFix = formatFix;
                col.SuggestedStrategy = formatStrategy;
            }
            else if (missing > 0)
            {
                col.IssueType = "Missing";
                col.IssueDetail = $"{missing} missing value(s)";
                col.SuggestedFix = type == "Number" ? "Fill missing with median" : "Fill missing with mode";
                col.SuggestedStrategy = type == "Number" ? "fill_median" : "fill_mode";
            }
            if (formatIssue is not null) formatColumns++;
            response.Columns.Add(col);
        }

        response.DuplicateRows = rows - table.Rows.Select(RowKey).Distinct().Count();
        response.FormatIssues = formatColumns;
        var cells = Math.Max(1, rows * table.Headers.Count);
        response.MissingPct = Math.Round(100m * response.MissingCells / cells, 1);
        response.QualityScore = Score(rows, table.Headers.Count, response.MissingCells, response.DuplicateRows, outlierRows.Count, formatColumns);
        return response;
    }

    /// <summary>CDC §3 reference formula; rates are normalized (×10) so that a few % of problems already cost points.</summary>
    private static int Score(int rows, int cols, int missingCells, int duplicates, int outlierRows, int formatColumns)
    {
        if (rows == 0 || cols == 0) return 0;
        double missing = Math.Min(1, 10.0 * missingCells / (rows * cols));
        double dup = Math.Min(1, 10.0 * duplicates / rows);
        double outl = Math.Min(1, 10.0 * outlierRows / rows);
        double fmt = Math.Min(1, (double)formatColumns / cols * 2);
        return (int)Math.Round(Math.Clamp(100 - 40 * missing - 20 * dup - 20 * outl - 20 * fmt, 0, 100));
    }

    private static string DetectType(List<string> present, int rows)
    {
        if (present.Count == 0) return "Text";
        double dates = present.Count(v => DateFormatKey(v) is not null);
        double numbers = present.Count(v => TryNumber(v, out _));
        if (dates / present.Count >= 0.8) return "Date";
        if (numbers / present.Count >= 0.8) return "Number";
        var distinct = present.Select(v => v.ToLowerInvariant()).Distinct().Count();
        return distinct <= Math.Max(20, rows * 0.05) ? "Category" : "Text";
    }

    // ------------------------------------------------------------------ cleaning

    public Task<CleanPreviewResponse> PreviewCleanAsync(CleanPreviewRequest request, CancellationToken ct = default)
    {
        var before = Load(request.FileRef);
        foreach (var step in request.Steps.OrderBy(s => s.Order)) ApplyStep(before, step);

        var after = before.Clone();
        var affected = ApplyStep(after, request.Step);
        var afterById = after.Rows.ToDictionary(r => r.Id);

        var changedIds = before.Rows
            .Where(r => !afterById.TryGetValue(r.Id, out var a) || !a.Values.SequenceEqual(r.Values))
            .Select(r => r.Id)
            .Take(request.SampleSize)
            .ToHashSet();
        var sample = before.Rows.Where(r => changedIds.Contains(r.Id))
            .Concat(before.Rows.Where(r => !changedIds.Contains(r.Id)))
            .Take(request.SampleSize)
            .OrderBy(r => r.Id)
            .ToList();

        return Task.FromResult(new CleanPreviewResponse
        {
            Columns = before.Headers.ToList(),
            Before = sample.Select(r => r.Values.ToList()).ToList(),
            After = sample.Select(r => afterById.TryGetValue(r.Id, out var a) ? a.Values.ToList() : null).ToList(),
            HighlightColumn = request.Step.ColumnName,
            AffectedRows = affected,
            ProjectedScore = Profile(after).QualityScore,
        });
    }

    public async Task<CleanApplyResponse> ApplyCleanAsync(CleanApplyRequest request, CancellationToken ct = default)
    {
        var table = Load(request.FileRef);
        var results = new List<StepResultDto>();
        foreach (var step in request.Steps.OrderBy(s => s.Order))
        {
            results.Add(new StepResultDto { Order = step.Order, AffectedRows = ApplyStep(table, step) });
        }
        await using (var output = _storage.OpenWrite(request.OutputRef))
        {
            TabularFile.WriteCsv(table, output);
        }
        return new CleanApplyResponse
        {
            OutputRef = request.OutputRef,
            RowCount = table.Rows.Count,
            ColumnCount = table.Headers.Count,
            QualityScore = Profile(table).QualityScore,
            StepResults = results,
        };
    }

    /// <summary>Applies one step in place; returns the number of affected rows.</summary>
    private static int ApplyStep(TabularData table, CleanStepDto step)
    {
        var c = step.ColumnName is null ? -1 : table.Headers.IndexOf(step.ColumnName);
        if (step.ColumnName is not null && c < 0)
        {
            throw new EngineException($"Column “{step.ColumnName}” does not exist.") { IsInputError = true };
        }
        var present = c < 0 ? new List<string>() : table.Rows.Select(r => r.Values[c]).Where(v => !IsMissing(v)).Select(v => v!.Trim()).ToList();
        var numbers = present.Select(v => TryNumber(v, out var x) ? x : (decimal?)null).Where(x => x is not null).Select(x => x!.Value).ToList();

        int FillMissing(string? value)
        {
            if (value is null) return 0;
            var n = 0;
            foreach (var row in table.Rows.Where(r => IsMissing(r.Values[c]))) { row.Values[c] = value; n++; }
            return n;
        }

        int MapValues(Func<string, string?> map)
        {
            var n = 0;
            foreach (var row in table.Rows)
            {
                var v = row.Values[c];
                if (IsMissing(v)) continue;
                var mapped = map(v!);
                if (mapped != v) { row.Values[c] = mapped; n++; }
            }
            return n;
        }

        int RemoveWhere(Func<TabularRow, bool> predicate) => table.Rows.RemoveAll(r => predicate(r));

        switch (step.Action)
        {
            case "fill_median":
                return FillMissing(numbers.Count == 0 ? null : Fmt(Median(numbers)));
            case "fill_mean":
                return FillMissing(numbers.Count == 0 ? null : Fmt(Math.Round(numbers.Average(), 2)));
            case "fill_mode":
                return FillMissing(present.GroupBy(v => v).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault());
            case "fill_constant":
                return FillMissing(step.Parameters.GetValueOrDefault("value") ?? "");
            case "drop_missing_rows":
                return c < 0 ? RemoveWhere(r => r.Values.Any(IsMissing)) : RemoveWhere(r => IsMissing(r.Values[c]));
            case "cap_iqr":
            {
                if (IqrBounds(present) is not { } b) return 0;
                return MapValues(v => TryNumber(v, out var x) && (x < b.Low || x > b.High) ? Fmt(Math.Clamp(x, b.Low, b.High)) : v);
            }
            case "drop_outliers":
            {
                if (IqrBounds(present) is not { } b) return 0;
                return RemoveWhere(r => !IsMissing(r.Values[c]) && TryNumber(r.Values[c]!, out var x) && (x < b.Low || x > b.High));
            }
            case "dedupe_keep_first":
            case "dedupe_keep_last":
            {
                var ordered = step.Action == "dedupe_keep_first" ? table.Rows : Enumerable.Reverse(table.Rows).ToList();
                var seen = new HashSet<string>();
                var duplicates = ordered.Where(r => !seen.Add(RowKey(r))).Select(r => r.Id).ToHashSet();
                return RemoveWhere(r => duplicates.Contains(r.Id));
            }
            case "standardize_dates":
                return MapValues(v => TryDate(v, out var d) ? d.ToString("yyyy-MM-dd", Inv) : v);
            case "normalize_case":
                return MapValues(v => Inv.TextInfo.ToTitleCase(v.Trim().ToLowerInvariant()));
            case "trim_whitespace":
                return c < 0 ? 0 : MapValues(v => string.Join(' ', v.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
            default:
                throw new EngineException($"Unknown cleaning action “{step.Action}”.") { IsInputError = true };
        }
    }

    // ------------------------------------------------------------------ analytics

    private record Fact(DateTime Date, decimal Revenue, decimal Amount, string? OrderId, string? Category, string? Region, bool Returned);

    public Task<AnalyzeResponse> AnalyzeAsync(AnalyzeRequest request, CancellationToken ct = default)
    {
        var all = LoadFacts(request.FileRef, request.Mapping);
        var facts = ApplyFilters(all, request.Filters);
        var hasReturn = request.Mapping.ContainsValue("ReturnStatus");
        var hasOrderId = request.Mapping.ContainsValue("OrderId");
        var canCount = hasOrderId || request.OneRowPerOrder;

        var months = facts.GroupBy(f => Month(f.Date)).OrderBy(g => g.Key).ToList();
        var response = new AnalyzeResponse
        {
            Categories = all.Where(f => f.Category is not null).Select(f => f.Category!).Distinct().OrderBy(x => x).ToList(),
            Regions = all.Where(f => f.Region is not null).Select(f => f.Region!).Distinct().OrderBy(x => x).ToList(),
            Monthly = months.Select(g => new PeriodValueDto { Period = g.Key, Value = Math.Round(g.Sum(f => f.Revenue), 2) }).ToList(),
            ByCategory = facts.Where(f => f.Category is not null).GroupBy(f => f.Category!)
                .Select(g => new CategoryValueDto { Category = g.Key, Value = Math.Round(g.Sum(f => f.Revenue), 2) })
                .OrderByDescending(x => x.Value).ToList(),
        };

        var totals = Measure(facts, hasOrderId, hasReturn);
        response.Kpis = new KpiDto
        {
            Revenue = totals.Revenue,
            Orders = canCount ? totals.Orders : null,
            AvgBasket = canCount ? totals.Basket : null,
            ReturnRate = totals.ReturnRate,
        };
        if (months.Count >= 1)
        {
            response.CurrentPeriod = months[^1].Key;
            var reference = DateTime.ParseExact(months[^1].Key, "yyyy-MM", Inv)
                .AddMonths(request.Comparison == "previousYear" ? -12 : -1).ToString("yyyy-MM", Inv);
            var before = months.FirstOrDefault(m => m.Key == reference);
            if (before is not null)
            {
                response.PreviousPeriod = reference;
                var cur = Measure(months[^1].ToList(), hasOrderId, hasReturn);
                var prev = Measure(before.ToList(), hasOrderId, hasReturn);
                response.Kpis.RevenueDeltaPct = Delta(cur.Revenue, prev.Revenue);
                response.Kpis.OrdersDeltaPct = canCount ? Delta(cur.Orders, prev.Orders) : null;
                response.Kpis.AvgBasketDeltaPct = canCount ? Delta(cur.Basket, prev.Basket) : null;
                response.Kpis.ReturnRateDeltaPct = cur.ReturnRate is { } cr && prev.ReturnRate is { } pr ? Delta(cr, pr) : null;
            }
        }

        var byMonth = all.GroupBy(f => Month(f.Date)).ToDictionary(g => g.Key, g => g.Sum(f => f.Revenue));
        var previousYear = response.Monthly.Select(m =>
        {
            var key = DateTime.ParseExact(m.Period, "yyyy-MM", Inv).AddYears(-1).ToString("yyyy-MM", Inv);
            return new PeriodValueDto { Period = key, Value = Math.Round(byMonth.GetValueOrDefault(key), 2) };
        }).ToList();
        if (previousYear.Any(p => p.Value != 0)) response.PreviousYearMonthly = previousYear;

        return Task.FromResult(response);
    }

    private static (decimal Revenue, int Orders, decimal Basket, decimal? ReturnRate) Measure(List<Fact> facts, bool hasOrderId, bool hasReturn)
    {
        var revenue = Math.Round(facts.Sum(f => f.Revenue), 2);
        var orders = hasOrderId ? facts.Select(f => f.OrderId).Distinct().Count() : facts.Count;
        var returned = hasOrderId ? facts.Where(f => f.Returned).Select(f => f.OrderId).Distinct().Count() : facts.Count(f => f.Returned);
        return (revenue, orders, orders == 0 ? 0 : Math.Round(revenue / orders, 2),
            hasReturn ? (orders == 0 ? 0 : Math.Round(100m * returned / orders, 2)) : null);
    }

    private List<Fact> LoadFacts(string fileRef, Dictionary<string, string> mapping)
    {
        var table = Load(fileRef);
        int Col(string role)
        {
            var name = mapping.FirstOrDefault(kv => kv.Value == role).Key;
            return name is null ? -1 : table.Headers.IndexOf(name);
        }
        int date = Col("Date"), amount = Col("Amount"), qty = Col("Quantity"), price = Col("UnitPrice"), cat = Col("Category"),
            region = Col("Region"), order = Col("OrderId"), ret = Col("ReturnStatus");
        if (date < 0 || (amount < 0 && (qty < 0 || price < 0)))
            throw new EngineException("A Date column and either Amount, or Quantity and UnitPrice, are required.") { IsInputError = true };

        var facts = new List<Fact>();
        foreach (var row in table.Rows)
        {
            if (!TryDate(row.Values[date] ?? "", out var d)) continue;

            // Revenue = Amount, otherwise Quantity × UnitPrice.
            decimal revenue, unit;
            if (amount >= 0)
            {
                if (!TryNumber(row.Values[amount] ?? "", out revenue)) continue;
                unit = price >= 0 && TryNumber(row.Values[price] ?? "", out var p) ? p : revenue;
            }
            else
            {
                if (!TryNumber(row.Values[price] ?? "", out unit) || !TryNumber(row.Values[qty] ?? "", out var q)) continue;
                revenue = unit * q;
            }

            facts.Add(new Fact(d, revenue, unit,
                order >= 0 ? row.Values[order] : row.Id.ToString(Inv),
                cat >= 0 && !IsMissing(row.Values[cat]) ? row.Values[cat]!.Trim() : null,
                region >= 0 && !IsMissing(row.Values[region]) ? row.Values[region]!.Trim() : null,
                ret >= 0 && IsTruthy(row.Values[ret])));
        }

        return facts;
    }

    private static List<Fact> ApplyFilters(List<Fact> facts, AnalyzeFilters? f)
    {
        if (f is null) return facts;
        IEnumerable<Fact> q = facts;
        if (DateTime.TryParseExact(f.From, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var from)) q = q.Where(x => x.Date >= from);
        if (DateTime.TryParseExact(f.To, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var to)) q = q.Where(x => x.Date < to.AddDays(1));
        if (!string.IsNullOrEmpty(f.Category)) q = q.Where(x => x.Category == f.Category);
        if (!string.IsNullOrEmpty(f.Region)) q = q.Where(x => x.Region == f.Region);
        return q.ToList();
    }

    // ------------------------------------------------------------------ insights

    public Task<InsightsResponse> InsightsAsync(InsightsRequest request, CancellationToken ct = default)
    {
        var facts = LoadFacts(request.FileRef, request.Mapping);
        var hasReturn = request.Mapping.ContainsValue("ReturnStatus");
        var hasOrderId = request.Mapping.ContainsValue("OrderId");
        var rules = request.Rules.ToDictionary(r => r.RuleKey);
        bool Enabled(string key) => !rules.TryGetValue(key, out var r) || r.Enabled;
        decimal Threshold(string key, decimal fallback) => rules.TryGetValue(key, out var r) ? r.Threshold : fallback;

        var response = new InsightsResponse();
        var months = facts.GroupBy(f => Month(f.Date)).OrderBy(g => g.Key).ToList();

        if (Enabled("returns_rising") && hasReturn && months.Count >= 2)
        {
            var n = Math.Max(2, (int)Threshold("returns_rising", 3));
            var rates = months.Select(g => (g.Key, Rate: Measure(g.ToList(), hasOrderId, true).ReturnRate ?? 0)).ToList();
            var streak = 0;
            for (var i = rates.Count - 1; i > 0 && rates[i].Rate > rates[i - 1].Rate; i--) streak++;
            if (streak >= n)
            {
                var tail = rates.Skip(rates.Count - streak - 1).ToList();
                response.Insights.Add(new InsightDto
                {
                    RuleKey = "returns_rising", Severity = "High",
                    Title = $"Return rate rising for {streak} months",
                    Evidence = "Return rate " + string.Join(" → ", tail.Select(t => $"{t.Rate:0.#} %")) + $" ({tail[0].Key} – {tail[^1].Key})",
                    Recommendation = "Analyse the products and categories whose returns are increasing.",
                });
            }
        }

        if (Enabled("price_spikes") && IqrBounds(facts.Select(f => f.Amount.ToString(Inv)).ToList(), Threshold("price_spikes", 1.5m)) is { } b)
        {
            var spikes = facts.Where(f => f.Amount > b.High).ToList();
            if (spikes.Count > 0)
            {
                response.Insights.Add(new InsightDto
                {
                    RuleKey = "price_spikes", Severity = "High",
                    Title = $"{spikes.Count} transaction(s) with an abnormal price",
                    Evidence = $"{spikes.Count} amount(s) above {Num(b.High)} (max {Num(spikes.Max(s => s.Amount))})",
                    Recommendation = "Check these transactions: input error, fraud or exceptional sale?",
                });
            }
        }

        var total = facts.Sum(f => f.Revenue);
        if (Enabled("revenue_concentration") && total > 0)
        {
            var top = facts.Where(f => f.Category is not null).GroupBy(f => f.Category!)
                .Select(g => (Category: g.Key, Revenue: g.Sum(f => f.Revenue))).OrderByDescending(x => x.Revenue).FirstOrDefault();
            var share = top.Category is null ? 0 : 100 * top.Revenue / total;
            if (share > Threshold("revenue_concentration", 35))
            {
                response.Insights.Add(new InsightDto
                {
                    RuleKey = "revenue_concentration", Severity = "Medium",
                    Title = $"{top.Category} = {share:0} % of revenue",
                    Evidence = $"{Num(top.Revenue)} of {Num(total)} (threshold {Threshold("revenue_concentration", 35):0} %)",
                    Recommendation = "Monitor the dependency on this category and develop the others.",
                });
            }
        }

        var years = facts.GroupBy(f => f.Date.Year).OrderBy(g => g.Key).ToList();
        if (Enabled("basket_decline") && years.Count >= 2)
        {
            var cur = Measure(years[^1].ToList(), hasOrderId, false).Basket;
            var prev = Measure(years[^2].ToList(), hasOrderId, false).Basket;
            var change = Delta(cur, prev);
            if (change is { } ch && ch < -Threshold("basket_decline", 0))
            {
                response.Insights.Add(new InsightDto
                {
                    RuleKey = "basket_decline", Severity = "Medium",
                    Title = $"Average basket down {Math.Abs(ch):0.#} % year on year",
                    Evidence = $"{years[^2].Key}: {Num(prev)} → {years[^1].Key}: {Num(cur)}",
                    Recommendation = "Analyse the causes: product mix, discounts, fewer items per order.",
                });
            }
        }

        if (Enabled("seasonal_peak") && months.Count >= 3)
        {
            var revenues = months.Select(g => (g.Key, Revenue: g.Sum(f => f.Revenue))).ToList();
            var average = revenues.Average(m => m.Revenue);
            var peak = revenues.MaxBy(m => m.Revenue);
            var factor = Threshold("seasonal_peak", 1.5m);
            if (average > 0 && peak.Revenue > factor * average)
            {
                response.Insights.Add(new InsightDto
                {
                    RuleKey = "seasonal_peak", Severity = "Info",
                    Title = $"Seasonal peak in {DateTime.ParseExact(peak.Key, "yyyy-MM", Inv):MMMM yyyy}",
                    Evidence = $"{Num(peak.Revenue)} = {peak.Revenue / average:0.##} × the monthly average ({Num(average)})",
                    Recommendation = "Identify the events or factors behind this increase and plan for them.",
                });
            }
        }

        void NotEvaluated(string key, string label, string reason)
        {
            if (!Enabled(key)) return;
            response.Insights.RemoveAll(i => i.RuleKey == key);
            response.Insights.Add(new InsightDto
            {
                RuleKey = key, Severity = "Info", Title = label, Evidence = "", Recommendation = "",
                EvaluationStatus = "NotEvaluated", NotEvaluatedReason = reason,
            });
        }

        if (!hasReturn) NotEvaluated("returns_rising", "Return rate rising", "No ReturnStatus column is mapped.");
        else if (months.Count < 4) NotEvaluated("returns_rising", "Return rate rising", "Less than 4 months of data.");
        if (facts.Count < 20) NotEvaluated("price_spikes", "Price spikes", "Fewer than 20 valid transactions.");
        if (facts.Where(f => f.Category is not null).Select(f => f.Category).Distinct().Count() < 2)
            NotEvaluated("revenue_concentration", "Revenue concentration", "Fewer than 2 categories.");
        if (!hasOrderId && !request.OneRowPerOrder) NotEvaluated("basket_decline", "Average basket decline", "No OrderId column is mapped.");
        else if (months.Count < 13) NotEvaluated("basket_decline", "Average basket decline", "History shorter than 13 months.");
        if (months.Count < 6) NotEvaluated("seasonal_peak", "Seasonal peak", "Less than 6 months of data.");

        return Task.FromResult(response);
    }

    // ------------------------------------------------------------------ helpers

    private TabularData Load(string fileRef)
    {
        if (!_storage.Exists(fileRef))
        {
            throw new EngineException("The file was not found in the shared storage.") { IsInputError = true };
        }
        using var stream = _storage.OpenRead(fileRef);
        try
        {
            return TabularFile.Read(stream, fileRef);
        }
        catch (Exception ex) when (ex is not EngineException)
        {
            throw new EngineException("The file could not be read. Check that it is a valid CSV or XLSX file with a header row.", ex) { IsInputError = true };
        }
    }

    private static bool IsMissing(string? v) => v is null || MissingTokens.Contains(v.Trim().ToLowerInvariant());

    private static bool IsTruthy(string? v) =>
        v is not null && (new[] { "1", "true", "yes", "y", "oui", "returned", "retour" }.Contains(v.Trim().ToLowerInvariant())
                          || (TryNumber(v, out var n) && n > 0));

    private static bool TryNumber(string value, out decimal result)
    {
        var v = value.Trim().Replace(" ", "").Replace(" ", "");
        if (v.Contains(',') && !v.Contains('.')) v = v.Replace(',', '.');
        return decimal.TryParse(v, NumberStyles.Float, Inv, out result);
    }

    private static string? DateFormatKey(string value)
    {
        var v = value.Trim();
        if (v.Length < 8 || v.All(char.IsDigit)) return null;
        foreach (var (key, format) in DateFormats)
        {
            if (DateTime.TryParseExact(v, format, Inv, DateTimeStyles.None, out _)) return key;
        }
        return null;
    }

    private static bool TryDate(string value, out DateTime date)
    {
        var v = value.Trim();
        foreach (var (_, format) in DateFormats)
        {
            if (DateTime.TryParseExact(v, format, Inv, DateTimeStyles.None, out date)) return true;
        }
        date = default;
        return false;
    }

    private static (decimal Low, decimal High)? IqrBounds(List<string> present, decimal k = 1.5m)
    {
        var numbers = present.Select(v => TryNumber(v, out var x) ? x : (decimal?)null).Where(x => x is not null).Select(x => x!.Value).OrderBy(x => x).ToList();
        if (numbers.Count < 4) return null;
        var q1 = Quantile(numbers, 0.25m);
        var q3 = Quantile(numbers, 0.75m);
        var iqr = q3 - q1;
        if (iqr == 0) return null;
        return (q1 - k * iqr, q3 + k * iqr);
    }

    private static decimal Quantile(List<decimal> sorted, decimal q)
    {
        var pos = (sorted.Count - 1) * q;
        var lo = (int)Math.Floor(pos);
        var hi = (int)Math.Ceiling(pos);
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
    }

    private static decimal Median(List<decimal> values) => Quantile(values.OrderBy(x => x).ToList(), 0.5m);

    private static decimal? Delta(decimal current, decimal previous) =>
        previous == 0 ? null : Math.Round(100 * (current - previous) / previous, 1);

    private static string Month(DateTime d) => d.ToString("yyyy-MM", Inv);

    private static string RowKey(TabularRow r) => string.Join("\u001f", r.Values.Select(v => v?.Trim() ?? ""));

    /// <summary>Plain number written into the data (no thousands separator).</summary>
    private static string Fmt(decimal v) => Math.Round(v, 2).ToString("0.##", Inv);

    /// <summary>Number shown in an insight evidence.</summary>
    private static string Num(decimal v) => v.ToString(Math.Abs(v) >= 1000 ? "#,0" : "#,0.##", Inv);
}
