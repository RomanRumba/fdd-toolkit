using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fdd.Core.Persistence;

/// <summary>Used only by `dotnet ef` to create migrations. Never used at runtime.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<FddDbContext>
{
    public FddDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<FddDbContext>()
            .UseSqlite("Data Source=fdd-design-time.db")
            .Options;
        return new FddDbContext(options, TimeProvider.System);
    }
}
