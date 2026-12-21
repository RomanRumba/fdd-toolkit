using Fdd.Cli.Commands;

namespace Fdd.Cli.Tests;

/// <summary>A setup that `fdd agent ready` accepts: every required section filled in, a model and a decision record.</summary>
internal static class ReadySetup
{
    public static async Task Write(string projectDirectory, CancellationToken ct)
    {
        var docs = Path.Combine(projectDirectory, "docs");
        Directory.CreateDirectory(Path.Combine(docs, "decisions"));
        foreach (var (file, sections) in SetupReadiness.Required)
        {
            await File.WriteAllTextAsync(Path.Combine(docs, file),
                $"# {file}\n\n" + string.Join("\n", sections.Select(s => $"## {s}\n\n- What the project does for {s}.\n")), ct);
        }
        await File.WriteAllTextAsync(Path.Combine(docs, SetupReadiness.DomainModel), "# Domain model\n\n```mermaid\nclassDiagram\n  class Sale\n```\n", ct);
        await File.WriteAllTextAsync(Path.Combine(docs, "decisions", "0001-architecture.md"), "# Vertical slices\n", ct);
    }

    /// <summary>Writes the setup and commits it with the instructions files, as a human does before /vision.</summary>
    public static async Task Commit(string projectDirectory, CancellationToken ct, params string[] gitOptions)
    {
        await Write(projectDirectory, ct);
        var files = new[] { "docs", "CLAUDE.md", "AGENTS.md" }.Where(f => Path.Exists(Path.Combine(projectDirectory, f))).ToArray();
        Assert.Equal(0, (await Git.Run(projectDirectory, ["add", "--", .. files])).ExitCode);
        var commit = await Git.Run(projectDirectory, [.. gitOptions, "commit", "-m", "Setup"]);
        Assert.True(commit.ExitCode == 0, commit.Output);
    }
}
