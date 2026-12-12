using Fdd.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fdd.Core.Persistence.Configurations;

/// <summary>Shared mapping for every entity: the key and the timestamps.</summary>
internal abstract class EntityConfiguration<T> : IEntityTypeConfiguration<T>
    where T : Entity
{
    public void Configure(EntityTypeBuilder<T> builder)
    {
        builder.HasKey(e => e.Id);

        // Ids are created in code. Without this, EF would treat a new child added to a loaded
        // aggregate as an existing row, because its key is already set.
        builder.Property(e => e.Id).ValueGeneratedNever();

        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.UpdatedAt).IsRequired();

        ConfigureEntity(builder);
    }

    protected abstract void ConfigureEntity(EntityTypeBuilder<T> builder);
}

internal static class Lengths
{
    public const int Name = 200;
    public const int Title = 200;
    public const int Key = 100;
    public const int Email = 320;
    public const int Url = 2000;
    public const int Path = 1000;
    public const int Hash = 64;
}
