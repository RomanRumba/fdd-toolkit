using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fdd.Core.Persistence.Configurations;

internal sealed class PersonConfiguration : EntityConfiguration<Person>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Person> b)
    {
        b.ToTable("People");
        b.Property(p => p.Name).HasMaxLength(Lengths.Name).IsRequired();
        b.Property(p => p.Email).HasMaxLength(Lengths.Email).IsRequired();
        b.Property(p => p.ExternalIdentity).HasMaxLength(Lengths.Name);
        b.Property(p => p.Kind).HasDefaultValue(PersonKind.Human).HasSentinel(PersonKind.Human);
        b.Ignore(p => p.IsAgent);
        b.HasIndex(p => p.Email).IsUnique();
        b.HasIndex(p => p.ExternalIdentity);
    }
}

internal sealed class RoleConfiguration : EntityConfiguration<Role>
{
    private static readonly DateTime SeededAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    protected override void ConfigureEntity(EntityTypeBuilder<Role> b)
    {
        b.ToTable("Roles");
        b.Property(r => r.Name).HasMaxLength(Lengths.Key).IsRequired();
        b.HasIndex(r => r.Name).IsUnique();

        b.HasData(BuiltInRoles.All.Select(r => new
        {
            r.Id,
            r.Name,
            r.IsBuiltIn,
            CreatedAt = SeededAt,
            UpdatedAt = SeededAt,
        }));
    }
}

internal sealed class PersonTokenConfiguration : EntityConfiguration<PersonToken>
{
    protected override void ConfigureEntity(EntityTypeBuilder<PersonToken> b)
    {
        b.ToTable("PersonTokens");
        b.Property(t => t.Name).HasMaxLength(Lengths.Name).IsRequired();
        b.Property(t => t.Prefix).HasMaxLength(20).IsRequired();
        b.Property(t => t.Hash).HasMaxLength(Lengths.Hash).IsRequired();
        b.HasOne<Project>().WithMany().HasForeignKey(t => t.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Person>().WithMany().HasForeignKey(t => t.PersonId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(t => t.Hash).IsUnique();
        b.HasIndex(t => new { t.ProjectId, t.PersonId });
    }
}

internal sealed class MemberSettingsConfiguration : EntityConfiguration<MemberSettings>
{
    protected override void ConfigureEntity(EntityTypeBuilder<MemberSettings> b)
    {
        b.ToTable("MemberSettings");
        b.Property(m => m.NotificationAddress).HasMaxLength(Lengths.Name);
        b.HasOne<Project>().WithMany().HasForeignKey(m => m.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Person>().WithMany().HasForeignKey(m => m.PersonId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(m => new { m.ProjectId, m.PersonId }).IsUnique();
        b.HasIndex(m => m.PersonId);
    }
}

internal sealed class PersonRoleConfiguration : EntityConfiguration<PersonRole>
{
    protected override void ConfigureEntity(EntityTypeBuilder<PersonRole> b)
    {
        b.ToTable("PersonRoles");
        b.HasOne<Project>().WithMany().HasForeignKey(pr => pr.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Person>().WithMany().HasForeignKey(pr => pr.PersonId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Role>().WithMany().HasForeignKey(pr => pr.RoleId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(pr => new { pr.ProjectId, pr.PersonId, pr.RoleId }).IsUnique();
        b.HasIndex(pr => pr.PersonId);
        b.HasIndex(pr => pr.RoleId);
    }
}
