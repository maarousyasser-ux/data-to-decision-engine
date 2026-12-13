using System.Text;

namespace DataToDecision.Tests.Services;

public class FileStorageServiceTests : IDisposable
{
    private readonly TempStorage _storage = new();

    public void Dispose() => _storage.Dispose();

    [Fact]
    public async Task SaveRaw_stores_the_file_under_raw_with_a_guid_name_and_read_only()
    {
        var fileRef = await _storage.Service.SaveRawAsync(new MemoryStream(Encoding.UTF8.GetBytes("a,b\n1,2")), ".CSV");

        Assert.Matches("^raw/[0-9a-f]{32}\\.csv$", fileRef);
        var path = _storage.Service.ResolvePath(fileRef);
        Assert.True(File.Exists(path));
        Assert.Equal("a,b\n1,2", await File.ReadAllTextAsync(path));
        if (OperatingSystem.IsWindows())
        {
            Assert.True(File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly));
        }
    }

    [Fact]
    public async Task Raw_files_cannot_be_opened_for_writing()
    {
        var fileRef = await _storage.Service.SaveRawAsync(new MemoryStream(new byte[] { 1 }), ".csv");

        Assert.Throws<InvalidOperationException>(() => _storage.Service.OpenWrite(fileRef));
    }

    [Theory]
    [InlineData("../secret.txt")]
    [InlineData("raw/../../secret.txt")]
    [InlineData("raw/..")]
    [InlineData("wwwroot/x.csv")]
    [InlineData("raw/sub/x.csv")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("/etc/passwd")]
    [InlineData("")]
    public void ResolvePath_rejects_references_outside_the_storage_folders(string fileRef)
    {
        Assert.Throws<ArgumentException>(() => _storage.Service.ResolvePath(fileRef));
    }

    [Fact]
    public void ResolvePath_returns_a_path_inside_the_root()
    {
        var path = _storage.Service.ResolvePath("cleaned/abc.csv");

        Assert.StartsWith(Path.GetFullPath(_storage.Root), path);
        Assert.EndsWith(Path.Combine("cleaned", "abc.csv"), path);
    }

    [Fact]
    public async Task Delete_removes_read_only_files_and_ignores_missing_ones()
    {
        var fileRef = await _storage.Service.SaveRawAsync(new MemoryStream(new byte[] { 1 }), ".csv");

        _storage.Service.Delete(fileRef);
        _storage.Service.Delete(fileRef);

        Assert.False(_storage.Service.Exists(fileRef));
    }

    [Fact]
    public async Task SaveRaw_rejects_a_malicious_extension()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _storage.Service.SaveRawAsync(new MemoryStream(), "./../x"));
    }
}
