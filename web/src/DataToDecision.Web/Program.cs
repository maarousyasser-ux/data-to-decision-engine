using System.Globalization;
using DataToDecision.Web.Data.Seed;
using DataToDecision.Web.Extensions;
using Microsoft.AspNetCore.Localization;

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDataToDecision(builder.Configuration);

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");

if (app.Configuration.GetValue("UseHttpsRedirection", true))
{
    app.UseHttpsRedirection();
}

// The interface is in English: numbers and dates are formatted the same way for everyone (DECISIONS D9).
var culture = new CultureInfo("en-US");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(culture),
    SupportedCultures = new[] { culture },
    SupportedUICultures = new[] { culture },
});

app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// /Profiling/{datasetId}, /Cleaning/{datasetId}, ... (CDC 7.6)
foreach (var (controller, action) in new[] { ("Profiling", "Report"), ("Cleaning", "Workspace"), ("Mapping", "Index"), ("Dashboard", "Index"), ("Insights", "Index") })
{
    app.MapControllerRoute(controller.ToLowerInvariant(), controller + "/{id:int}", new { controller, action });
}

app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}");

if (app.Configuration.GetValue("Seed:Enabled", true))
{
    await DbSeeder.SeedAsync(app.Services, app.Configuration, app.Environment.IsDevelopment());
}

app.Run();

/// <summary>Entry point visible to integration tests (WebApplicationFactory).</summary>
public partial class Program;
