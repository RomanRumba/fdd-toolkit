using Fdd.Core.Persistence;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Features.Connections.Commands.AddConnection;
using Fdd.Core.Features.Connections.Commands.ReplaceSecret;
using Fdd.Core.Features.Connections.Queries.ListConnections;
using Fdd.Core.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd connection`: connections to external systems. Secrets are typed at a hidden prompt here, in the terminal,
/// so they never pass through the AI agent. Acts as the project's local person from .mcp.json.
/// </summary>
internal static class ConnectionCommand
{
    public const string Help =
        """
        fdd connection add    --name <name> --type <type> --url <url> [--auth <auth>] [--username <user>]
        fdd connection secret --name <name> [--username <user>]
        fdd connection list

          Connections to external systems, with credentials encrypted by the key in FDD_ENCRYPTION_KEY
          (create one with `fdd key`). The secret is asked for at a hidden prompt, or read from standard
          input when it is piped. Adding and changing connections needs the sysadmin, dba-admin, ceo or
          project-owner role.

          --type   azure-devops, github, jira, slack or file-share
          --url    e.g. https://dev.azure.com/your-organization, https://api.github.com
                   or https://your-site.atlassian.net
          --auth   pat (default), password, api-key or none
          --dir    The project folder. Default: the current folder.

          On a team server, run it there against the server's database instead:
          --db <database> [--db-provider <p>] --email <your email> [--project <name or id>]

          After adding an issue tracker, ask the agent to set its sync mapping (set_sync_mapping).
        """;

    public static async Task<int> Run(CliArgs args, string? action, CliEnvironment env, CancellationToken ct)
    {
        var (target, problem) = args["db"] is not null ? await OnServer(args, env, ct) : Local(args, env);
        if (target is not var (database, projectId, personId))
        {
            await env.Error.WriteLineAsync($"fdd connection: {problem}");
            return 1;
        }

        await using var services = CliServices.For(database, projectId, personId, env.ConfigureServices);
        if (await CliServices.SchemaProblemAsync(services, ct) is { } schemaProblem)
        {
            await env.Error.WriteLineAsync($"fdd connection: {schemaProblem}");
            return 1;
        }
        return action switch
        {
            "add" => await Add(args, env, services, ct),
            "secret" => await Secret(args, env, services, ct),
            "list" => await List(env, services, ct),
            _ => await Usage(env),
        };
    }

    /// <summary>Local mode: the database, project and person from the folder's .mcp.json.</summary>
    internal static ((DatabaseSettings, Guid, Guid)? Target, string? Problem) Local(CliArgs args, CliEnvironment env)
    {
        var mcp = new McpJsonFile(Path.GetFullPath(args["dir"] ?? env.CurrentDirectory));
        if (mcp.ReadFddUrl() is { } url)
            return (null, $"this project uses the team server at {url}. Run fdd connection on the server, with --db <its database> --email <your email>.");
        if (mcp.ReadFddArgument("--db") is null
            || !Guid.TryParse(mcp.ReadFddArgument("--project"), out var projectId)
            || !Guid.TryParse(mcp.ReadFddArgument("--person"), out var personId))
            return (null, "this folder is not set up. Run fdd init first.");
        var (database, problem) = FddDatabase.Parse(mcp.ReadFddArgument("--db-provider"), mcp.ReadFddArgument("--db"));
        return database is null ? (null, problem) : ((database, projectId, personId), null);
    }

    /// <summary>Team mode, run on the server: --db, --email of the admin acting, and --project when there are several.</summary>
    private static async Task<((DatabaseSettings, Guid, Guid)? Target, string? Problem)> OnServer(CliArgs args, CliEnvironment env, CancellationToken ct)
    {
        var (database, problem0) = ServerDatabase.From(args, env);
        if (database is null)
            return (null, problem0);
        if (!FddDatabase.Exists(database))
            return (null, $"no database at {database}.");
        if (string.IsNullOrWhiteSpace(args["email"]))
            return (null, "with --db, pass --email <your email>: the person adding the connection.");

        await using var services = CliServices.For(database, env.ConfigureServices);
        var (projectId, problem) = await ServerDatabase.ProjectAsync(services, args["project"], ct);
        if (projectId is null)
            return (null, problem);
        if (await ServerDatabase.PersonAsync(services, args["email"]!, ct) is not { } personId)
            return (null, $"nobody with the email {args["email"]} on this server.");
        return ((database, projectId.Value, personId), null);
    }

    private static async Task<int> Add(CliArgs args, CliEnvironment env, ServiceProvider services, CancellationToken ct)
    {
        if (ParseAuth(args["auth"] ?? "pat") is not { } auth)
        {
            await env.Error.WriteLineAsync("fdd connection: --auth is pat, password, api-key or none.");
            return 2;
        }
        // Only credentials need the key; a connection without any (an attachments folder) does not.
        if (auth != ConnectionAuthType.None && !KeyIsSet(services, env))
            return 1;

        var secret = auth == ConnectionAuthType.None ? null : env.ReadSecret(SecretPrompt(auth));
        var added = await Send(services, new AddConnectionCommand(
            args["name"] ?? "", args["type"] ?? "", args["url"] ?? "", auth, args["username"], secret), ct);
        if (!added.IsSuccess)
            return await Fail(env, added.Error);

        await env.Out.WriteLineAsync(auth == ConnectionAuthType.None
            ? $"Added connection {args["name"]} ({args["type"]}), without credentials."
            : $"Added connection {args["name"]} ({args["type"]}); its credentials are encrypted.");
        if (ServiceTypes.Trackers.Contains(args["type"] ?? ""))
            await env.Out.WriteLineAsync("Next: ask the agent to set its sync mapping, following the external-system skill.");
        if (args["type"] == ServiceTypes.FileShare)
            await env.Out.WriteLineAsync("Attachments now go there; the attach-file skill shows the agent how.");
        return 0;
    }

    private static async Task<int> Secret(CliArgs args, CliEnvironment env, ServiceProvider services, CancellationToken ct)
    {
        if (!KeyIsSet(services, env))
            return 1;
        var secret = env.ReadSecret("New secret: ") ?? "";
        var replaced = await Send(services, new ReplaceSecretCommand(args["name"] ?? "", args["username"], secret), ct);
        if (!replaced.IsSuccess)
            return await Fail(env, replaced.Error);
        await env.Out.WriteLineAsync($"Replaced the credentials of {args["name"]}.");
        return 0;
    }

    private static async Task<int> List(CliEnvironment env, ServiceProvider services, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var connections = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new ListConnectionsQuery(), ct);
        if (connections.Count == 0)
        {
            await env.Out.WriteLineAsync("No connections. Add one with: fdd connection add --name <name> --type <type> --url <url>");
            return 0;
        }
        foreach (var c in connections)
        {
            var sync = c.Mapping is null ? "no sync" : $"syncs to {c.Mapping.Project} / {c.Mapping.WorkItemType}";
            await env.Out.WriteLineAsync($"{c.Name,-20} {c.ServiceType,-13} {c.BaseUrl}  ({sync}, {c.LinkedItems} linked, {c.Problems.Count} problem(s))");
        }
        return 0;
    }

    private static async Task<TResult> Send<TResult>(ServiceProvider services, ICommand<TResult> command, CancellationToken ct)
        where TResult : Result, IFailable<TResult>
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(command, ct);
    }

    private static bool KeyIsSet(ServiceProvider services, CliEnvironment env)
    {
        if (services.GetRequiredService<CredentialProtector>().IsConfigured)
            return true;
        env.Error.WriteLine($"fdd connection: set {EnvironmentKeyProvider.Variable} first. `fdd key` creates a key and shows how.");
        return false;
    }

    private static ConnectionAuthType? ParseAuth(string value) => value.Trim().ToLowerInvariant() switch
    {
        "pat" or "token" => ConnectionAuthType.PersonalAccessToken,
        "password" => ConnectionAuthType.UsernamePassword,
        "api-key" or "apikey" => ConnectionAuthType.ApiKey,
        "none" => ConnectionAuthType.None,
        _ => null,
    };

    private static string SecretPrompt(ConnectionAuthType auth) => auth switch
    {
        ConnectionAuthType.PersonalAccessToken => "Personal access token: ",
        ConnectionAuthType.UsernamePassword => "Password: ",
        _ => "Key: ",
    };

    private static async Task<int> Fail(CliEnvironment env, Error error)
    {
        await env.Error.WriteLineAsync($"fdd connection: {error.Message}");
        return 1;
    }

    private static async Task<int> Usage(CliEnvironment env)
    {
        await env.Error.WriteLineAsync(Help);
        return 2;
    }
}
