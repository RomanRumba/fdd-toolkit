using Fdd.Core.Domain;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.Code;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Fdd.Core.Persistence;

public sealed class FddDbContext(DbContextOptions<FddDbContext> options, TimeProvider clock) : DbContext(options)
{
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<SettingHistory> SettingsHistory => Set<SettingHistory>();

    public DbSet<Person> People => Set<Person>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<PersonRole> PersonRoles => Set<PersonRole>();
    public DbSet<PersonToken> PersonTokens => Set<PersonToken>();
    public DbSet<MemberSettings> MemberSettings => Set<MemberSettings>();

    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<FeatureSet> FeatureSets => Set<FeatureSet>();
    public DbSet<Vision> Visions => Set<Vision>();
    public DbSet<CodeSyncPoint> CodeSyncPoints => Set<CodeSyncPoint>();
    public DbSet<VisionCriterion> VisionCriteria => Set<VisionCriterion>();
    public DbSet<WorkItemClass> WorkItemClasses => Set<WorkItemClass>();
    public DbSet<WorkItemApproval> WorkItemApprovals => Set<WorkItemApproval>();
    public DbSet<WorkItemComment> WorkItemComments => Set<WorkItemComment>();
    public DbSet<ProjectExpert> ProjectExperts => Set<ProjectExpert>();
    public DbSet<PanelVerdict> PanelVerdicts => Set<PanelVerdict>();
    public DbSet<WorkItemStatusHistory> WorkItemStatusHistory => Set<WorkItemStatusHistory>();
    public DbSet<WorkItemRequirement> WorkItemRequirements => Set<WorkItemRequirement>();
    public DbSet<WorkItemTask> WorkItemTasks => Set<WorkItemTask>();
    public DbSet<WorkItemDocument> WorkItemDocuments => Set<WorkItemDocument>();
    public DbSet<WorkItemDependency> WorkItemDependencies => Set<WorkItemDependency>();

    public DbSet<SchemaChange> SchemaChanges => Set<SchemaChange>();

    public DbSet<ClassProfile> ClassProfiles => Set<ClassProfile>();
    public DbSet<ClassDecision> ClassDecisions => Set<ClassDecision>();
    public DbSet<ClassNote> ClassNotes => Set<ClassNote>();
    public DbSet<ClassChange> ClassChanges => Set<ClassChange>();
    public DbSet<ClassRelationship> ClassRelationships => Set<ClassRelationship>();

    public DbSet<ExternalConnection> ExternalConnections => Set<ExternalConnection>();
    public DbSet<ExternalSyncMap> ExternalSyncMap => Set<ExternalSyncMap>();
    public DbSet<Attachment> Attachments => Set<Attachment>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<Versions.ToolkitVersionUse> ToolkitVersions => Set<Versions.ToolkitVersionUse>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Enums are stored by name: readable in the database, and safe to reorder in code.
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(40);

        // All times are UTC. SQLite does not keep DateTimeKind, so mark values as UTC on read.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FddDbContext).Assembly);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyAuditRules();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyAuditRules();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>Sets timestamps and bumps the version number on versioned rows.</summary>
    private void ApplyAuditRules()
    {
        var now = clock.GetUtcNow().UtcDateTime;

        // A changed part (an approval, a task...) is a change to its work item: mark the item's version, so the save
        // checks it against the database and bumps it. Two commands that read the same item cannot both save.
        var touchedItems = ChangeTracker.Entries<IWorkItemPart>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => e.Entity.WorkItemId)
            .ToHashSet();
        foreach (var item in ChangeTracker.Entries<WorkItem>())
        {
            if (item.State == EntityState.Unchanged && touchedItems.Contains(item.Entity.Id))
                item.Property(w => w.Version).IsModified = true;
        }

        foreach (var entry in ChangeTracker.Entries<Entity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    entry.Entity.UpdatedAt = now;
                    break;
                case EntityState.Modified:
                    entry.Entity.UpdatedAt = now;
                    break;
            }
        }

        foreach (var entry in ChangeTracker.Entries<IVersioned>())
        {
            if (entry.State != EntityState.Modified)
                continue;
            var version = entry.Property(nameof(IVersioned.Version));
            version.CurrentValue = (long)version.OriginalValue! + 1;
        }
    }

    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        toDb => toDb.Kind == DateTimeKind.Utc ? toDb : toDb.ToUniversalTime(),
        fromDb => DateTime.SpecifyKind(fromDb, DateTimeKind.Utc));
}
