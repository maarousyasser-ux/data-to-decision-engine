namespace DataToDecision.Web.Services.Storage;

/// <summary>Shared storage (raw/, cleaned/, reports/, temp/). Files are identified by a relative
/// reference such as "raw/3f2a….csv"; user input is never used to build a path.</summary>
public interface IFileStorageService
{
    /// <summary>Saves an uploaded file under raw/ with a GUID name and marks it read-only. Returns its reference.</summary>
    Task<string> SaveRawAsync(Stream content, string extension, CancellationToken ct = default);

    /// <summary>New reference for the cleaned file of a dataset (always CSV).</summary>
    string NewCleanedRef();

    /// <summary>New reference for a generated report / export.</summary>
    string NewReportRef(string extension);

    /// <summary>Absolute path of a reference. Throws if the reference escapes the storage root.</summary>
    string ResolvePath(string fileRef);

    bool Exists(string fileRef);
    long GetSize(string fileRef);
    Stream OpenRead(string fileRef);
    Stream OpenWrite(string fileRef);

    /// <summary>Deletes a file (raw files included, when the dataset is deleted). No error if missing.</summary>
    void Delete(string fileRef);
}
