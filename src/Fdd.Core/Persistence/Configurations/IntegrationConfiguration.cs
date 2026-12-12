using Fdd.Core.Domain.Integrations;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fdd.Core.Persistence.Configurations;

internal sealed class ExternalConnectionConfiguration : EntityConfiguration<ExternalConnection>
{
    protected override void ConfigureEntity(EntityTypeBuilder<ExternalConnection> b)
    {
        b.ToTable("ExternalConnections");
        b.Property(c => c.Name).HasMaxLength(Lengths.Name).IsRequired();
        b.Property(c => c.ServiceType).HasMaxLength(50).IsRequired();
        b.Property(c => c.BaseUrl).HasMaxLength(Lengths.Url).IsRequired();
        b.Property(c => c.EncryptedCredentials).IsRequired();
        b.HasOne<Project>().WithMany().HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(c => new { c.ProjectId, c.Name }).IsUnique();
    }
}

internal sealed class ExternalSyncMapConfiguration : EntityConfiguration<ExternalSyncMap>
{
    protected override void ConfigureEntity(EntityTypeBuilder<ExternalSyncMap> b)
    {
        b.ToTable("ExternalSyncMap");
        b.Property(m => m.ExternalId).HasMaxLength(Lengths.Name).IsRequired();
        b.Property(m => m.ExternalUrl).HasMaxLength(Lengths.Url);
        b.Property(m => m.LastFailure).HasMaxLength(4000);
        b.HasOne<WorkItem>().WithMany().HasForeignKey(m => m.WorkItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<ExternalConnection>().WithMany().HasForeignKey(m => m.ConnectionId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(m => new { m.ConnectionId, m.ExternalId }).IsUnique();
        b.HasIndex(m => m.WorkItemId);
    }
}

internal sealed class AttachmentConfiguration : EntityConfiguration<Attachment>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Attachment> b)
    {
        b.ToTable("Attachments");
        b.Property(a => a.FileName).HasMaxLength(Lengths.Name).IsRequired();
        b.Property(a => a.ContentType).HasMaxLength(Lengths.Key).IsRequired();
        b.Property(a => a.Location).HasMaxLength(Lengths.Path).IsRequired();
        b.Property(a => a.Description).HasMaxLength(Attachment.DescriptionLength).IsRequired().HasDefaultValue("");
        b.HasOne<WorkItem>().WithMany().HasForeignKey(a => a.WorkItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<ExternalConnection>().WithMany().HasForeignKey(a => a.ConnectionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(a => a.AddedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(a => a.WorkItemId);
    }
}

internal sealed class OutboxMessageConfiguration : EntityConfiguration<OutboxMessage>
{
    protected override void ConfigureEntity(EntityTypeBuilder<OutboxMessage> b)
    {
        b.ToTable("OutboxMessages");
        b.Property(m => m.Type).HasMaxLength(Lengths.Name).IsRequired();
        b.Property(m => m.Payload).IsRequired();
        b.Property(m => m.LastError).HasMaxLength(4000);
        b.HasIndex(m => new { m.ProcessedAt, m.CreatedAt });
    }
}
