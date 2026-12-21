using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Domain.Visions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fdd.Core.Persistence.Configurations;

internal sealed class VisionConfiguration : EntityConfiguration<Vision>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Vision> b)
    {
        b.ToTable("Visions");
        b.Property(v => v.Version).IsConcurrencyToken();
        b.Property(v => v.Title).HasMaxLength(Vision.TitleLength).IsRequired();
        b.Property(v => v.Content).IsRequired();
        b.HasOne<Project>().WithMany().HasForeignKey(v => v.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(v => v.CreatedById).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(v => v.ApprovedById).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(v => v.ClaimedById).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(v => v.Criteria).WithOne().HasForeignKey(c => c.VisionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class VisionCriterionConfiguration : EntityConfiguration<VisionCriterion>
{
    protected override void ConfigureEntity(EntityTypeBuilder<VisionCriterion> b)
    {
        b.ToTable("VisionCriteria");
        b.Property(c => c.Text).IsRequired();
        b.HasOne<Person>().WithMany().HasForeignKey(c => c.CheckedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(c => new { c.VisionId, c.Number }).IsUnique();
    }
}
