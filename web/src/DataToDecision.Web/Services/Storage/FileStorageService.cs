using DataToDecision.Web.Options;
using Microsoft.Extensions.Options;

namespace DataToDecision.Web.Services.Storage;

public class FileStorageService : IFileStorageService
{
    public const string RawFolder = "raw";
    public const string CleanedFolder = "cleaned";
    public const string ReportsFolder = "reports";
    public const string TempFolder = "temp";
    private static readonly string[] Folders = { RawFolder, CleanedFolder, ReportsFolder, TempFolder };

    private readonly string _root;

    public FileStorageService(IOptions<StorageOptions> options, IWebHostEnvironment env)
        : this(Path.IsPathRooted(options.Value.RootPath)
            ? options.Value.RootPath
            : Path.Combine(env.ContentRootPath, options.Value.RootPath))
    {
    }

    /// <summary>Used by tests.</summary>
    internal FileStorageService(string rootPath)
    {
        _root = Path.GetFullPath(rootPath);
        foreach (var folder in Folders)
        {
            Directory.CreateDirectory(Path.Combine(_root, folder));
        }
    }

    public string RootPath => _root;

    public async Task<string> SaveRawAsync(Stream content, string extension, CancellationToken ct = default)
    {
        var fileRef = $"{RawFolder}/{Guid.NewGuid():N}{NormalizeExtension(extension)}";
        var path = ResolvePath(fileRef);
        await using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await content.CopyToAsync(target, ct);
        }
        MakeReadOnly(path);
        return fileRef;
    }

    public string NewCleanedRef() => $"{CleanedFolder}/{Guid.NewGuid():N}.csv";

    public string NewReportRef(string extension) => $"{ReportsFolder}/{Guid.NewGuid():N}{NormalizeExtension(extension)}";

    public string ResolvePath(string fileRef)
    {
        if (string.IsNullOrWhiteSpace(fileRef) || Path.IsPathRooted(fileRef))
        {
            throw new ArgumentException("Invalid file reference.", nameof(fileRef));
        }
        var parts = fileRef.Replace('\\', '/').Split('/');
        if (parts.Length != 2 || !Folders.Contains(parts[0]) || parts[1].Length == 0 || parts[1].Contains(".."))
        {
            throw new ArgumentException("Invalid file reference.", nameof(fileRef));
        }
        var full = Path.GetFullPath(Path.Combine(_root, parts[0], parts[1]));
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("Invalid file reference.", nameof(fileRef));
        }
        return full;
    }

    public bool Exists(string fileRef) => File.Exists(ResolvePath(fileRef));

    public long GetSize(string fileRef) => new FileInfo(ResolvePath(fileRef)).Length;

    public Stream OpenRead(string fileRef) =>
        new FileStream(ResolvePath(fileRef), FileMode.Open, FileAccess.Read, FileShare.Read);

    public Stream OpenWrite(string fileRef)
    {
        if (fileRef.StartsWith(RawFolder + "/", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Raw files are read-only.");
        }
        return new FileStream(ResolvePath(fileRef), FileMode.Create, FileAccess.Write, FileShare.None);
    }

    public void Delete(string fileRef)
    {
        var path = ResolvePath(fileRef);
        if (!File.Exists(path)) return;
        File.SetAttributes(path, FileAttributes.Normal);
        File.Delete(path);
    }

    private static string NormalizeExtension(string extension)
    {
        var ext = extension.StartsWith('.') ? extension : "." + extension;
        ext = ext.ToLowerInvariant();
        if (ext.Length > 6 || !ext.Skip(1).All(char.IsLetterOrDigit))
        {
            throw new ArgumentException("Invalid extension.", nameof(extension));
        }
        return ext;
    }

    private static void MakeReadOnly(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
        }
        else
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
    }
}
