using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fdd.Core.Persistence.Configurations;

internal sealed class WorkItemConfiguration : EntityConfiguration<WorkItem>
{
    protected override void ConfigureEntity(EntityTypeBuilder<WorkItem> b)
    {
        b.ToTable("WorkItems");
        b.Property(w => w.Version).IsConcurrencyToken();

        b.Property(w => w.Title).HasMaxLength(Lengths.Title).IsRequired();
        b.Property(w => w.Description).IsRequired();
        b.Property(w => w.FeatureFilePath).HasMaxLength(Lengths.Path);
        b.Property(w => w.DeliveredIn).HasMaxLength(WorkItem.DeliveredInLength);
        b.Property(w => w.WaitsForHumanReason).HasMaxLength(WorkItem.HumanReasonLength);
        b.Property(w => w.PanelSubject).HasMaxLength(40);
        b.Property(w => w.PanelRoundExperts).HasMaxLength(PanelExperts.ListLength).IsRequired();
        b.Property(w => w.PanelDone).HasMaxLength(PanelExperts.ListLength).IsRequired();

        b.HasOne<Project>().WithMany().HasForeignKey(w => w.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(w => w.AuthorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(w => w.ClaimedById).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ClassProfile>().WithMany().HasForeignKey(w => w.OwnerClassId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<WorkItem>().WithMany().HasForeignKey(w => w.RelatedFeatureId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FeatureSet>().WithMany().HasForeignKey(w => w.FeatureSetId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Vision>().WithMany().HasForeignKey(w => w.VisionId).OnDelete(DeleteBehavior.Restrict);

        // Children belong to the aggregate and go with it.
        b.HasMany(w => w.Classes).WithOne().HasForeignKey(c => c.WorkItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(w => w.Approvals).WithOne().HasForeignKey(a => a.WorkItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(w => w.Comments).WithOne().HasForeignKey(c => c.WorkItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(w => w.StatusHistory).WithOne().HasForeignKey(h => h.WorkItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(w => w.Requirements).WithOne().HasForeignKey(r => r.WorkItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(w => w.Tasks).WithOne().HasForeignKey(t => t.WorkItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(w => w.Documents).WithOne().HasForeignKey(d => d.WorkItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(w => w.Dependencies).WithOne().HasForeignKey(d => d.WorkItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(w => w.PanelVerdicts).WithOne().HasForeignKey(v => v.WorkItemId).OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(w => new { w.ProjectId, w.Type, w.Status });
        b.HasIndex(w => w.ClaimedById);
        b.HasIndex(w => w.FeatureSetId);
    }
}

internal sealed class FeatureSetConfiguration : EntityConfiguration<FeatureSet>
{
    protected override void ConfigureEntity(EntityTypeBuilder<FeatureSet> b)
    {
        b.ToTable("FeatureSets");
        b.Property(s => s.Name).HasMaxLength(FeatureSet.NameLength).IsRequired();
        b.Property(s => s.SubjectArea).HasMaxLength(FeatureSet.NameLength);
        b.HasOne<Project>().WithMany().HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(s => s.ChiefProgrammerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(s => new { s.ProjectId, s.Name }).IsUnique();
    }
}

internal sealed class WorkItemClassConfiguration : EntityConfiguration<WorkItemClass>
{
    protected override void ConfigureEntity(EntityTypeBuilder<WorkItemClass> b)
    {
        b.ToTable("WorkItemClasses");
        b.HasOne<ClassProfile>().WithMany().HasForeignKey(c => c.ClassProfileId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(c => new { c.WorkItemId, c.ClassProfileId }).IsUnique();
        b.HasIndex(c => c.ClassProfileId);
    }
}

internal sealed class WorkItemApprovalConfiguration : EntityConfiguration<WorkItemApproval>
{
    protected override void ConfigureEntity(EntityTypeBuilder<WorkItemApproval> b)
    {
        b.ToTable("WorkItemApprovals", t => t.HasCheckConstraint(
            "CK_WorkItemApprovals_PersonOrRole",
            // Exactly one of the two. Plain SQL that SQLite, SQL Server and PostgreSQL all accept; the names are quoted
            // because PostgreSQL folds unquoted names to lower case.
            "(\"ApproverPersonId\" IS NOT NULL AND \"ApproverRoleId\" IS NULL) OR (\"ApproverPersonId\" IS NULL AND \"ApproverRoleId\" IS NOT NULL)"));
        b.Property(a => a.Reason).HasMaxLength(4000);
        b.HasOne<Person>().WithMany().HasForeignKey(a => a.ApproverPersonId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Role>().WithMany().HasForeignKey(a => a.ApproverRoleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(a => a.DecidedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(a => new { a.WorkItemId, a.Round, a.Stage });
    }
}

internal sealed class WorkItemCommentConfiguration : EntityConfiguration<WorkItemComment>
{
    protected override void ConfigureEntity(EntityTypeBuilder<WorkItemComment> b)
    {
        b.ToTable("WorkItemComments");
        b.Property(c => c.Body).IsRequired();
        b.Property(c => c.Stage).HasMaxLength(WorkItemComment.StageLength);
        b.HasOne<Person>().WithMany().HasForeignKey(c => c.AuthorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(c => new { c.WorkItemId, c.CreatedAt });
    }
}

internal sealed class WorkItemStatusHistoryConfiguration : EntityConfiguration<WorkItemStatusHistory>
{
    protected override void ConfigureEntity(EntityTypeBuilder<WorkItemStatusHistory> b)
    {
        b.ToTable("WorkItemStatusHistory");
        b.HasOne<Person>().WithMany().HasForeignKey(h => h.ChangedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(h => new { h.WorkItemId, h.CreatedAt });
    }
}

internal sealed class WorkItemRequirementConfiguration : EntityConfiguration<WorkItemRequirement>
{
    protected override void ConfigureEntity(EntityTypeBuilder<WorkItemRequirement> b)
    {
        b.ToTable("WorkItemRequirements");
        b.Property(r => r.Text).IsRequired();
        b.HasIndex(r => new { r.WorkItemId, r.Order });
    }
}

internal sealed class WorkItemTaskConfiguration : EntityConfiguration<WorkItemTask>
{
    protected override void ConfigureEntity(EntityTypeBuilder<WorkItemTask> b)
    {
        b.ToTable("WorkItemTasks");
        b.Property(t => t.Title).HasMaxLength(Lengths.Title * 2).IsRequired();
        b.HasIndex(t => new { t.WorkItemId, t.Order });
    }
}

internal sealed class WorkItemDocumentConfiguration : EntityConfiguration<WorkItemDocument>
{
    protected override void ConfigureEntity(EntityTypeBuilder<WorkItemDocument> b)
    {
        b.ToTable("WorkItemDocuments");
        b.Property(d => d.Content).IsRequired();
        b.Property(d => d.ContentHash).HasMaxLength(Lengths.Hash).IsRequired();
        b.HasOne<Person>().WithMany().HasForeignKey(d => d.SavedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(d => new { d.WorkItemId, d.Version }).IsUnique();
    }
}

internal sealed class WorkItemDependencyConfiguration : EntityConfiguration<WorkItemDependency>
{
    protected override void ConfigureEntity(EntityTypeBuilder<WorkItemDependency> b)
    {
        b.ToTable("WorkItemDependencies");
        b.Property(d => d.Reason).HasMaxLength(1000);
        b.HasOne<WorkItem>().WithMany().HasForeignKey(d => d.DependsOnId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(d => new { d.WorkItemId, d.DependsOnId }).IsUnique();
        b.HasIndex(d => d.DependsOnId);
    }
}

internal sealed class PanelVerdictConfiguration : EntityConfiguration<PanelVerdict>
{
    protected override void ConfigureEntity(EntityTypeBuilder<PanelVerdict> b)
    {
        b.ToTable("PanelVerdicts");
        b.Property(v => v.Expert).HasMaxLength(40).IsRequired();
        b.Property(v => v.Reason).HasMaxLength(PanelVerdict.ReasonLength).IsRequired();
        b.HasOne<Person>().WithMany().HasForeignKey(v => v.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(v => new { v.WorkItemId, v.Round, v.Expert }).IsUnique();
    }
}
