using System.Globalization;

namespace DataToDecision.Web.Infrastructure;

/// <summary>Display formats (CDC §4): French numbers, dd/mm/yyyy, MAD. Data exchanged internally stays ISO.</summary>
public static class Fmt
{
    public static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public static string Number(decimal value, int decimals = 2) => value.ToString(decimals == 0 ? "#,0" : "#,0." + new string('#', decimals), Fr);
    public static string Int(int? value) => value is null ? "—" : value.Value.ToString("#,0", Fr);
    public static string Date(DateTime utc) => utc.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    public static string DateTime(DateTime utc) => utc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
    public static string Size(long bytes) => bytes < 1024 * 1024 ? $"{Number(bytes / 1024m, 1)} KB" : $"{Number(bytes / 1024m / 1024m, 1)} MB";

    public static string Money(decimal value, string currency = "MAD") => value switch
    {
        >= 1_000_000 => Number(value / 1_000_000) + " M " + currency,
        >= 10_000 => Number(value / 1_000, 1) + " k " + currency,
        _ => Number(value, 0) + " " + currency,
    };
}
