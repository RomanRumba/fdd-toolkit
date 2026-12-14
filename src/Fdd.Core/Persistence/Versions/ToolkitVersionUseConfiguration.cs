using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fdd.Core.Persistence.Versions;

internal sealed class ToolkitVersionUseConfiguration : IEntityTypeConfiguration<ToolkitVersionUse>
{
    public void Configure(EntityTypeBuilder<ToolkitVersionUse> b)
    {
        b.ToTable("FddVersions");
        b.HasKey(v => v.Id);
        b.Property(v => v.Id).ValueGeneratedNever();
        b.Property(v => v.Version).HasMaxLength(100).IsRequired();
        b.Property(v => v.LastMigration).HasMaxLength(150).IsRequired();
        b.Property(v => v.UsedAt).IsRequired();
        b.HasIndex(v => v.Version);
    }
}
