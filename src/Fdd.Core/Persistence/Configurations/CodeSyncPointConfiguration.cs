using Fdd.Core.Domain.Code;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fdd.Core.Persistence.Configurations;

internal sealed class CodeSyncPointConfiguration : EntityConfiguration<CodeSyncPoint>
{
    protected override void ConfigureEntity(EntityTypeBuilder<CodeSyncPoint> b)
    {
        b.ToTable("CodeSyncPoints");
        b.Property(s => s.Commit).HasMaxLength(64).IsRequired();
        b.Property(s => s.Branch).HasMaxLength(CodeSyncPoint.BranchLength).IsRequired();
        b.Property(s => s.Summary).IsRequired();
        b.HasOne<Project>().WithMany().HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(s => s.SyncedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(s => new { s.ProjectId, s.Number }).IsUnique();
    }
}
