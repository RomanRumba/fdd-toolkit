using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Fdd.Core.Tests.Persistence;

public sealed class FddDatabaseTests
{
    [Theory]
    [InlineData(null, "fdd.db", DatabaseProvider.Sqlite)]
    [InlineData("sqlite", @"C:\fdd\data\fdd.db", DatabaseProvider.Sqlite)]
    [InlineData("sqlserver", "Server=sql01;Database=fdd;Trusted_Connection=True", DatabaseProvider.SqlServer)]
    [InlineData("SqlServer", "Server=sql01;Database=fdd", DatabaseProvider.SqlServer)]
    [InlineData("postgres", "Host=pg01;Database=fdd;Username=fdd", DatabaseProvider.Postgres)]
    [InlineData("postgresql", "Host=pg01;Database=fdd", DatabaseProvider.Postgres)]
    public void The_user_chooses_the_provider(string? provider, string database, DatabaseProvider expected)
    {
        var (settings, problem) = FddDatabase.Parse(provider, database);

        Assert.Null(problem);
        Assert.Equal(expected, settings!.Provider);
        var options = new DbContextOptionsBuilder<FddDbContext>().UseFddDatabase(settings).Options;
        using var db = new FddDbContext(options, TimeProvider.System);
        Assert.Equal(expected == DatabaseProvider.Sqlite, db.Database.IsSqlite());
        Assert.Equal(expected == DatabaseProvider.SqlServer, db.Database.IsSqlServer());
        Assert.Equal(expected == DatabaseProvider.Postgres, db.Database.IsNpgsql());
    }

    [Theory]
    [InlineData(null, "Host=pg01;Database=fdd", "--db-provider")] // a connection string is never taken for one server or the other
    [InlineData("sqlite", "Server=sql01;Database=fdd", "--db-provider")]
    [InlineData("postgres", @"C:\fdd\data\fdd.db", "connection string")]
    [InlineData("oracle", "Host=x;Database=y", "Unknown database provider")]
    [InlineData("postgres", "", "No database")]
    public void An_unclear_choice_is_refused_with_what_to_do(string? provider, string database, string message)
    {
        var (settings, problem) = FddDatabase.Parse(provider, database);

        Assert.Null(settings);
        Assert.Contains(message, problem);
    }

    [Theory]
    [InlineData(DatabaseProvider.SqlServer, FddDatabase.SqlServerMigrationsAssembly)]
    [InlineData(DatabaseProvider.Postgres, FddDatabase.PostgresMigrationsAssembly)]
    public void Each_server_takes_its_migrations_from_their_own_assembly(DatabaseProvider provider, string assembly)
    {
        var options = new DbContextOptionsBuilder<FddDbContext>()
            .UseFddDatabase(new DatabaseSettings(provider, "Host=x;Server=x;Database=fdd")).Options;

        Assert.Equal(assembly, options.Extensions.OfType<RelationalOptionsExtension>().Single().MigrationsAssembly);
    }

    [Theory]
    [InlineData(DatabaseProvider.SqlServer, "Server=sql01;Database=fdd;User Id=fdd;Password=s3cret!", "SQL Server sql01, database fdd")]
    [InlineData(DatabaseProvider.Postgres, "Host=pg01;Port=6543;Database=fdd;Username=fdd;Password=s3cret!", "PostgreSQL pg01:6543, database fdd")]
    public void Messages_name_the_server_and_database_never_the_password(DatabaseProvider provider, string connection, string described)
    {
        var db = new DatabaseSettings(provider, connection);

        Assert.Equal(described, db.ToString());
        Assert.True(FddDatabase.HasPassword(db));
    }

    [Fact]
    public void Integrated_sign_in_and_files_hold_no_password()
    {
        Assert.False(FddDatabase.HasPassword(new DatabaseSettings(DatabaseProvider.SqlServer, "Server=sql01;Database=fdd;Trusted_Connection=True")));
        Assert.False(FddDatabase.HasPassword(new DatabaseSettings(DatabaseProvider.Postgres, "Host=pg01;Database=fdd;Username=fdd")));
        Assert.False(FddDatabase.HasPassword(new DatabaseSettings(DatabaseProvider.Sqlite, @"C:\fdd\data\fdd.db")));
    }

    [Fact]
    public void A_SQLite_path_is_made_full_and_a_connection_string_is_kept_as_it_is()
    {
        Assert.Equal(Path.GetFullPath("fdd.db"), FddDatabase.Parse(null, "fdd.db").Settings!.Database);
        Assert.Equal("Host=pg01;Database=fdd", FddDatabase.Parse("postgres", " Host=pg01;Database=fdd ").Settings!.Database);
    }
}
