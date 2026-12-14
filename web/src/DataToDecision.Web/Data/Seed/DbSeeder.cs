using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.Data.Seed;

/// <summary>Applies migrations and inserts the starting data: roles, the 5 insight rules (CDC module 7),
/// the administrator account and — in Development only — demo accounts.</summary>
public static class DbSeeder
{
    public static readonly RuleSetting[] DefaultRules =
    {
        new() { RuleKey = "returns_rising", Label = "Return rate rising", Description = "Return rate increases N months in a row.", Threshold = 3, Unit = "months", Severity = "High" },
        new() { RuleKey = "price_spikes", Label = "Price spikes", Description = "Transactions above Q3 + k × IQR.", Threshold = 1.5m, Unit = "× IQR", Severity = "High" },
        new() { RuleKey = "revenue_concentration", Label = "Revenue concentration", Description = "One category exceeds this share of the revenue.", Threshold = 35, Unit = "%", Severity = "Medium" },
        new() { RuleKey = "basket_decline", Label = "Average basket decline", Description = "Year-on-year drop of the average basket larger than this.", Threshold = 0, Unit = "%", Severity = "Medium" },
        new() { RuleKey = "seasonal_peak", Label = "Seasonal peak", Description = "A month exceeds this multiple of the monthly average.", Threshold = 1.5m, Unit = "×", Severity = "Info" },
    };

    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration, bool isDevelopment)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DbSeeder));

        if (db.Database.IsRelational())
        {
            await db.Database.MigrateAsync();
        }
        else
        {
            await db.Database.EnsureCreatedAsync();
        }

        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in AppRoles.All)
        {
            if (!await roles.RoleExistsAsync(role))
            {
                await roles.CreateAsync(new IdentityRole(role));
            }
        }

        foreach (var rule in DefaultRules)
        {
            if (!await db.RuleSettings.AnyAsync(r => r.RuleKey == rule.RuleKey))
            {
                db.RuleSettings.Add(new RuleSetting
                {
                    RuleKey = rule.RuleKey, Label = rule.Label, Description = rule.Description,
                    Threshold = rule.Threshold, Unit = rule.Unit, Severity = rule.Severity, IsEnabled = true,
                });
            }
        }
        await db.SaveChangesAsync();

        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var adminEmail = configuration["Seed:AdminEmail"];
        var adminPassword = configuration["Seed:AdminPassword"];
        if (!string.IsNullOrEmpty(adminEmail) && !string.IsNullOrEmpty(adminPassword))
        {
            await EnsureUserAsync(users, adminEmail, adminPassword, "Admin", "Principal", AppRoles.Admin, logger);
        }
        else
        {
            logger.LogWarning("Seed:AdminEmail / Seed:AdminPassword not set: no administrator account created.");
        }

        if (isDevelopment)
        {
            const string demoPassword = "Demo-Password-2026";
            await EnsureUserAsync(users, "analyste@d2d.local", demoPassword, "Analyste", "Demo", AppRoles.Analyste, logger);
            await EnsureUserAsync(users, "analyste2@d2d.local", demoPassword, "Second", "Analyste", AppRoles.Analyste, logger);
            await EnsureUserAsync(users, "decideur@d2d.local", demoPassword, "Décideur", "Demo", AppRoles.Decideur, logger);
        }
    }

    private static async Task EnsureUserAsync(UserManager<ApplicationUser> users, string email, string password, string firstName, string lastName, string role, ILogger logger)
    {
        if (await users.FindByEmailAsync(email) is not null) return;
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, FirstName = firstName, LastName = lastName };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            logger.LogError("Could not create {Email}: {Errors}", email, string.Join("; ", result.Errors.Select(e => e.Description)));
            return;
        }
        await users.AddToRoleAsync(user, role);
        logger.LogInformation("Seeded user {Email} ({Role})", email, role);
    }
}
