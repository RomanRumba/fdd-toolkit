namespace Fdd.Cli.Commands;

/// <summary>
/// How the runner gives each agent session the fdd server, acting as the agent: a config file in the agents folder
/// (named on the command line or by an environment variable), command-line options, or a file in the worktree that
/// git ignores. The token is only ever in the session's environment.
/// </summary>
internal sealed class SessionSetup
{
    /// <summary>The config file for {mcpConfig}, or null.</summary>
    public string? ConfigFile { get; private init; }

    /// <summary>The options for {mcpOptions}.</summary>
    public IReadOnlyList<string> Options { get; private init; } = [];

    /// <summary>The session's own environment variables: the token (team mode) and the config file's variable.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; private init; } = new Dictionary<string, string>();

    /// <summary>Paths in the worktree that are not the agent's work: the skills folder and the agent's MCP file.</summary>
    public IReadOnlyList<string> Ignored { get; private init; } = [];

    public static async Task<SessionSetup> Prepare(
        AgentProfile profile, IAgentQueue queue, string agentsDirectory, string agentSlug, CancellationToken ct)
    {
        var environment = new Dictionary<string, string>(queue.SessionEnvironment);
        string? configFile = null;
        IReadOnlyList<string> options = [];
        switch (profile.SessionMcp)
        {
            case SessionMcp.ConfigFileArgument or SessionMcp.ConfigFileVariable:
                var extension = profile.SessionFormat == McpFormat.Codex ? "toml" : "json";
                configFile = Path.Combine(agentsDirectory, $"mcp-{agentSlug}-{profile.Name}.{extension}");
                await File.WriteAllTextAsync(configFile, McpConfigs.Render(profile.SessionFormat, queue.SessionServer), ct);
                if (profile.ConfigVariable is { } variable)
                    environment[variable] = configFile;
                break;
            case SessionMcp.CommandLineOptions:
                options = McpConfigs.CodexOptions(queue.SessionServer);
                break;
        }

        var topFolder = profile.SkillsDirectory.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
        List<string> ignored = [topFolder];
        if (profile.SessionMcp == SessionMcp.ProjectFile)
            ignored.Add(McpConfigs.ProjectFile(profile.SessionFormat).Replace('\\', '/'));
        return new SessionSetup { ConfigFile = configFile, Options = options, Environment = environment, Ignored = ignored };
    }

    /// <summary>
    /// Writes the agent's project MCP file into the worktree, acting as the agent, so the agent reads it. A tracked
    /// file is marked skip-worktree in this worktree's own index, so git does not see the change. Returns the path of
    /// an untracked file, which the runner deletes after the session (an exclude rule would be shared with every
    /// worktree and with the main folder); null for a tracked file.
    /// </summary>
    public static async Task<string?> WriteIntoWorktree(
        AgentProfile profile, McpServerSpec server, string worktree, string workingDirectory, SemaphoreSlim gitGate, CancellationToken ct)
    {
        var path = Path.Combine(workingDirectory, McpConfigs.ProjectFile(profile.SessionFormat));
        McpConfigs.WriteProjectFile(workingDirectory, profile.SessionFormat, server);
        var file = Path.GetRelativePath(worktree, path).Replace('\\', '/');

        await gitGate.WaitAsync(ct);
        try
        {
            if ((await Git.Run(worktree, "ls-files", "--error-unmatch", "--", file)).ExitCode != 0)
                return path;
            await Git.Run(worktree, "update-index", "--skip-worktree", "--", file);
            return null;
        }
        finally
        {
            gitGate.Release();
        }
    }
}
