using DataToDecision.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DataToDecision.Web.Data.Configurations;

/// <summary>Dataset and the entities it owns. Deleting a dataset deletes all its children (cascade).</summary>
public class DatasetConfiguration : IEntityTypeConfiguration<Dataset>
{
    public void Configure(EntityTypeBuilder<Dataset> e)
    {
        e.Property(d => d.Name).HasMaxLength(255).IsRequired();
        e.Property(d => d.RawFilePath).HasMaxLength(260).IsRequired();
        e.Property(d => d.CleanedFilePath).HasMaxLength(260);
        e.Property(d => d.Status).HasMaxLength(20).IsRequired();
        e.Property(d => d.ErrorMessage).HasMaxLength(500);
        e.Property(d => d.ColumnSignature).HasMaxLength(2000);
        e.HasIndex(d => new { d.UserId, d.UploadedAt });

        e.HasOne(d => d.User).WithMany(u => u.Datasets).HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(d => d.ProfileSummary).WithOne(p => p.Dataset).HasForeignKey<ProfileSummary>(p => p.DatasetId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(d => d.ColumnProfiles).WithOne(c => c.Dataset).HasForeignKey(c => c.DatasetId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(d => d.CleaningSteps).WithOne(c => c.Dataset).HasForeignKey(c => c.DatasetId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(d => d.ColumnMappings).WithOne(c => c.Dataset).HasForeignKey(c => c.DatasetId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(d => d.KpiSnapshots).WithOne(k => k.Dataset).HasForeignKey(k => k.DatasetId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(d => d.Insights).WithOne(i => i.Dataset).HasForeignKey(i => i.DatasetId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(d => d.Reports).WithOne(r => r.Dataset).HasForeignKey(r => r.DatasetId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ProfileSummaryConfiguration : IEntityTypeConfiguration<ProfileSummary>
{
    public void Configure(EntityTypeBuilder<ProfileSummary> e)
    {
        e.Property(p => p.MissingPct).HasPrecision(7, 3);
    }
}

public class ColumnProfileConfiguration : IEntityTypeConfiguration<ColumnProfile>
{
    public void Configure(EntityTypeBuilder<ColumnProfile> e)
    {
        e.Property(c => c.ColumnName).HasMaxLength(200).IsRequired();
        e.Property(c => c.DetectedType).HasMaxLength(20);
        e.Property(c => c.IssueType).HasMaxLength(20);
        e.Property(c => c.IssueDetail).HasMaxLength(300);
        e.Property(c => c.SuggestedFix).HasMaxLength(200);
        e.Property(c => c.SuggestedStrategy).HasMaxLength(50);
        e.Property(c => c.MissingPct).HasPrecision(7, 3);
        e.HasIndex(c => new { c.DatasetId, c.Position });
    }
}

public class CleaningStepConfiguration : IEntityTypeConfiguration<CleaningStep>
{
    public void Configure(EntityTypeBuilder<CleaningStep> e)
    {
        e.Property(c => c.ColumnName).HasMaxLength(200);
        e.Property(c => c.Action).HasMaxLength(50).IsRequired();
        e.Property(c => c.Parameters).HasMaxLength(1000);
        e.HasIndex(c => new { c.DatasetId, c.Order }).IsUnique();
    }
}

public class ColumnMappingConfiguration : IEntityTypeConfiguration<ColumnMapping>
{
    public void Configure(EntityTypeBuilder<ColumnMapping> e)
    {
        e.Property(c => c.ColumnName).HasMaxLength(200).IsRequired();
        e.Property(c => c.Role).HasMaxLength(20).IsRequired();
        e.HasIndex(c => new { c.DatasetId, c.ColumnName }).IsUnique();
    }
}

public class KpiSnapshotConfiguration : IEntityTypeConfiguration<KpiSnapshot>
{
    public void Configure(EntityTypeBuilder<KpiSnapshot> e)
    {
        e.Property(k => k.Period).HasMaxLength(20);
        e.Property(k => k.Revenue).HasPrecision(18, 2);
        e.Property(k => k.AvgBasket).HasPrecision(18, 2);
        e.Property(k => k.ReturnRate).HasPrecision(7, 3);
    }
}

public class InsightConfiguration : IEntityTypeConfiguration<Insight>
{
    public void Configure(EntityTypeBuilder<Insight> e)
    {
        e.Property(i => i.RuleKey).HasMaxLength(50);
        e.Property(i => i.Title).HasMaxLength(200).IsRequired();
        e.Property(i => i.Severity).HasMaxLength(10);
        e.Property(i => i.Evidence).HasMaxLength(1000);
        e.Property(i => i.Recommendation).HasMaxLength(1000);
        e.Property(i => i.Status).HasMaxLength(10);
    }
}

public class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    public void Configure(EntityTypeBuilder<Report> e)
    {
        e.Property(r => r.Format).HasMaxLength(10);
        e.Property(r => r.FilePath).HasMaxLength(260).IsRequired();
        // SQL Server refuses two cascade paths to Report (User→Dataset→Report and User→Report).
        e.HasOne(r => r.GeneratedBy).WithMany().HasForeignKey(r => r.GeneratedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}
