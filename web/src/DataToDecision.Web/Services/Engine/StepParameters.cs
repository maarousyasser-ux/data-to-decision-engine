using System.Text.Json;

namespace DataToDecision.Web.Services.Engine;

/// <summary>CleaningStep.Parameters is stored as a small JSON object, e.g. {"value":"0"}.</summary>
public static class StepParameters
{
    public static Dictionary<string, string?> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public static string? Serialize(Dictionary<string, string?> parameters) =>
        parameters.Count == 0 ? null : JsonSerializer.Serialize(parameters);

    /// <summary>Human-readable form for the cleaning log, e.g. "value = 0".</summary>
    public static string? Describe(string? json)
    {
        var p = Parse(json);
        return p.Count == 0 ? null : string.Join(", ", p.Select(kv => $"{kv.Key} = {kv.Value}"));
    }
}
