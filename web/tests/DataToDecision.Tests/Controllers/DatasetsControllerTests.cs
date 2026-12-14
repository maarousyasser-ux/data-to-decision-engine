using Microsoft.AspNetCore.Http;
using DataToDecision.Web.Services.Audit;
using DataToDecision.Web.Services.Import;
using DataToDecision.Web.Services.Jobs;
using System.Text;
using System.Text.Json;
using DataToDecision.Web.BackgroundJobs;
using DataToDecision.Web.Controllers;
using DataToDecision.Web.Data;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Options;
using DataToDecision.Web.Services.Datasets;
using DataToDecision.Web.Services.Engine;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace DataToDecision.Tests.Controllers;

public class DatasetsControllerTests : IDisposable
{
    private readonly TempStorage _storage = new();
    private readonly AppDbContext _db = TestHelpers.NewDb();
    private readonly RecordingJobQueue _jobs = new();
    private readonly DatasetService _service;

    public DatasetsControllerTests()
    {
        _db.Users.AddRange(
            new ApplicationUser { Id = "u1", UserName = "u1@d2d.local", Email = "u1@d2d.local", FirstName = "One", LastName = "User" },
            new ApplicationUser { Id = "u2", UserName = "u2@d2d.local", Email = "u2@d2d.local", FirstName = "Two", LastName = "User" });
        _db.SaveChanges();
        _service = new DatasetService(_db, _storage.Service, new FakeEngineClient(_storage.Service), new ProcessingJobService(_db, _jobs),
            Microsoft.Extensions.Options.Options.Create(new StorageOptions()), NullLogger<DatasetService>.Instance);
    }

    public void Dispose()
    {
        _db.Dispose();
        _storage.Dispose();
    }

    private DatasetsController Controller(System.Security.Claims.ClaimsPrincipal user, bool json = true) =>
        new DatasetsController(_service, new JobProgressTracker(), Microsoft.Extensions.Options.Options.Create(new StorageOptions()),
                _db, new ImportService(_storage.Service), new ProcessingJobService(_db, _jobs),
                new AuditService(_db, new HttpContextAccessor()), NullLogger<DatasetsController>.Instance)
            .WithContext(user, json);

    private static string? Error(IActionResult result) =>
        JsonSerializer.SerializeToElement(Assert.IsType<BadRequestObjectResult>(result).Value).GetProperty("error").GetString();

    [Fact]
    public async Task Upload_of_a_valid_csv_stores_the_raw_file_creates_the_dataset_and_waits_for_the_import_to_be_validated()
    {
        var result = await Controller(TestHelpers.Analyste()).Upload(TestHelpers.CsvFile(), CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var body = JsonSerializer.SerializeToElement(ok.Value);
        var id = body.GetProperty("id").GetInt32();
        Assert.EndsWith($"/Preview/{id}", body.GetProperty("redirectUrl").GetString());

        var dataset = Assert.Single(_db.Datasets);
        Assert.Equal("sales.csv", dataset.Name);
        Assert.Equal("u1", dataset.UserId);
        Assert.Equal(DatasetStatuses.AwaitingImport, dataset.Status);
        Assert.StartsWith("raw/", dataset.RawFilePath);
        Assert.True(_storage.Service.Exists(dataset.RawFilePath));
        Assert.Empty(_jobs.Jobs);
    }

    [Theory]
    [InlineData("report.pdf", "application/pdf", "not supported")]
    [InlineData("data.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "not a valid Excel")]
    [InlineData("data.csv", "image/png", "does not match")]
    public async Task Upload_rejects_invalid_files(string name, string mime, string expected)
    {
        var file = TestHelpers.FormFile(name, Encoding.UTF8.GetBytes("a,b\n1,2"), mime);

        var result = await Controller(TestHelpers.Analyste()).Upload(file, CancellationToken.None);

        Assert.Contains(expected, Error(result));
        Assert.Empty(_db.Datasets);
        Assert.Empty(_jobs.Jobs);
    }

    [Fact]
    public async Task Upload_rejects_a_binary_file_renamed_to_csv()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0 };

        var result = await Controller(TestHelpers.Analyste()).Upload(TestHelpers.FormFile("photo.csv", png, "text/csv"), CancellationToken.None);

        Assert.Contains("not a text CSV", Error(result));
    }

    [Fact]
    public async Task Upload_rejects_files_over_the_size_limit()
    {
        var file = TestHelpers.FormFile("big.csv", new byte[10], "text/csv");
        var service = new DatasetService(_db, _storage.Service, new FakeEngineClient(_storage.Service), new ProcessingJobService(_db, _jobs),
            Microsoft.Extensions.Options.Options.Create(new StorageOptions { MaxUploadBytes = 5 }), NullLogger<DatasetService>.Instance);

        Assert.Contains("maximum size", await service.ValidateUploadAsync(file));
    }

    [Fact]
    public async Task An_analyste_only_sees_their_own_datasets()
    {
        await Controller(TestHelpers.Analyste("u1")).Upload(TestHelpers.CsvFile("mine.csv"), CancellationToken.None);
        await Controller(TestHelpers.Analyste("u2")).Upload(TestHelpers.CsvFile("other.csv"), CancellationToken.None);
        var otherId = _db.Datasets.Single(d => d.UserId == "u2").Id;

        var view = Assert.IsType<ViewResult>(await Controller(TestHelpers.Analyste("u1"), json: false).Index(CancellationToken.None));
        var model = Assert.IsType<DatasetListViewModel>(view.Model);
        Assert.Equal("mine.csv", Assert.Single(model.Datasets).Name);

        Assert.IsType<NotFoundObjectResult>(await Controller(TestHelpers.Analyste("u1")).Status(otherId, CancellationToken.None));
        Assert.IsType<NotFoundResult>(await Controller(TestHelpers.Analyste("u1")).Delete(otherId, CancellationToken.None));
        Assert.Equal(2, _db.Datasets.Count());
    }

    [Fact]
    public async Task A_decideur_only_sees_shared_datasets_and_needs_the_export_permission()
    {
        await Controller(TestHelpers.Analyste("u1")).Upload(TestHelpers.CsvFile(), CancellationToken.None);
        var id = _db.Datasets.Single().Id;

        var admin = Assert.IsType<DatasetListViewModel>(Assert.IsType<ViewResult>(
            await Controller(TestHelpers.User("u2", AppRoles.Admin), json: false).Index(CancellationToken.None)).Model);
        Assert.Single(admin.Datasets);
        Assert.True(admin.ShowOwner);

        var decideur = TestHelpers.User("u2", AppRoles.Decideur);
        Assert.Null(await _service.GetAsync(id, decideur, DatasetAccess.Read));

        var access = new UserDatasetAccess { UserId = "u2", DatasetId = id };
        _db.UserDatasetAccesses.Add(access);
        await _db.SaveChangesAsync();

        Assert.NotNull(await _service.GetAsync(id, decideur, DatasetAccess.Read));
        Assert.Null(await _service.GetAsync(id, decideur, DatasetAccess.Export));
        Assert.Null(await _service.GetAsync(id, decideur, DatasetAccess.Edit));

        access.Permission = AccessPermissions.Export;
        await _db.SaveChangesAsync();
        Assert.NotNull(await _service.GetAsync(id, decideur, DatasetAccess.Export));
    }

    [Fact]
    public async Task A_dataset_cannot_have_two_active_jobs()
    {
        await Controller(TestHelpers.Analyste()).Upload(TestHelpers.CsvFile(), CancellationToken.None);
        var id = _db.Datasets.Single().Id;
        var service = new ProcessingJobService(_db, _jobs);

        Assert.True(await service.TryStartAsync(id, JobKind.Profiling));
        Assert.False(await service.TryStartAsync(id, JobKind.Cleaning));
        Assert.Equal(id, Assert.Single(_jobs.Jobs).DatasetId);
    }

    [Fact]
    public async Task Delete_removes_the_dataset_and_its_files()
    {
        await Controller(TestHelpers.Analyste()).Upload(TestHelpers.CsvFile(), CancellationToken.None);
        var dataset = _db.Datasets.Single();
        dataset.Status = DatasetStatuses.Cleaned;
        dataset.CleanedFilePath = _storage.Service.NewCleanedRef();
        await using (var w = _storage.Service.OpenWrite(dataset.CleanedFilePath)) w.WriteByte(1);
        _db.SaveChanges();
        var files = new[] { dataset.RawFilePath, dataset.CleanedFilePath };

        var result = await Controller(TestHelpers.Analyste(), json: false).Delete(dataset.Id, CancellationToken.None);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Empty(_db.Datasets);
        Assert.All(files, f => Assert.False(_storage.Service.Exists(f)));
    }

    [Fact]
    public async Task A_dataset_being_processed_cannot_be_deleted()
    {
        await Controller(TestHelpers.Analyste()).Upload(TestHelpers.CsvFile(), CancellationToken.None);
        var dataset = _db.Datasets.Single();
        dataset.Status = DatasetStatuses.Profiling;
        _db.SaveChanges();

        await Controller(TestHelpers.Analyste(), json: false).Delete(dataset.Id, CancellationToken.None);

        Assert.Single(_db.Datasets);
    }
}
