namespace DataToDecision.Web.Models.ViewModels;

/// <summary>Business roles a column can take (CDC module 5, + Region/OrderId/Return, see DECISIONS.md).</summary>
public static class MappingRoles
{
    public const string Date = "Date";
    public const string Amount = "Amount";
    public const string Quantity = "Quantity";
    public const string Category = "Category";
    public const string Region = "Region";
    public const string OrderId = "OrderId";
    public const string Return = "Return";
    public const string Ignore = "Ignore";

    public static readonly string[] All = { Date, Amount, Quantity, Category, Region, OrderId, Return, Ignore };
    public static readonly string[] Required = { Date, Amount };
}

public class MappingViewModel
{
    public int DatasetId { get; set; }
    public string DatasetName { get; set; } = string.Empty;
    public List<MappingColumnRowViewModel> Columns { get; set; } = new();
    public string[] AvailableRoles { get; set; } = MappingRoles.All;
    public string[] RequiredRoles { get; set; } = MappingRoles.Required;

    /// <summary>Set when the mapping was reused from a dataset with the same structure.</summary>
    public string? ReusedFromDatasetName { get; set; }

    /// <summary>Server-side validation message (e.g. "Date and Amount are required").</summary>
    public string? ErrorMessage { get; set; }
}

public class MappingColumnRowViewModel
{
    public string ColumnName { get; set; } = string.Empty;
    public string DetectedType { get; set; } = "Text";
    public List<string> SampleValues { get; set; } = new();
    public string? SuggestedRole { get; set; }
    public string SelectedRole { get; set; } = MappingRoles.Ignore;
}

/// <summary>Body of the form POST /Mapping/Save.</summary>
public class MappingSaveModel
{
    public int DatasetId { get; set; }
    public List<MappingColumnSaveModel> Columns { get; set; } = new();
}

public class MappingColumnSaveModel
{
    public string ColumnName { get; set; } = string.Empty;
    public string Role { get; set; } = MappingRoles.Ignore;
}
