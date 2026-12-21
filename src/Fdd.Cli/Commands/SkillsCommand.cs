namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd skills`: installs skill files and setup documents that are missing. With --update, also brings the files
/// nobody changed to this version, and writes the new version next to files someone changed.
/// </summary>
internal static class SkillsCommand
{
    public const string Help =
        """
        fdd skills [options]

          Installs the toolkit's skill files and setup documents that this project does not have yet.
          Existing files are not changed: you own them.

          --update        Also bring existing files to this version of the toolkit: a file nobody changed
                          since it was installed is replaced; a file someone changed is kept, and the new
                          version is written next to it as <file>.new, for you to merge and then delete.
                          Setup documents you filled in are kept as they are.
          --agent <a,b>   The AI agents to install skills for and register the fdd server with, added to the
                          ones the project already uses: claude, codex, gemini, copilot, cursor, opencode.
                          Default: the agents the project uses (claude when none is recorded).
          --dir <path>    The project folder. Default: the current folder.

          What was installed is recorded in .fdd-templates.json; commit it with the skill files.
        """;

    public static async Task<int> Run(CliArgs args, CliEnvironment env, CancellationToken ct)
    {
        var directory = Path.GetFullPath(args["dir"] ?? env.CurrentDirectory);
        if (!Directory.Exists(directory))
        {
            await env.Error.WriteLineAsync($"fdd skills: the folder {directory} does not exist.");
            return 1;
        }
        if (!TryGetAgents(args, env, out var given))
            return 1;
        var agents = given is null
            ? await TemplateInstaller.ReadAgents(directory, ct)
            : await TemplateInstaller.AddAgents(directory, given, ct);

        if (args.Has("update"))
            await Print(await TemplateInstaller.Update(directory, agents, ct), env);
        else
            await Print(await TemplateInstaller.Install(directory, agents, ct), env);
        await PrintConfigs(WriteAgentConfigs(directory, agents), env);
        if (await CodeFolder.Refresh(directory, agents, ct) is { Count: > 0 } files)
            await env.Out.WriteLineAsync($"The code is in {await TemplateInstaller.ReadCodeFolder(directory, ct)}: updated {string.Join(", ", files)}.");
        return 0;
    }

    /// <summary>The agents named with --agent (a comma-separated list), or null when none was named.</summary>
    internal static bool TryGetAgents(CliArgs args, CliEnvironment env, out IReadOnlyList<AgentProfile>? agents)
    {
        agents = null;
        if ((args["agent"] ?? args["agents"]) is not { } list)
            return true;
        var (parsed, problem) = AgentProfile.Parse(list);
        if (parsed is null)
        {
            env.Error.WriteLine($"fdd: {problem}");
            return false;
        }
        agents = parsed;
        return true;
    }

    /// <summary>
    /// Writes the fdd server from .mcp.json into the project MCP config of each agent that does not read .mcp.json.
    /// .mcp.json stays the record that fdd update and fdd agent run read. Returns the files written.
    /// </summary>
    internal static IReadOnlyList<string> WriteAgentConfigs(string directory, IReadOnlyList<AgentProfile> agents)
    {
        if (new McpJsonFile(directory).ReadFddSpec() is not { } server)
            return [];
        var written = new List<string>();
        foreach (var format in agents.Select(a => a.ProjectFormat).Where(f => f != McpFormat.Claude).Distinct())
        {
            McpConfigs.WriteProjectFile(directory, format, server);
            written.Add(McpConfigs.ProjectFile(format));
        }
        return written;
    }

    private static async Task PrintConfigs(IReadOnlyList<string> files, CliEnvironment env)
    {
        if (files.Count > 0)
            await env.Out.WriteLineAsync($"Registered the fdd server for the other agents in: {string.Join(", ", files)}.");
    }

    internal static async Task Print(InstallReport report, CliEnvironment env)
    {
        if (report.Installed.Count == 0)
        {
            await env.Out.WriteLineAsync("All skill files and setup documents are already in place. To bring them to this version: fdd skills --update");
            return;
        }
        await env.Out.WriteLineAsync($"Installed {report.Installed.Count} file(s):");
        foreach (var path in report.Installed)
            await env.Out.WriteLineAsync($"  {path}");
        if (report.Kept.Count > 0)
            await env.Out.WriteLineAsync($"Kept {report.Kept.Count} existing file(s) unchanged. To bring them to this version: fdd skills --update");
    }

    private static async Task Print(UpdateReport report, CliEnvironment env)
    {
        async Task List(string heading, IReadOnlyList<string> paths)
        {
            if (paths.Count == 0)
                return;
            await env.Out.WriteLineAsync(heading);
            foreach (var path in paths)
                await env.Out.WriteLineAsync($"  {path}");
        }

        await List($"Added {report.Added.Count} new file(s):", report.Added);
        await List($"Updated {report.Updated.Count} file(s) nobody had changed:", report.Updated);
        await List($"Kept {report.KeptChanged.Count} file(s) you changed; the new version is next to each as {TemplateInstaller.NewVersionExtension}:", report.KeptChanged);
        await List($"Kept {report.KeptUnknown.Count} file(s) installed before fdd recorded its files, so it cannot tell whether you changed them; the new version is next to each as {TemplateInstaller.NewVersionExtension}:", report.KeptUnknown);
        await List($"Kept {report.KeptFilledIn.Count} setup document(s) that differ from the new template (your own text, or an older template); setup documents are yours, so they are never replaced:", report.KeptFilledIn);
        await env.Out.WriteLineAsync($"{report.UpToDate} file(s) were already up to date.");
        if (report.KeptChanged.Count + report.KeptUnknown.Count > 0)
            await env.Out.WriteLineAsync(
                $"For each {TemplateInstaller.NewVersionExtension} file: merge what you want from it into the file next to it, then delete it. " +
                $"If you never changed the file, simply replace the file with its {TemplateInstaller.NewVersionExtension}.");
    }
}
