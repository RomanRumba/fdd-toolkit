using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd join`: connects the project in this folder to a team server. Checks the token with the server, registers the
/// server in .mcp.json (the token itself stays in the FDD_TOKEN environment variable, so the file can be committed),
/// and installs the skill files.
/// </summary>
internal static class JoinCommand
{
    public const string TokenVariable = "FDD_TOKEN";

    public const string Help =
        """
        fdd join --url <server url> [options]

          Connects the project in this folder to a team server. Your personal access token (from your
          admin, made with fdd token create) is read from FDD_TOKEN, or asked for at a hidden prompt.
          .mcp.json gets an "fdd" entry that sends ${FDD_TOKEN}, never the token itself, so commit it:
          teammates who clone the repo only need their own FDD_TOKEN.

          --url <url>      The server, e.g. https://fdd.example.com
          --dir <path>     The project folder. Default: the current folder.
          --code <path>    Keep FDD out of the codebase at <path>: FDD's files go to the project folder
                           (--dir), which must be another folder. It is created when it does not exist.
          --agent <a,b>    The AI agents you use: claude, codex, gemini, copilot, cursor, opencode.
                           Each gets the skills and the fdd server in its own files. Default: claude.
          --force          Replace an existing fdd entry in .mcp.json.
        """;

    public static async Task<int> Run(CliArgs args, CliEnvironment env, CancellationToken ct)
    {
        var directory = Path.GetFullPath(args["dir"] ?? env.CurrentDirectory);
        if (!SkillsCommand.TryGetAgents(args, env, out var chosen))
            return 1;
        if (ServerUrl(args["url"]) is not { } server)
            return await Fail(env, "Pass --url <server url>, e.g. https://fdd.example.com");
        var code = args["code"] is { } given ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(given, env.CurrentDirectory)) : null;
        if (code is null && !Directory.Exists(directory))
            return await Fail(env, $"The folder {directory} does not exist.");
        if (code is not null && CodeFolder.Problem(directory, code) is { } codeProblem)
            return await Fail(env, codeProblem);
        var mcpJson = new McpJsonFile(directory);
        if (mcpJson.HasFddServer() && !args.Has("force"))
            return await Fail(env, $"{McpJsonFile.FileName} already registers an fdd server. Pass --force to replace it.");

        var fromVariable = env.GetVariable(TokenVariable) is { Length: > 0 };
        var token = (fromVariable ? env.GetVariable(TokenVariable) : env.ReadSecret("Personal access token: "))?.Trim();
        if (string.IsNullOrEmpty(token))
            return await Fail(env, $"No token. Set {TokenVariable}, or type it at the prompt. Your admin makes one with fdd token create.");

        var (me, problem) = await WhoAmI(env, server, token, ct);
        if (me is null)
            return await Fail(env, problem!);

        Directory.CreateDirectory(directory);
        mcpJson.WriteFddHttpServer(server + "/mcp", $"${{{TokenVariable}}}");
        var agents = await TemplateInstaller.AddAgents(directory, chosen ?? [AgentProfile.All[AgentProfile.Default]], ct);
        var templates = await TemplateInstaller.Install(directory, agents, ct);
        var configs = SkillsCommand.WriteAgentConfigs(directory, agents);
        var skillFolders = agents.Select(a => a.SkillsDirectory).Distinct().ToList();
        Directory.CreateDirectory(Path.Combine(directory, "docs", "features", "todo"));
        if (code is not null)
        {
            var codeFiles = await CodeFolder.Connect(directory, code, agents, ct);
            await CodeFolder.EnsureRepository(directory);
            await env.Out.WriteLineAsync($"FDD works from {directory}. Nothing was written into the codebase, {code}. The agent finds it through {string.Join(", ", codeFiles)}.");
        }

        var person = me.Value.GetProperty("person");
        var project = me.Value.GetProperty("project");
        var roles = string.Join(", ", me.Value.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        await env.Out.WriteLineAsync(
            $"""
            Joined {project.GetProperty("name").GetString()} on {server}.

              You        {person.GetProperty("name").GetString()} <{person.GetProperty("email").GetString()}>, roles: {roles}
              Server     registered as "fdd" in {mcpJson.Path}, signing in with ${TokenVariable}
              Agents     {string.Join(", ", agents.Select(a => a.DisplayName))}{(configs.Count > 0 ? $" (also registered in {string.Join(", ", configs)})" : "")}
              Skills     {templates.Installed.Count(p => skillFolders.Any(f => p.StartsWith(f, StringComparison.Ordinal)))} installed in {string.Join(", ", skillFolders)}, {templates.Kept.Count} existing file(s) kept

            """);
        if (!fromVariable)
        {
            await env.Out.WriteLineAsync(
                OperatingSystem.IsWindows()
                    ? $"Your AI agent reads the token from {TokenVariable}. Save it for your account:  setx {TokenVariable} \"<your token>\"  (then open a new terminal)"
                    : $"Your AI agent reads the token from {TokenVariable}. Add to your shell profile:  export {TokenVariable}=<your token>");
        }
        await env.Out.WriteLineAsync(
            $"""
            Restart your AI agent in {(code is null ? "this folder" : directory)} and approve the fdd server when asked.
            {McpJsonFile.FileName} and the other agents' MCP files hold no secrets: commit them, and teammates join by setting their own {TokenVariable}.
            """);
        return 0;
    }

    /// <summary>The server's base url: http(s) only, without a trailing slash or /mcp.</summary>
    internal static string? ServerUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
            return null;
        var text = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return text.EndsWith("/mcp", StringComparison.OrdinalIgnoreCase) ? text[..^4] : text;
    }

    private static async Task<(JsonElement? Me, string? Problem)> WhoAmI(CliEnvironment env, string server, string token, CancellationToken ct)
    {
        using var http = env.CreateHttpClient();
        http.Timeout = TimeSpan.FromSeconds(20);
        using var request = new HttpRequestMessage(HttpMethod.Get, server + "/whoami");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                return (null, "The server did not accept the token: it is wrong, expired or revoked. Ask your admin for a new one.");
            if (!response.IsSuccessStatusCode)
                return (null, $"The server answered {(int)response.StatusCode} {response.ReasonPhrase}. Is {server} an fdd server?");
            var body = await response.Content.ReadAsStringAsync(ct);
            using var json = JsonDocument.Parse(body);
            return (json.RootElement.Clone(), null);
        }
        catch (HttpRequestException e) when (e.InnerException is System.Security.Authentication.AuthenticationException tls)
        {
            return (null, $"This computer does not trust the certificate of {server} ({tls.Message.TrimEnd('.')}). " +
                "The server needs a certificate from your company's or a public authority, for the name in the URL; " +
                "a self-signed one is refused (see docs/team-server.md, step 6).");
        }
        catch (HttpRequestException e)
        {
            return (null, $"Could not reach {server}: {e.Message}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, $"{server} did not answer in time.");
        }
        catch (JsonException)
        {
            return (null, $"{server} did not answer like an fdd server.");
        }
    }

    private static async Task<int> Fail(CliEnvironment env, string problem)
    {
        await env.Error.WriteLineAsync($"fdd join: {problem}");
        return 1;
    }
}
