namespace DataToDecision.Web.Options;

/// <summary>Section "Engine" of appsettings / env vars (Engine__BaseUrl, Engine__ApiKey…).</summary>
public class EngineOptions
{
    public const string SectionName = "Engine";

    /// <summary>Http = calls the Python FastAPI service. Fake = in-process C# engine for development and tests.</summary>
    public string Mode { get; set; } = "Http";

    public string BaseUrl { get; set; } = "http://localhost:8000";

    /// <summary>Internal API key sent in the X-API-Key header. Must come from an environment variable / secret.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Timeout of one engine call (profiling / apply of a 50 MB file can take a while).</summary>
    public int TimeoutSeconds { get; set; } = 120;

    public bool IsFake => string.Equals(Mode, "Fake", StringComparison.OrdinalIgnoreCase);
}
