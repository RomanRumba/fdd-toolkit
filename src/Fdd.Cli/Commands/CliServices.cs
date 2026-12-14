using Fdd.Core;
using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Core.Persistence.Versions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Commands;

/// <summary>Fdd.Core wired against one database (SQLite, SQL Server or PostgreSQL), for the CLI's few operations.</summary>
internal static class CliServices
{
    /// <summary>Acting before anyone is set up (init, migrate): no person, no roles.</summary>
    public static ServiceProvider For(DatabaseSettings database, Action<IServiceCollection>? configure = null) =>
        Build(database, services => services.AddSingleton<ICurrentUser, NoUser>(), configure);

    /// <summary>Acting as the project's local person, with their roles from the database, like the MCP server does.</summary>
    public static ServiceProvider For(DatabaseSettings database, Guid projectId, Guid personId, Action<IServiceCollection>? configure = null) =>
        Build(database, services => services.AddScoped<ICurrentUser>(sp => new LocalPerson(sp.GetRequiredService<FddDbContext>(), projectId, personId)), configure);

    /// <summary>
    /// Upgrades the database to this toolkit's schema (a copy of a SQLite file first) and records this version.
    /// Returns a problem instead when a newer toolkit changed the database.
    /// </summary>
    public static async Task<(UpgradeResult? Result, string? Problem)> UpgradeAsync(ServiceProvider services, DatabaseSettings database, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        try
        {
            return (await FddSchema.UpgradeAsync(scope.ServiceProvider.GetRequiredService<FddDbContext>(), database, DateTime.UtcNow, ct), null);
        }
        catch (FddSchemaTooNewException e)
        {
            return (null, e.Message);
        }
    }

    /// <summary>The guard for commands that only read and write data: null when this toolkit knows the database's schema.</summary>
    public static async Task<string?> SchemaProblemAsync(ServiceProvider services, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        return await FddSchema.CheckAsync(scope.ServiceProvider.GetRequiredService<FddDbContext>(), ct);
    }

    private static ServiceProvider Build(DatabaseSettings database, Action<IServiceCollection> addUser, Action<IServiceCollection>? configure)
    {
        var services = new ServiceCollection();
        services.AddFddCore(db => db.UseFddDatabase(database, pooling: false));
        addUser(services);
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private sealed class NoUser : ICurrentUser
    {
        public Guid PersonId => Guid.Empty;
        public Guid ProjectId => Guid.Empty;
        public bool HasRole(string roleName) => false;
    }

    private sealed class LocalPerson(FddDbContext db, Guid projectId, Guid personId) : ICurrentUser
    {
        private HashSet<string>? _roles;

        public Guid PersonId => personId;
        public Guid ProjectId => projectId;

        public bool HasRole(string roleName)
        {
            _roles ??= (
                    from pr in db.PersonRoles.AsNoTracking()
                    join r in db.Roles.AsNoTracking() on pr.RoleId equals r.Id
                    where pr.PersonId == personId && pr.ProjectId == projectId
                    select r.Name)
                .ToHashSet();
            return _roles.Contains(roleName);
        }
    }
}
