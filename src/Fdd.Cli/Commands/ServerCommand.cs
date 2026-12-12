using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Features.Projects.Commands.InitializeProject;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd server init`: sets up a project on a team server's database, with its first admin, and issues the admin's
/// token. Run on the server; teammates then join with `fdd join`.
/// </summary>
internal static class ServerCommand
{
    public const string Help =
        """
        fdd server init --db <database> [--db-provider <p>] --project-name <name> [options]

          Sets up a project on a team server: creates (or upgrades) the database, the project, you as its
          first admin, and the settings from a preset; then prints your personal access token, once.
          One database can hold several projects. Start the server with: fdd-mcp serve --db <database>

          --db <database>        The server's database: a SQLite file, or a connection string, e.g.
                                 "Server=sql01;Database=fdd;..." or "Host=pg01;Database=fdd;...". Default: FDD_DB.
          --db-provider <p>      sqlite (default), sqlserver or postgres. Default: FDD_DB_PROVIDER.
          --project-name <name>  Project name.
          --name <name>          Your name. Default: git config user.name.
          --email <email>        Your email. Default: git config user.email.
          --preset <preset>      solo, small-team or company. Default: small-team.
          --roles <a,b,...>      Your roles. Default: project-owner,sysadmin,senior-developer.
          --token-name <name>    What your token is for. Default: admin.
        """;

    public static async Task<int> Run(CliArgs args, string? action, CliEnvironment env, CancellationToken ct)
    {
        if (action != "init")
        {
            await env.Error.WriteLineAsync(Help);
            return 2;
        }

        var (database, databaseProblem) = ServerDatabase.From(args, env);
        var name = args["name"] ?? env.GitConfig("user.name");
        var email = args["email"] ?? env.GitConfig("user.email");
        var preset = (args["preset"] ?? Presets.SmallTeam).Trim().ToLowerInvariant();
        var roles = args["roles"] is { } r
            ? r.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.ToLowerInvariant()).ToList()
            : [BuiltInRoles.ProjectOwner, BuiltInRoles.Sysadmin, BuiltInRoles.SeniorDeveloper];

        var problems = new List<string>();
        if (database is null)
            problems.Add(databaseProblem!);
        if (string.IsNullOrWhiteSpace(args["project-name"]))
            problems.Add("Pass --project-name <name>.");
        if (string.IsNullOrWhiteSpace(name))
            problems.Add("Your name is unknown. Pass --name, or set git config user.name.");
        if (string.IsNullOrWhiteSpace(email))
            problems.Add("Your email is unknown. Pass --email, or set git config user.email.");
        if (problems.Count > 0)
            return Fail(env, problems);

        FddDatabase.PrepareLocation(database!);
        await using var services = CliServices.For(database!, env.ConfigureServices);
        await using (var scope = services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<FddDbContext>().Database.MigrateAsync(ct);

        Result<InitializedProject> created;
        await using (var scope = services.CreateAsyncScope())
        {
            created = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(
                new InitializeProjectCommand(args["project-name"]!, name!, email!, roles, preset), ct);
        }
        if (!created.IsSuccess)
            return Fail(env, [created.Error.Message]);

        Result<IssuedToken> token;
        await using (var scope = services.CreateAsyncScope())
        {
            token = await scope.ServiceProvider.GetRequiredService<TokenService>()
                .CreateAsync(created.Value.ProjectId, email!, args["token-name"] ?? "admin", null, ct);
        }
        if (!token.IsSuccess)
            return Fail(env, [token.Error.Message]);

        // A connection string can hold a password: print where the database is, never the string itself.
        var dbArgument = database!.IsSqlite
            ? $"--db \"{database.Database}\""
            : $"--db-provider {database.ProviderName} --db \"<the same connection string>\"";
        await env.Out.WriteLineAsync(
            $"""
            Project {args["project-name"]} is set up on the team server.

              Database   {FddDatabase.Describe(database!)}
              Project    {created.Value.ProjectId}
              Admin      {name} <{email}>, roles: {string.Join(", ", roles)}
              Preset     {preset}

            Your personal access token (shown once; keep it like a password):

              {token.Value.Token}

            Next:
              1. Start the server:   fdd-mcp serve {dbArgument}
                 (on http://localhost:5080 for a first try; for the team, turn on HTTPS with a certificate,
                 because tokens travel in a header: docs/team-server.md, step 6)
              2. On your machine:    set FDD_TOKEN to the token above, then in the repo: fdd join --url <server url>
              3. For each teammate:  add them with your agent (add_person), then here:
                                     fdd token create {dbArgument} --email <their email>
            """);
        return 0;
    }

    private static int Fail(CliEnvironment env, IEnumerable<string> problems)
    {
        foreach (var problem in problems)
            env.Error.WriteLine($"fdd server: {problem}");
        return 1;
    }
}
