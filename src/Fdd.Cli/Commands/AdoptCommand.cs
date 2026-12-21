namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd adopt`: the trial is over and FDD stays. Copies the files of a separate FDD folder (`fdd init --code`) into the
/// codebase. The database stays where it is, so all records are kept.
/// </summary>
internal static class AdoptCommand
{
    public const string Help =
        """
        fdd adopt [options]

          For a project that keeps FDD in a folder of its own (fdd init --code): copies the skills, the
          documents and the MCP config into the codebase, so the whole team can use them. Run it in the
          FDD folder.

          Files that exist in the codebase are never overwritten; they are listed for you to merge.
          The database does not move, and the FDD folder is not changed. Nothing is committed.

          --dir <path>    The FDD folder. Default: the current folder.
        """;

    public static async Task<int> Run(CliArgs args, CliEnvironment env, CancellationToken ct)
    {
        var directory = Path.GetFullPath(args["dir"] ?? env.CurrentDirectory);
        if (await TemplateInstaller.ReadCodeFolder(directory, ct) is not { } code)
            return await Fail(env, $"{directory} is not a separate FDD folder (fdd init --code).");
        var source = new McpJsonFile(directory);
        if (!source.HasFddServer())
            return await Fail(env, $"{source.Path} registers no fdd server.");
        if (CodeFolder.Problem(directory, code) is { } problem)
            return await Fail(env, problem);

        var agents = await TemplateInstaller.ReadAgents(directory, ct);
        var kept = new List<string>();
        var copied = 0;
        foreach (var folder in agents.Select(a => a.SkillsDirectory).Distinct().Append("docs"))
        {
            var from = Path.Combine(directory, folder);
            if (!Directory.Exists(from))
                continue;
            foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                var relative = Path.GetRelativePath(directory, file);
                var target = Path.Combine(code, relative);
                if (File.Exists(target))
                {
                    var (here, there) = (await File.ReadAllBytesAsync(file, ct), await File.ReadAllBytesAsync(target, ct));
                    if (TemplateInstaller.Fingerprint(here) != TemplateInstaller.Fingerprint(there))
                        kept.Add(relative);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
                copied++;
            }
        }
        await TemplateInstaller.CopyRecord(directory, code, ct);
        source.CopyFddServerTo(new McpJsonFile(code));
        SkillsCommand.WriteAgentConfigs(code, agents);
        if (source.ReadRuntimeEntry() is { } entry)
            ServerRuntimes.Register(env, code, entry);

        await env.Out.WriteLineAsync($"Copied {copied} file(s) into {code}, and registered the fdd server there.");
        if (kept.Count > 0)
        {
            await env.Out.WriteLineAsync($"Kept {kept.Count} file(s) of the codebase that differ. Merge what you need from {directory}:");
            foreach (var path in kept)
                await env.Out.WriteLineAsync($"  {path}");
        }
        await env.Out.WriteLineAsync(
            $"""
            Next:
              1. Look at the new files (git status), and commit them when the team agrees.
                 {(source.ReadFddUrl() is null ? $"{McpJsonFile.FileName} holds paths of this computer: do not commit it when others work on the code too." : $"{McpJsonFile.FileName} holds no secrets: commit it too.")}
              2. Open your AI agent in {code} from now on.
              3. Delete {directory} when you do not need it. Its git history holds the earlier feature files.
            """);
        return 0;
    }

    private static async Task<int> Fail(CliEnvironment env, string problem)
    {
        await env.Error.WriteLineAsync($"fdd adopt: {problem}");
        return 1;
    }
}
