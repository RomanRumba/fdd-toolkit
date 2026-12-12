using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fdd.Core.Persistence.Configurations;

internal sealed class ClassProfileConfiguration : EntityConfiguration<ClassProfile>
{
    protected override void ConfigureEntity(EntityTypeBuilder<ClassProfile> b)
    {
        b.ToTable("ClassProfiles");
        b.Property(c => c.Name).HasMaxLength(Lengths.Name).IsRequired();
        b.Property(c => c.SourceTable).HasMaxLength(Lengths.Name);
        b.Property(c => c.Summary).IsRequired();
        b.Property(c => c.RetiredReason).HasMaxLength(2000);
        b.Property(c => c.Definition).IsRequired();
        b.Property(c => c.Version).IsConcurrencyToken();

        b.HasOne<Project>().WithMany().HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ClassProfile>().WithMany().HasForeignKey(c => c.MergedIntoId).OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(c => new { c.ProjectId, c.Name }).IsUnique();
    }
}

/// <summary>Shared mapping for the append-only class knowledge tables.</summary>
internal abstract class ClassEntryConfiguration<T> : EntityConfiguration<T>
    where T : ClassEntry
{
    protected abstract string Table { get; }

    protected override void ConfigureEntity(EntityTypeBuilder<T> b)
    {
        b.ToTable(Table);
        b.Property(e => e.Text).IsRequired();
        b.HasOne<ClassProfile>().WithMany().HasForeignKey(e => e.ClassProfileId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<WorkItem>().WithMany().HasForeignKey(e => e.WorkItemId).OnDelete(DeleteBehavior.Restrict);

        // What an owner agent loads: recent entries, pinned entries, and entries linked to related work items.
        b.HasIndex(e => new { e.ClassProfileId, e.CreatedAt });
        b.HasIndex(e => new { e.ClassProfileId, e.IsPinned });
        b.HasIndex(e => e.WorkItemId);

        ConfigureEntry(b);
    }

    protected virtual void ConfigureEntry(EntityTypeBuilder<T> b) { }
}

internal sealed class ClassDecisionConfiguration : ClassEntryConfiguration<ClassDecision>
{
    protected override string Table => "ClassDecisions";

    protected override void ConfigureEntry(EntityTypeBuilder<ClassDecision> b)
    {
        b.Property(d => d.Reason).IsRequired();
        b.HasOne<ClassDecision>().WithMany().HasForeignKey(d => d.SupersededById).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ClassNoteConfiguration : ClassEntryConfiguration<ClassNote>
{
    protected override string Table => "ClassNotes";
}

internal sealed class ClassChangeConfiguration : ClassEntryConfiguration<ClassChange>
{
    protected override string Table => "ClassChanges";
}

internal sealed class ClassRelationshipConfiguration : EntityConfiguration<ClassRelationship>
{
    protected override void ConfigureEntity(EntityTypeBuilder<ClassRelationship> b)
    {
        b.ToTable("ClassRelationships");
        b.Property(r => r.Label).HasMaxLength(Lengths.Name);
        b.Property(r => r.FromMultiplicity).HasMaxLength(20);
        b.Property(r => r.ToMultiplicity).HasMaxLength(20);
        b.HasOne<Project>().WithMany().HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ClassProfile>().WithMany().HasForeignKey(r => r.FromClassId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<ClassProfile>().WithMany().HasForeignKey(r => r.ToClassId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(r => r.FromClassId);
        b.HasIndex(r => r.ToClassId);
    }
}
