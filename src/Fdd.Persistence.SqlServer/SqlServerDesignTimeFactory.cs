using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fdd.Persistence.SqlServer;

/// <summary>Used only by `dotnet ef` to create SQL Server migrations. Never used at runtime, and never connects.</summary>
public sealed class SqlServerDesignTimeFactory : IDesignTimeDbContextFactory<FddDbContext>
{
    public FddDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<FddDbContext>()
            .UseFddDatabase(new DatabaseSettings(DatabaseProvider.SqlServer, @"Server=(localdb)\MSSQLLocalDB;Database=fdd-design-time;Trusted_Connection=True"))
            .Options;
        return new FddDbContext(options, TimeProvider.System);
    }
}
