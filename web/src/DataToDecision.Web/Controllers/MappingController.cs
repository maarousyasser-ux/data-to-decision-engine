using System.Text.Json;
using DataToDecision.Web.Data;
using DataToDecision.Web.Extensions;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Services.Datasets;
using DataToDecision.Web.Services.Engine;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.Controllers;

[Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
public class MappingController : Controller
{
    private readonly AppDbContext _db;
    private readonly IDatasetService _datasets;
    private readonly ILogger<MappingController> _logger;

    public MappingController(AppDbContext db, IDatasetService datasets, ILogger<MappingController> logger)
    {
        _db = db;
        _datasets = datasets;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int id, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();
        if (dataset.Status is not (DatasetStatuses.NeedsCleaning or DatasetStatuses.Cleaned))
        {
            return RedirectToAction("Report", "Profiling", new { id });
        }
        return View(await BuildModelAsync(dataset, null, null, ct));
    }

    [HttpPost]
    public async Task<IActionResult> Save(MappingSaveModel input, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(input.DatasetId, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();

        var columns = await _db.ColumnProfiles.AsNoTracking().Where(c => c.DatasetId == dataset.Id).Select(c => c.ColumnName).ToListAsync(ct);
        var submitted = input.Columns.Where(c => columns.Contains(c.ColumnName)).ToList();

        var error = Validate(submitted);
        if (error is not null)
        {
            return View("Index", await BuildModelAsync(dataset, submitted, error, ct));
        }

        _db.ColumnMappings.RemoveRange(_db.ColumnMappings.Where(m => m.DatasetId == dataset.Id));
        _db.ColumnMappings.AddRange(submitted.Select(c => new ColumnMapping { DatasetId = dataset.Id, ColumnName = c.ColumnName, Role = c.Role }));
        await _db.SaveChangesAsync(ct);

        try
        {
            await _datasets.RefreshAnalyticsAsync(dataset, ct);
        }
        catch (EngineException ex)
        {
            _logger.LogWarning(ex, "Dashboard build failed for dataset {DatasetId}", dataset.Id);
            return View("Index", await BuildModelAsync(dataset, submitted, "The mapping is saved but the dashboard could not be built: " + ex.Message, ct));
        }

        return RedirectToAction("Index", "Dashboard", new { id = dataset.Id });
    }

    /// <summary>Date and Amount are required; a role (Ignore excepted) is used once.</summary>
    internal static string? Validate(IReadOnlyCollection<MappingColumnSaveModel> columns)
    {
        if (columns.Any(c => !MappingRoles.All.Contains(c.Role)))
        {
            return "Unknown role.";
        }
        var missing = MappingRoles.Required.Where(r => columns.All(c => c.Role != r)).ToList();
        if (missing.Count > 0)
        {
            return $"{string.Join(" and ", missing)} {(missing.Count > 1 ? "are" : "is")} required to build the dashboard.";
        }
        var duplicated = columns.Where(c => c.Role != MappingRoles.Ignore).GroupBy(c => c.Role).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        return duplicated.Count > 0 ? $"The {string.Join(", ", duplicated)} role is used by several columns — keep only one." : null;
    }

    private async Task<MappingViewModel> BuildModelAsync(Dataset dataset, List<MappingColumnSaveModel>? submitted, string? error, CancellationToken ct)
    {
        var profiles = await _db.ColumnProfiles.AsNoTracking().Where(c => c.DatasetId == dataset.Id).OrderBy(c => c.Position).ToListAsync(ct);
        var saved = await _db.ColumnMappings.AsNoTracking().Where(m => m.DatasetId == dataset.Id).ToDictionaryAsync(m => m.ColumnName, m => m.Role, ct);

        string? reusedFrom = null;
        if (saved.Count == 0 && dataset.ColumnSignature is not null)
        {
            // Mapping of the latest dataset with the same columns (CDC module 5: reuse).
            var previous = await _datasets.QueryVisible(User)
                .Where(d => d.Id != dataset.Id && d.ColumnSignature == dataset.ColumnSignature && d.ColumnMappings.Any())
                .OrderByDescending(d => d.UploadedAt)
                .Select(d => new { d.Name, Mappings = d.ColumnMappings.Select(m => new { m.ColumnName, m.Role }).ToList() })
                .FirstOrDefaultAsync(ct);
            if (previous is not null)
            {
                reusedFrom = previous.Name;
                foreach (var m in previous.Mappings)
                {
                    var target = profiles.FirstOrDefault(p => string.Equals(p.ColumnName.Trim(), m.ColumnName.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (target is not null) saved[target.ColumnName] = m.Role;
                }
            }
        }

        var suggested = SuggestRoles(profiles);
        return new MappingViewModel
        {
            DatasetId = dataset.Id,
            DatasetName = dataset.Name,
            ReusedFromDatasetName = reusedFrom,
            ErrorMessage = error,
            Columns = profiles.Select(p => new MappingColumnRowViewModel
            {
                ColumnName = p.ColumnName,
                DetectedType = p.DetectedType,
                SampleValues = (JsonSerializer.Deserialize<List<string?>>(p.SampleValuesJson) ?? new()).Select(v => v ?? "").ToList(),
                SuggestedRole = suggested.GetValueOrDefault(p.ColumnName),
                SelectedRole = submitted?.FirstOrDefault(s => s.ColumnName == p.ColumnName)?.Role
                               ?? saved.GetValueOrDefault(p.ColumnName)
                               ?? suggested.GetValueOrDefault(p.ColumnName)
                               ?? MappingRoles.Ignore,
            }).ToList(),
        };
    }

    /// <summary>Role suggestion from the column name and its detected type; each role is suggested once.</summary>
    internal static Dictionary<string, string> SuggestRoles(IEnumerable<ColumnProfile> columns)
    {
        var rules = new (string Role, string? Type, string[] Keywords)[]
        {
            (MappingRoles.OrderId, null, new[] { "order_id", "orderid", "order id", "order_no", "commande", "invoice", "facture", "transaction_id" }),
            (MappingRoles.Date, "Date", new[] { "date", "jour", "day", "time", "created" }),
            (MappingRoles.Amount, "Number", new[] { "price", "prix", "amount", "montant", "revenue", "sales", "total", "ca", "unit_price" }),
            (MappingRoles.Quantity, "Number", new[] { "qty", "quantity", "quantite", "quantité", "units", "qte" }),
            (MappingRoles.Return, null, new[] { "return", "retour", "refund", "rembours" }),
            (MappingRoles.Region, null, new[] { "region", "région", "city", "ville", "country", "pays", "store", "magasin" }),
            (MappingRoles.Category, "Category", new[] { "category", "categorie", "catégorie", "product", "produit", "type", "family", "famille", "segment" }),
        };

        var result = new Dictionary<string, string>();
        var list = columns.ToList();
        foreach (var (role, type, keywords) in rules)
        {
            var match = list.FirstOrDefault(c => !result.ContainsKey(c.ColumnName)
                                                && keywords.Any(k => c.ColumnName.Contains(k, StringComparison.OrdinalIgnoreCase))
                                                && (type is null || c.DetectedType == type || role == MappingRoles.Category && c.DetectedType == "Text"))
                        ?? (role is MappingRoles.Date ? list.FirstOrDefault(c => !result.ContainsKey(c.ColumnName) && c.DetectedType == "Date") : null);
            if (match is not null) result[match.ColumnName] = role;
        }
        return result;
    }
}
