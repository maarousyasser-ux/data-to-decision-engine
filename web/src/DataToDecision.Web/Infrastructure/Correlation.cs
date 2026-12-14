namespace DataToDecision.Web.Infrastructure;

/// <summary>Correlation id of the job being run, sent to the engine as X-Correlation-Id (RF-65).</summary>
public static class Correlation
{
    private static readonly AsyncLocal<string?> Value = new();

    public static string? Id
    {
        get => Value.Value;
        set => Value.Value = value;
    }
}

public class CorrelationHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Remove("X-Correlation-Id");
        request.Headers.Add("X-Correlation-Id", Correlation.Id ?? Guid.NewGuid().ToString("N"));
        return base.SendAsync(request, ct);
    }
}
