using System.Threading.RateLimiting;
using DataToDecision.Web.Infrastructure;
using DataToDecision.Web.Services.Audit;
using DataToDecision.Web.Services.Email;
using DataToDecision.Web.Services.Import;
using DataToDecision.Web.Services.Jobs;
using Microsoft.AspNetCore.RateLimiting;
using DataToDecision.Web.BackgroundJobs;
using DataToDecision.Web.Data;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Options;
using DataToDecision.Web.Services.Datasets;
using DataToDecision.Web.Services.Engine;
using DataToDecision.Web.Services.Reports;
using DataToDecision.Web.Services.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DataToDecision.Web.Extensions;

public static class ServiceCollectionExtensions
{
    public const string CanEditPolicy = "CanEdit";
    public const string AdminPolicy = "AdminOnly";
    public const string AuthRateLimit = "auth";

    public static IServiceCollection AddDataToDecision(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<StorageOptions>().Bind(configuration.GetSection(StorageOptions.SectionName))
            // The configuration binder appends array items to the defaults: normalize the list.
            .PostConfigure(o => o.AllowedExtensions = o.AllowedExtensions.Select(e => e.Trim().ToLowerInvariant()).Distinct().ToArray())
            .Validate(o => o.AllowedExtensions.Length > 0 && o.MaxUploadBytes > 0, "Storage options are invalid.")
            .ValidateOnStart();
        services.AddOptions<EngineOptions>().Bind(configuration.GetSection(EngineOptions.SectionName))
            .Validate(o => o.IsFake || Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out _), "Engine:BaseUrl must be an absolute URL.")
            .ValidateOnStart();

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("Default")));

        services.AddIdentity<ApplicationUser, IdentityRole>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Password.RequiredUniqueChars = 5;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireDigit = false;
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager<ActiveSignInManager>()
            .AddPasswordValidator<CommonPasswordValidator>()
            .AddDefaultTokenProviders();

        // Confirmation and reset links are short-lived (RF-05A, RF-06A).
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(2));

        // Attempt throttling per address on the anonymous account forms (RF-09A).
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(AuthRateLimit, context => HttpMethods.IsPost(context.Request.Method)
                ? RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = configuration.GetValue("Security:AuthPostsPerMinute", 20),
                        Window = TimeSpan.FromMinutes(1),
                    })
                : RateLimitPartition.GetNoLimiter("get"));
        });

        // A role change or a disabled account takes effect within a minute (security stamp check).
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/Account/Login";
            options.LogoutPath = "/Account/Logout";
            options.AccessDeniedPath = "/Account/AccessDenied";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.SlidingExpiration = true;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            // fetch()/XHR calls get a status code instead of an HTML redirect to the login page.
            options.Events.OnRedirectToLogin = ctx => RedirectOrStatus(ctx, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = ctx => RedirectOrStatus(ctx, StatusCodes.Status403Forbidden);
        });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(CanEditPolicy, p => p.RequireRole(AppRoles.Admin, AppRoles.Analyste));
            options.AddPolicy(AdminPolicy, p => p.RequireRole(AppRoles.Admin));
        });

        services.AddControllersWithViews(options =>
        {
            // Every page requires a signed-in user unless marked [AllowAnonymous].
            options.Filters.Add(new AuthorizeFilter(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
            // Every POST/PUT/DELETE requires the antiforgery token (forms + RequestVerificationToken header).
            options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
        });

        services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o =>
            o.MultipartBodyLengthLimit = configuration.GetValue<long?>("Storage:MaxUploadBytes") is { } max ? max + 1024 * 1024 : 51L * 1024 * 1024);

        // In a container, keys must survive restarts or every user is signed out (and antiforgery tokens break).
        var keysPath = configuration["DataProtection:KeysPath"];
        if (!string.IsNullOrEmpty(keysPath))
        {
            services.AddDataProtection()
                .SetApplicationName("DataToDecision")
                .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }

        services.AddSingleton<IFileStorageService, FileStorageService>();
        services.AddScoped<IDatasetService, DatasetService>();
        services.AddScoped<IReportService, ReportService>();

        services.AddSingleton<IBackgroundJobQueue, BackgroundJobQueue>();
        services.AddSingleton<JobProgressTracker>();
        services.AddScoped<IProcessingJobService, ProcessingJobService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IImportService, ImportService>();
        services.AddSingleton<IAppEmailSender, EmailSender>();
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.AddHttpContextAccessor();
        services.AddScoped<AnalysisJob>();
        services.AddTransient<CorrelationHandler>();
        services.AddScoped<ProfilingJob>();
        services.AddScoped<CleaningJob>();
        services.AddHostedService<BackgroundJobRunner>();

        var engine = configuration.GetSection(EngineOptions.SectionName).Get<EngineOptions>() ?? new EngineOptions();
        if (engine.IsFake)
        {
            services.AddScoped<IPythonEngineClient, FakeEngineClient>();
        }
        else
        {
            services.AddHttpClient<IPythonEngineClient, PythonEngineClient>((sp, http) =>
            {
                var o = sp.GetRequiredService<IOptions<EngineOptions>>().Value;
                http.BaseAddress = new Uri(o.BaseUrl.TrimEnd('/') + "/");
                http.Timeout = TimeSpan.FromSeconds(o.TimeoutSeconds);
                if (!string.IsNullOrEmpty(o.ApiKey))
                {
                    http.DefaultRequestHeaders.Add("X-API-Key", o.ApiKey);
                }
            })
            .AddHttpMessageHandler<CorrelationHandler>();
        }

        return services;
    }

    private static Task RedirectOrStatus(Microsoft.AspNetCore.Authentication.RedirectContext<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions> ctx, int status)
    {
        var request = ctx.Request;
        var wantsJson = request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase)
                        || request.Headers.XRequestedWith == "XMLHttpRequest";
        if (wantsJson)
        {
            ctx.Response.StatusCode = status;
        }
        else
        {
            ctx.Response.Redirect(ctx.RedirectUri);
        }
        return Task.CompletedTask;
    }
}
