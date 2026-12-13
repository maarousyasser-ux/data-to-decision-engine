namespace DataToDecision.Web.Options;

/// <summary>Section "Storage": shared folder between the web app and the Python engine.</summary>
public class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>Root folder containing raw/, cleaned/, reports/, temp/. Relative paths are resolved from the content root.
    /// Must be outside wwwroot (never served publicly).</summary>
    public string RootPath { get; set; } = "../../../storage";

    public long MaxUploadBytes { get; set; } = 50L * 1024 * 1024;

    public string[] AllowedExtensions { get; set; } = { ".csv", ".xlsx" };
}
