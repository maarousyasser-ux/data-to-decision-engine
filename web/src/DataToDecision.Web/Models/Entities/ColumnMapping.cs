namespace DataToDecision.Web.Models.Entities;

public class ColumnMapping
{
    public int Id { get; set; }
    public int DatasetId { get; set; }
    public Dataset? Dataset { get; set; }

    public string ColumnName { get; set; } = string.Empty;

    /// <summary>One of MappingRoles: Date, Amount, Quantity, Category, Region, OrderId, Return, Ignore.</summary>
    public string Role { get; set; } = "Ignore";
    public bool IsRequired { get; set; }
}
