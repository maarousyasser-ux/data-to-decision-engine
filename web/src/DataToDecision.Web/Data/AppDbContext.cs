using DataToDecision.Web.Models.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.Data;

public class AppDbContext : IdentityDbContext<ApplicationUser>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Dataset> Datasets => Set<Dataset>();
    public DbSet<ProfileSummary> ProfileSummaries => Set<ProfileSummary>();
    public DbSet<ColumnProfile> ColumnProfiles => Set<ColumnProfile>();
    public DbSet<CleaningStep> CleaningSteps => Set<CleaningStep>();
    public DbSet<ColumnMapping> ColumnMappings => Set<ColumnMapping>();
    public DbSet<KpiSnapshot> KpiSnapshots => Set<KpiSnapshot>();
    public DbSet<Insight> Insights => Set<Insight>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<RuleSetting> RuleSettings => Set<RuleSetting>();

    public DbSet<ProcessingJob> ProcessingJobs => Set<ProcessingJob>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<UserDatasetAccess> UserDatasetAccesses => Set<UserDatasetAccess>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        builder.Entity<ApplicationUser>(e =>
        {
            e.Property(u => u.FirstName).HasMaxLength(50).IsRequired();
            e.Property(u => u.LastName).HasMaxLength(50).IsRequired();
        });

        builder.Entity<RuleSetting>(e =>
        {
            e.HasIndex(r => r.RuleKey).IsUnique();
            e.Property(r => r.RuleKey).HasMaxLength(50).IsRequired();
            e.Property(r => r.Label).HasMaxLength(100);
            e.Property(r => r.Description).HasMaxLength(300);
            e.Property(r => r.Unit).HasMaxLength(20);
            e.Property(r => r.Severity).HasMaxLength(10);
            e.Property(r => r.Threshold).HasPrecision(18, 4);
        });

        // Dates are stored in UTC; the database may return them without kind, the views call ToLocalTime().
        var utc = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
            v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        foreach (var property in builder.Model.GetEntityTypes().SelectMany(t => t.GetProperties()).Where(p => p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?)))
        {
            property.SetValueConverter(utc);
        }
    }
}
