using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using DataToDecision.Web.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using DataToDecision.Web.Services.Engine;

namespace DataToDecision.Tests;

/// <summary>The whole journey of CDC §9.1 through the real MVC pipeline, with a test engine adapter.</summary>
public class EndToEndTests : IClassFixture<EndToEndTests.App>
{
    public class App : WebApplicationFactory<Program>
    {
        public string Storage { get; } = TestHelpers.NewTempDir();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Storage:RootPath", Storage);
            builder.UseSetting("Engine:Mode", "Http");
            builder.UseSetting("Engine:BaseUrl", "http://127.0.0.1:1");
            builder.UseSetting("UseHttpsRedirection", "false");
            builder.UseSetting("Security:AuthPostsPerMinute", "1000");
            var database = Guid.NewGuid().ToString();
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(database));
                services.RemoveAll<IPythonEngineClient>();
                services.AddScoped<IPythonEngineClient, TestEngineClient>();
            });
        }
    }

    private const string Password = "Demo-Password-2026";
    private const string Png = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
    private readonly App _app;

    public EndToEndTests(App app) => _app = app;

    private HttpClient Client() => _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async Task<string> GetAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        var html = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET {url} -> {(int)response.StatusCode} {response.Headers.Location}");
        return html;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string formPage, string url,
        params (string Key, string Value)[] fields)
    {
        var token = Regex.Match(await GetAsync(client, formPage), "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        var data = fields.Append(("__RequestVerificationToken", token))
            .Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2));
        return await client.PostAsync(url, new FormUrlEncodedContent(data));
    }

    private async Task<HttpClient> SignInAsync(string email)
    {
        var client = Client();
        var response = await PostAsync(client, "/Account/Login", "/Account/Login", ("Email", email), ("Password", Password));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return client;
    }

    private static async Task WaitAsync(HttpClient client, int id, string expected)
    {
        var last = "";
        for (var i = 0; i < 100; i++)
        {
            last = await client.GetStringAsync($"/Datasets/Status/{id}");
            if (last.Contains($"\"status\":\"{expected}\"")) return;
            await Task.Delay(100);
        }

        Assert.Fail($"Dataset {id} never became {expected}: {last}");
    }

    [Fact]
    public async Task Register_verify_then_sign_in()
    {
        var client = Client();
        var response = await PostAsync(client, "/Account/Register", "/Account/Register",
            ("FirstName", "Sara"), ("LastName", "Test"), ("Email", "sara@example.test"),
            ("Password", "une phrase assez longue"), ("ConfirmPassword", "une phrase assez longue"), ("AcceptTerms", "true"));
        var page = await response.Content.ReadAsStringAsync();
        var link = WebUtility.HtmlDecode(Regex.Match(page, "href=\"([^\"]*/Account/VerifyEmail[^\"]*)\"").Groups[1].Value);
        Assert.NotEmpty(link);

        var early = await PostAsync(client, "/Account/Login", "/Account/Login", ("Email", "sara@example.test"), ("Password", "une phrase assez longue"));
        Assert.Equal(HttpStatusCode.OK, early.StatusCode);

        Assert.Contains("Email verified", await GetAsync(client, new Uri(link).PathAndQuery));
        var login = await PostAsync(client, "/Account/Login", "/Account/Login", ("Email", "sara@example.test"), ("Password", "une phrase assez longue"));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        await GetAsync(client, "/Profile");

        var forgot = await PostAsync(Client(), "/Account/ForgotPassword", "/Account/ForgotPassword", ("Email", "nobody@example.test"));
        Assert.Equal(HttpStatusCode.Redirect, forgot.StatusCode);
    }

    [Fact]
    public async Task Import_clean_map_dashboard_report_share_and_administration()
    {
        var analyst = await SignInAsync("analyste@d2d.local");

        // Import: upload, preview, validate.
        var rows = new StringBuilder("order_id;order_date;category;amount\n");
        for (var i = 0; i < 40; i++) rows.Append($"O{i};2026-{i % 8 + 1:00}-05;{(i % 3 == 0 ? "Home" : "Books")};{100 + i}\n");
        rows.Append("O1;2026-02-05;Books;101\n");

        var token = Regex.Match(await GetAsync(analyst, "/Datasets"), "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(rows.ToString()));
        file.Headers.ContentType = new("text/csv");
        var upload = await analyst.PostAsync("/Datasets/Upload", new MultipartFormDataContent
        {
            { file, "file", "ventes.csv" },
            { new StringContent(token), "__RequestVerificationToken" },
        });
        Assert.Equal(HttpStatusCode.Redirect, upload.StatusCode);
        var id = int.Parse(Regex.Match(upload.Headers.Location!.ToString(), @"\d+$").Value);

        Assert.Contains("order_date", await GetAsync(analyst, $"/Datasets/Preview/{id}"));
        await PostAsync(analyst, $"/Datasets/Preview/{id}", $"/Datasets/Confirm/{id}",
            ("encoding", "utf-8"), ("delimiter", ";"), ("headerRow", "1"));
        await WaitAsync(analyst, id, "NeedsCleaning");
        Assert.Contains("distinct", await GetAsync(analyst, $"/Profiling/{id}"));

        // Cleaning.
        await PostAsync(analyst, $"/Cleaning/{id}", "/Cleaning/AddStep", ("DatasetId", $"{id}"), ("Action", "dedupe_keep_first"));
        await PostAsync(analyst, $"/Cleaning/{id}", $"/Cleaning/ApplyAll/{id}");
        await WaitAsync(analyst, id, "Cleaned");
        await GetAsync(analyst, $"/Cleaning/{id}");

        // Mapping and dashboard.
        await GetAsync(analyst, $"/Mapping/{id}");
        var mapped = await PostAsync(analyst, $"/Mapping/{id}", "/Mapping/Save", ("DatasetId", $"{id}"),
            ("Columns[0].ColumnName", "order_id"), ("Columns[0].Role", "OrderId"),
            ("Columns[1].ColumnName", "order_date"), ("Columns[1].Role", "Date"),
            ("Columns[2].ColumnName", "category"), ("Columns[2].Role", "Category"),
            ("Columns[3].ColumnName", "amount"), ("Columns[3].Role", "Amount"));
        Assert.Equal(HttpStatusCode.Redirect, mapped.StatusCode);
        var dashboard = await GetAsync(analyst, $"/Dashboard/{id}");
        Assert.Contains("Total revenue", dashboard);
        Assert.DoesNotContain("Outdated results", dashboard);
        Assert.Contains("Not evaluated", await GetAsync(analyst, $"/Insights/{id}"));

        // Report with a chart picture, then exports.
        foreach (var (format, charts) in new[] { ("PDF", Png), ("PDF", ""), ("CSV", ""), ("XLSX", "") })
        {
            var generated = await PostAsync(analyst, "/Reports", "/Reports/Generate",
                ("datasetId", $"{id}"), ("format", format), ("charts", charts));
            Assert.Equal(HttpStatusCode.Redirect, generated.StatusCode);
        }

        var reports = await GetAsync(analyst, $"/Reports?datasetId={id}");
        var downloads = Regex.Matches(reports, "/Reports/Download/(\\d+)").Select(m => m.Value).Distinct().ToList();
        Assert.Equal(4, downloads.Count);
        foreach (var url in downloads) Assert.Equal(HttpStatusCode.OK, (await analyst.GetAsync(url)).StatusCode);

        // Undo replays from the raw file and marks the results as outdated.
        var stepId = Regex.Match(await GetAsync(analyst, $"/Cleaning/{id}"), "name=\"stepId\" value=\"(\\d+)\"|stepId=(\\d+)");
        Assert.True(stepId.Success, "no undo button");
        await PostAsync(analyst, $"/Cleaning/{id}", "/Cleaning/Undo", ("datasetId", $"{id}"),
            ("stepId", stepId.Groups[1].Success ? stepId.Groups[1].Value : stepId.Groups[2].Value));
        await WaitAsync(analyst, id, "Cleaned");
        Assert.Contains("Outdated results", await GetAsync(analyst, $"/Dashboard/{id}"));
        Assert.Contains("old version", await GetAsync(analyst, $"/Reports?datasetId={id}"));

        // Ownership: another analyst and an unshared Décideur get nothing.
        var other = await SignInAsync("analyste2@d2d.local");
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/Datasets/Details/{id}")).StatusCode);
        var decideur = await SignInAsync("decideur@d2d.local");
        Assert.Equal(HttpStatusCode.NotFound, (await decideur.GetAsync($"/Dashboard/{id}")).StatusCode);

        var details = await GetAsync(analyst, $"/Datasets/Details/{id}");
        var decideurId = Regex.Match(details, "<option value=\"([0-9a-f-]{36})\"").Groups[1].Value;
        await PostAsync(analyst, $"/Datasets/Details/{id}", $"/Datasets/Share/{id}", ("userId", decideurId), ("allowExport", "false"));
        await GetAsync(decideur, $"/Dashboard/{id}");
        Assert.Equal(HttpStatusCode.NotFound, (await decideur.GetAsync(downloads[0])).StatusCode);

        // Sample dataset.
        var sample = await PostAsync(analyst, "/Datasets", "/Datasets/Sample");
        var sampleId = int.Parse(Regex.Match(sample.Headers.Location!.ToString(), @"\d+$").Value);
        await WaitAsync(analyst, sampleId, "NeedsCleaning");

        // Administration.
        var admin = await SignInAsync("admin@d2d.local");
        foreach (var url in new[] { "/Admin/Users?search=demo&role=Analyste", "/Admin/Rules", "/Admin/Jobs", "/Admin/Audit" })
        {
            await GetAsync(admin, url);
        }

        Assert.Contains("DatasetShared", await GetAsync(admin, "/Admin/Audit"));
        Assert.Equal(HttpStatusCode.Redirect, (await analyst.GetAsync("/Admin/Users")).StatusCode);
    }
}
