using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fdd.Persistence.Postgres;

/// <summary>Used only by `dotnet ef` to create PostgreSQL migrations. Never used at runtime, and never connects.</summary>
public sealed class PostgresDesignTimeFactory : IDesignTimeDbContextFactory<FddDbContext>
{
    public FddDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<FddDbContext>()
            .UseFddDatabase(new DatabaseSettings(DatabaseProvider.Postgres, "Host=localhost;Database=fdd_design_time"))
            .Options;
        return new FddDbContext(options, TimeProvider.System);
    }
}
