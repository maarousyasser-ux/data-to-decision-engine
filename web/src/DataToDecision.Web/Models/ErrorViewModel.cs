namespace DataToDecision.Web.Models;

public class ErrorViewModel
{
    public string? RequestId { get; set; }

    /// <summary>HTTP status when the page is shown by the status-code middleware (404, 403…).</summary>
    public int? StatusCode { get; set; }

    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
}
