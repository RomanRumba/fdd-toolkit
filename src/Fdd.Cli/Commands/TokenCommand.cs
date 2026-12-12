using Fdd.Core.Persistence;
using System.Globalization;
using Fdd.Core.Abstractions;
using Fdd.Core.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd token`: personal access tokens on a team server. Run on the server by an admin, against its database, so a
/// token never passes through an AI agent.
/// </summary>
internal static class TokenCommand
{
    public const string Help =
        """
        fdd token create --email <email> [--name <name>] [--expires-days <n>]
        fdd token list
        fdd token revoke --id <token id>

          Personal access tokens for a team server. Run these on the server. A token is shown once, when it
          is created; the server keeps only its hash. Revoke a token when a laptop is lost or someone leaves.

          --db <database>      The server's database: a SQLite file, or a connection string. Default: FDD_DB.
          --db-provider <p>    sqlite (default), sqlserver or postgres. Default: FDD_DB_PROVIDER.
          --project <project>  The project's name or id, when the database holds more than one.
          --name <name>        What the token is for, e.g. laptop. Default: token.
          --expires-days <n>   Days until the token stops working. Default: never.
        """;

    public static async Task<int> Run(CliArgs args, string? action, CliEnvironment env, CancellationToken ct)
    {
        if (action is not ("create" or "list" or "revoke"))
        {
            await env.Error.WriteLineAsync(Help);
            return 2;
        }
        var (database, problem0) = ServerDatabase.From(args, env);
        if (database is null)
            return await Fail(env, problem0!);
        if (!FddDatabase.Exists(database))
            return await Fail(env, $"No database at {database}. Run fdd server init first.");

        await using var services = CliServices.For(database, env.ConfigureServices);
        var (projectId, problem) = await ServerDatabase.ProjectAsync(services, args["project"], ct);
        if (projectId is not { } project)
            return await Fail(env, problem!);

        await using var scope = services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<TokenService>();
        return action switch
        {
            "create" => await Create(args, env, tokens, project, ct),
            "list" => await List(env, tokens, project, ct),
            _ => await Revoke(args, env, tokens, project, ct),
        };
    }

    private static async Task<int> Create(CliArgs args, CliEnvironment env, TokenService tokens, Guid project, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(args["email"]))
            return await Fail(env, "Pass --email <email> of the person the token is for.");
        int? days = null;
        if (args["expires-days"] is { } text)
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                return await Fail(env, "--expires-days is a number of days.");
            days = parsed;
        }

        var issued = await tokens.CreateAsync(project, args["email"]!, args["name"] ?? "token", days, ct);
        if (!issued.IsSuccess)
            return await Fail(env, issued.Error.Message);

        var expiry = issued.Value.ExpiresAt is { } at ? $"until {at:yyyy-MM-dd}" : "until revoked";
        await env.Out.WriteLineAsync(
            $"""
            Token for {args["email"]} (id {issued.Value.Id}, valid {expiry}). Shown once; send it privately:

              {issued.Value.Token}

            They set FDD_TOKEN to it, then run in the repo: fdd join --url <server url>
            """);
        return 0;
    }

    private static async Task<int> List(CliEnvironment env, TokenService tokens, Guid project, CancellationToken ct)
    {
        var list = await tokens.ListAsync(project, ct);
        if (list.Count == 0)
        {
            await env.Out.WriteLineAsync("No tokens. Create one with: fdd token create --email <email>");
            return 0;
        }
        foreach (var t in list)
        {
            var state = t.RevokedAt is not null ? "revoked"
                : t.ExpiresAt is { } exp && exp <= DateTime.UtcNow ? "expired"
                : "active";
            var used = t.LastUsedAt is { } u ? u.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "never";
            await env.Out.WriteLineAsync($"{t.Id}  {t.Prefix}...  {t.Person} <{t.Email}>  \"{t.Name}\"  {state}, last used {used}");
        }
        return 0;
    }

    private static async Task<int> Revoke(CliArgs args, CliEnvironment env, TokenService tokens, Guid project, CancellationToken ct)
    {
        if (!Guid.TryParse(args["id"], out var id))
            return await Fail(env, "Pass --id <token id>; fdd token list shows them.");
        var revoked = await tokens.RevokeAsync(project, id, ct);
        if (!revoked.IsSuccess)
            return await Fail(env, revoked.Error.Message);
        await env.Out.WriteLineAsync($"Revoked token {id}. It no longer signs anyone in.");
        return 0;
    }

    private static async Task<int> Fail(CliEnvironment env, string problem)
    {
        await env.Error.WriteLineAsync($"fdd token: {problem}");
        return 1;
    }
}
