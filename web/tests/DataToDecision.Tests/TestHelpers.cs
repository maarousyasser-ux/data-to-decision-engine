using System.Security.Claims;
using System.Text;
using DataToDecision.Web.BackgroundJobs;
using DataToDecision.Web.Data;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Services.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Tests;

internal static class TestHelpers
{
    public static AppDbContext NewDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public static string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "d2d-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static ClaimsPrincipal User(string id, string role) =>
        new(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, id),
            new Claim(ClaimTypes.Name, id + "@d2d.local"),
            new Claim(ClaimTypes.Role, role),
        }, "Test"));

    public static ClaimsPrincipal Analyste(string id = "u1") => User(id, AppRoles.Analyste);

    public static IFormFile FormFile(string name, byte[] content, string contentType)
    {
        var stream = new MemoryStream(content);
        return new FormFile(stream, 0, content.Length, "file", name)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType,
        };
    }

    public static IFormFile CsvFile(string name = "sales.csv") =>
        FormFile(name, Encoding.UTF8.GetBytes("Date,Amount\n2026-01-01,10\n2026-01-02,20\n"), "text/csv");

    /// <summary>Gives a controller a user, an HTTP context, TempData and a URL helper.</summary>
    public static T WithContext<T>(this T controller, ClaimsPrincipal user, bool acceptJson = false) where T : Controller
    {
        var http = new DefaultHttpContext { User = user };
        if (acceptJson) http.Request.Headers.Accept = "application/json";
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, new NullTempDataProvider());
        controller.Url = new StubUrlHelper(controller.ControllerContext);
        return controller;
    }

    private sealed class NullTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private sealed class StubUrlHelper(ActionContext context) : IUrlHelper
    {
        public ActionContext ActionContext { get; } = context;
        public string? Action(UrlActionContext a) =>
            $"/{a.Controller}/{a.Action}" + (a.Values?.GetType().GetProperty("id")?.GetValue(a.Values) is { } id ? $"/{id}" : "");
        public string? Content(string? contentPath) => contentPath;
        public bool IsLocalUrl(string? url) => url?.StartsWith('/') == true;
        public string? Link(string? routeName, object? values) => null;
        public string? RouteUrl(UrlRouteContext routeContext) => null;
    }
}

/// <summary>Queue that records the jobs instead of running them.</summary>
internal sealed class RecordingJobQueue : IBackgroundJobQueue
{
    public List<JobRequest> Jobs { get; } = new();

    public ValueTask EnqueueAsync(JobRequest job, CancellationToken ct = default)
    {
        Jobs.Add(job);
        return ValueTask.CompletedTask;
    }

    public async IAsyncEnumerable<JobRequest> DequeueAllAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await Task.CompletedTask;
        yield break;
    }
}

internal sealed class TempStorage : IDisposable
{
    public TempStorage()
    {
        Root = TestHelpers.NewTempDir();
        Service = new FileStorageService(Root);
    }

    public string Root { get; }
    public FileStorageService Service { get; }

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
        Directory.Delete(Root, true);
    }
}
