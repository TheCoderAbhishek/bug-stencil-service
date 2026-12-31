using BugStencil.Domain.Projects;
using BugStencil.Domain.Reports;
using BugStencil.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BugStencil.Infrastructure.Persistence.Configurations;

internal sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        // Identity's own email index is not unique. This one closes the race between two sign-ups.
        builder.HasIndex(u => u.NormalizedEmail).HasDatabaseName("EmailIndex")
            .IsUnique().HasFilter("[NormalizedEmail] IS NOT NULL");
    }
}

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable("Projects");
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(Project.NameMaxLength);
        builder.Property(p => p.LinkHash).HasColumnType("binary(32)");
        builder.Ignore(p => p.LinkEnabled);

        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(p => p.OwnerId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.LinkHash).IsUnique().HasFilter("[LinkHash] IS NOT NULL");
        builder.HasIndex(p => new { p.OwnerId, p.CreatedUtc });
    }
}

internal sealed class BugReportConfiguration : IEntityTypeConfiguration<BugReport>
{
    public void Configure(EntityTypeBuilder<BugReport> builder)
    {
        builder.ToTable("BugReports", table =>
        {
            table.HasCheckConstraint("CK_BugReports_Score", "[Score] <= 100");
            table.HasCheckConstraint("CK_BugReports_StepsJson", "ISJSON([StepsJson]) = 1");
            table.HasCheckConstraint("CK_BugReports_Severity", OneOf<Severity>("Severity"));
            table.HasCheckConstraint("CK_BugReports_Frequency", OneOf<Frequency>("Frequency"));
            table.HasCheckConstraint("CK_BugReports_Status", OneOf<ReportStatus>("Status"));
        });

        builder.Property(r => r.Id).UseIdentityColumn();
        builder.Property(r => r.Title).HasMaxLength(ReportLimits.TitleMax);
        builder.Property(r => r.Description).HasMaxLength(ReportLimits.DescriptionMax);
        builder.Property(r => r.PageUrl).HasMaxLength(ReportLimits.PageUrlMax);
        builder.PrimitiveCollection(r => r.Steps).HasColumnName("StepsJson").HasColumnType("nvarchar(max)");
        builder.Property(r => r.Expected).HasMaxLength(ReportLimits.ExpectedMax);
        builder.Property(r => r.Actual).HasMaxLength(ReportLimits.ActualMax);
        builder.Property(r => r.Severity).HasConversion<string>().HasMaxLength(10);
        builder.Property(r => r.Frequency).HasConversion<string>().HasMaxLength(10);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(12);
        builder.Property(r => r.Browser).HasMaxLength(ReportLimits.DeviceTextMax);
        builder.Property(r => r.Platform).HasMaxLength(ReportLimits.DeviceTextMax);
        builder.Property(r => r.Confirmed).HasDefaultValue(false);
        builder.Property(r => r.Version).IsRowVersion();
        builder.Ignore(r => r.Reference);

        builder.HasOne<Project>().WithMany().HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(r => r.Screenshot).WithOne().HasForeignKey<Screenshot>(s => s.ReportId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => new { r.ProjectId, r.SubmissionId }).IsUnique();
        builder.HasIndex(r => new { r.ProjectId, r.Status, r.Severity, r.CreatedUtc })
            .IsDescending(false, false, false, true);
    }

    private static string OneOf<TEnum>(string column)
        where TEnum : struct, Enum =>
        $"[{column}] IN ({string.Join(", ", Enum.GetNames<TEnum>().Select(name => $"'{name}'"))})";
}

internal sealed class ScreenshotConfiguration : IEntityTypeConfiguration<Screenshot>
{
    public void Configure(EntityTypeBuilder<Screenshot> builder)
    {
        builder.ToTable("Screenshots");
        builder.HasKey(s => s.ReportId);
        builder.Property(s => s.ReportId).ValueGeneratedNever();
        builder.Property(s => s.ObjectKey).HasMaxLength(Screenshot.ObjectKeyMaxLength);
        builder.Property(s => s.ContentType).HasMaxLength(Screenshot.ContentTypeMaxLength);
        builder.HasIndex(s => s.ObjectKey).IsUnique();
    }
}
