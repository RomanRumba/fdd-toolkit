using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fdd.Core.Persistence.Configurations;

internal sealed class SchemaChangeConfiguration : EntityConfiguration<SchemaChange>
{
    protected override void ConfigureEntity(EntityTypeBuilder<SchemaChange> b)
    {
        b.ToTable("SchemaChanges");
        b.Property(s => s.Description).IsRequired();

        b.HasOne<Project>().WithMany().HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<WorkItem>().WithMany().HasForeignKey(s => s.WorkItemId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ClassProfile>().WithMany().HasForeignKey(s => s.ClassProfileId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(s => s.ConfirmedById).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(s => s.AppliedById).OnDelete(DeleteBehavior.Restrict);

        // /analyze reads existing and pending changes per project.
        b.HasIndex(s => new { s.ProjectId, s.Status });
        b.HasIndex(s => s.WorkItemId);
        b.HasIndex(s => s.ClassProfileId);
    }
}
