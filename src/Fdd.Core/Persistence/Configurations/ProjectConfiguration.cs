using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fdd.Core.Persistence.Configurations;

internal sealed class ProjectConfiguration : EntityConfiguration<Project>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Project> b)
    {
        b.ToTable("Projects");
        b.Property(p => p.Name).HasMaxLength(Lengths.Name).IsRequired();
        b.HasIndex(p => p.Name).IsUnique();
    }
}

internal sealed class SettingConfiguration : EntityConfiguration<Setting>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Setting> b)
    {
        b.ToTable("Settings");
        b.Property(s => s.Key).HasMaxLength(Lengths.Key).IsRequired();
        b.Property(s => s.Value).IsRequired();
        b.HasOne<Project>().WithMany().HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(s => new { s.ProjectId, s.Key }).IsUnique();
    }
}

internal sealed class ProjectExpertConfiguration : EntityConfiguration<ProjectExpert>
{
    protected override void ConfigureEntity(EntityTypeBuilder<ProjectExpert> b)
    {
        b.ToTable("PanelExperts");
        b.Property(e => e.Name).HasMaxLength(40).IsRequired();
        b.Property(e => e.Instructions).HasMaxLength(ProjectExpert.InstructionsLength).IsRequired();
        b.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Person>().WithMany().HasForeignKey(e => e.ChangedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(e => new { e.ProjectId, e.Name }).IsUnique();
    }
}

internal sealed class SettingHistoryConfiguration : EntityConfiguration<SettingHistory>
{
    protected override void ConfigureEntity(EntityTypeBuilder<SettingHistory> b)
    {
        b.ToTable("SettingsHistory");
        b.Property(s => s.Key).HasMaxLength(Lengths.Key).IsRequired();
        b.Property(s => s.NewValue).IsRequired();
        b.HasOne<Project>().WithMany().HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Person>().WithMany().HasForeignKey(s => s.ChangedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(s => new { s.ProjectId, s.Key, s.CreatedAt });
    }
}
