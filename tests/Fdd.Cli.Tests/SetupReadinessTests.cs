using Fdd.Cli.Commands;

namespace Fdd.Cli.Tests;

/// <summary>`fdd agent ready`: the setup that agents need before they work alone.</summary>
public sealed class SetupReadinessTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly string[] Sam = ["-c", "user.name=Sam", "-c", "user.email=sam@example.test"];

    private readonly CliTestBed _bed = new();

    private string Docs => Path.Combine(_bed.ProjectDirectory, "docs");

    public async ValueTask InitializeAsync()
    {
        Assert.Equal(0, await _bed.Run("init", "--preset", "solo"));
        Assert.Equal(0, (await Git.Run(_bed.ProjectDirectory, "init", "-b", "main")).ExitCode);
        Assert.Equal(0, (await Git.Run(_bed.ProjectDirectory, [.. Sam, "commit", "--allow-empty", "-m", "Start"])).ExitCode);
    }

    public ValueTask DisposeAsync()
    {
        _bed.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task The_templates_from_fdd_init_are_not_ready_and_each_gap_is_named()
    {
        Assert.Equal(1, await _bed.Run("agent", "ready"));

        var output = _bed.Out.ToString();
        Assert.Contains("/setup-project", output);
        Assert.Contains("docs/hosting-stack.md: \"Environments\" is still the template.", output);
        Assert.Contains("docs/coding-rules.md: \"Enforced by tools\" is still the template.", output);
        Assert.Contains("docs/restrictions.md: \"Security and private data\" is still the template.", output);
        Assert.Contains("docs/domain-model.md has no classes", output);
        Assert.Contains("docs/decisions/ has no decision record", output);
        Assert.Contains("not committed", output);
    }

    [Fact]
    public async Task A_filled_in_and_committed_setup_is_ready_until_a_document_changes_or_loses_a_section()
    {
        await ReadySetup.Commit(_bed.ProjectDirectory, Ct, Sam);
        Assert.Equal(0, await _bed.Run("agent", "ready"));
        Assert.Contains("ready for agents", _bed.Out.ToString());

        await File.AppendAllTextAsync(Path.Combine(Docs, "hosting-stack.md"), "\nA new region.\n", Ct);
        Assert.Equal(1, await _bed.Run("agent", "ready"));
        Assert.Contains("not committed", _bed.Out.ToString());
        Assert.Contains("docs/hosting-stack.md", _bed.Out.ToString());

        await File.WriteAllTextAsync(Path.Combine(Docs, "restrictions.md"), "# Restrictions\n\n- No new packages.\n", Ct);
        Assert.Equal(0, (await Git.Run(_bed.ProjectDirectory, "add", "docs")).ExitCode);
        Assert.Equal(0, (await Git.Run(_bed.ProjectDirectory, [.. Sam, "commit", "-m", "Old restrictions"])).ExitCode);
        Assert.Equal(1, await _bed.Run("agent", "ready"));
        Assert.Contains("docs/restrictions.md has no section \"## Security and private data\".", _bed.Out.ToString());
    }

    [Fact]
    public void A_section_with_only_comments_and_empty_list_marks_is_the_template()
    {
        var sections = SetupReadiness.Sections("# Doc\n\n## Empty\n\n<!-- fill\nthis in -->\n- \n- <!-- an example -->\n\n## Filled\n\n- Azure, West Europe.\n");

        Assert.False(SetupReadiness.HasText(sections["Empty"]));
        Assert.True(SetupReadiness.HasText(sections["filled"]));
        Assert.False(SetupReadiness.HasClasses("```mermaid\nclassDiagram\n```"));
        Assert.True(SetupReadiness.HasClasses("```mermaid\nclassDiagram\n  Sale --> Product\n```"));
    }
}
