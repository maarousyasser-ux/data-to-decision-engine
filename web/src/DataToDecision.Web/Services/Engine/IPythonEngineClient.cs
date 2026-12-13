using DataToDecision.Web.Models.Dto;

namespace DataToDecision.Web.Services.Engine;

/// <summary>Typed client of the Python FastAPI engine (CDC §4.3).</summary>
public interface IPythonEngineClient
{
    Task<bool> HealthAsync(CancellationToken ct = default);
    Task<ProfileResponse> ProfileAsync(ProfileRequest request, CancellationToken ct = default);
    Task<CleanPreviewResponse> PreviewCleanAsync(CleanPreviewRequest request, CancellationToken ct = default);
    Task<CleanApplyResponse> ApplyCleanAsync(CleanApplyRequest request, CancellationToken ct = default);
    Task<AnalyzeResponse> AnalyzeAsync(AnalyzeRequest request, CancellationToken ct = default);
    Task<InsightsResponse> InsightsAsync(InsightsRequest request, CancellationToken ct = default);
}

/// <summary>Engine failure with a message that can be shown to the user (no stack trace, no internal URL).</summary>
public class EngineException : Exception
{
    public EngineException(string userMessage, Exception? inner = null) : base(userMessage, inner)
    {
    }

    /// <summary>True when the engine rejected the input (4xx): the file or the request is the problem, not the service.</summary>
    public bool IsInputError { get; init; }
}
