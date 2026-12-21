using System.Reflection;
using System.Text.RegularExpressions;
using Fdd.Cli.Commands;
using ModelContextProtocol.Server;

namespace Fdd.Cli.Tests;

public sealed partial class TemplateTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly CliTestBed _bed = new();

    public void Dispose() => _bed.Dispose();

    [Fact]
    public void The_templates_are_embedded()
    {
        Assert.Contains("skills/new-feature/SKILL.md", TemplateInstaller.Templates);
        Assert.Contains("skills/grill-me/SKILL.md", TemplateInstaller.Templates);
        Assert.Contains("skills/approve-feature/SKILL.md", TemplateInstaller.Templates);
        Assert.Contains("docs/project-description.md", TemplateInstaller.Templates);
        Assert.Equal(38, TemplateInstaller.Templates.Count);
    }

    [Fact]
    public async Task Init_installs_skills_for_claude_and_the_setup_documents()
    {
        Assert.Equal(0, await _bed.Run("init"));

        Assert.True(File.Exists(Path.Combine(_bed.ProjectDirectory, ".claude", "skills", "new-feature", "SKILL.md")));
        Assert.True(File.Exists(Path.Combine(_bed.ProjectDirectory, "docs", "project-description.md")));
        Assert.True(File.Exists(Path.Combine(_bed.ProjectDirectory, "docs", "domain-model.md")));
        Assert.Contains("/setup-project", _bed.Out.ToString());
    }

    [Fact]
    public async Task Files_the_user_already_has_are_never_overwritten()
    {
        var mine = Path.Combine(_bed.ProjectDirectory, ".claude", "skills", "new-feature", "SKILL.md");
        Directory.CreateDirectory(Path.GetDirectoryName(mine)!);
        await File.WriteAllTextAsync(mine, "my own version", Ct);

        Assert.Equal(0, await _bed.Run("init"));

        Assert.Equal("my own version", await File.ReadAllTextAsync(mine, Ct));
        Assert.Contains("1 existing file(s) kept", _bed.Out.ToString());
    }

    [Fact]
    public async Task The_skills_command_installs_only_what_is_missing()
    {
        Assert.Equal(0, await _bed.Run("skills"));
        Assert.Contains($"Installed {TemplateInstaller.Templates.Count} file(s)", _bed.Out.ToString());

        File.Delete(Path.Combine(_bed.ProjectDirectory, ".claude", "skills", "grill-me", "SKILL.md"));
        Assert.Equal(0, await _bed.Run("skills"));
        Assert.Contains("Installed 1 file(s)", _bed.Out.ToString());

        Assert.Equal(0, await _bed.Run("skills"));
        Assert.Contains("already in place", _bed.Out.ToString());
    }

    private string Skill(string name) => Path.Combine(_bed.ProjectDirectory, ".claude", "skills", name, "SKILL.md");

    private string RecordPath => Path.Combine(_bed.ProjectDirectory, TemplateInstaller.RecordFile);

    /// <summary>Makes a file look as an older toolkit left it: other content, recorded as installed that way.</summary>
    private async Task OlderVersionOf(string path, string content)
    {
        await File.WriteAllTextAsync(path, content, Ct);
        var record = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(RecordPath, Ct))!;
        var key = Path.GetRelativePath(_bed.ProjectDirectory, path).Replace('\\', '/');
        record["files"]![key] = TemplateInstaller.Fingerprint(System.Text.Encoding.UTF8.GetBytes(content));
        await File.WriteAllTextAsync(RecordPath, record.ToJsonString(), Ct);
    }

    [Fact]
    public async Task Installing_records_a_fingerprint_of_every_file()
    {
        Assert.Equal(0, await _bed.Run("init"));

        var files = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(RecordPath, Ct))!["files"]!.AsObject();
        Assert.Equal(TemplateInstaller.Templates.Count, files.Count);
        Assert.Contains(".claude/skills/plan/SKILL.md", files.Select(f => f.Key));
    }

    [Fact]
    public async Task An_update_replaces_a_file_nobody_changed_and_adds_a_missing_one()
    {
        await _bed.Run("init");
        var current = await File.ReadAllTextAsync(Skill("plan"), Ct);
        await OlderVersionOf(Skill("plan"), "# an older plan skill\n");
        File.Delete(Skill("progress"));

        Assert.Equal(0, await _bed.Run("skills", "--update"));

        Assert.Equal(current, await File.ReadAllTextAsync(Skill("plan"), Ct));
        Assert.True(File.Exists(Skill("progress")));
        Assert.False(File.Exists(Skill("plan") + TemplateInstaller.NewVersionExtension));
        Assert.Contains("Updated 1 file(s) nobody had changed", _bed.Out.ToString());
        Assert.Contains("Added 1 new file(s)", _bed.Out.ToString());
    }

    [Fact]
    public async Task A_file_someone_changed_is_kept_with_the_new_version_next_to_it_until_merged()
    {
        await _bed.Run("init");
        var current = await File.ReadAllTextAsync(Skill("plan"), Ct);
        await OlderVersionOf(Skill("plan"), "# an older plan skill\n");
        await File.WriteAllTextAsync(Skill("plan"), "# an older plan skill\n\nOur own rule: plan on Mondays.\n", Ct);

        await _bed.Run("skills", "--update");

        Assert.Contains("Our own rule", await File.ReadAllTextAsync(Skill("plan"), Ct));
        Assert.Equal(current, await File.ReadAllTextAsync(Skill("plan") + TemplateInstaller.NewVersionExtension, Ct));
        Assert.Contains("you changed", _bed.Out.ToString());

        // The user merges by taking the new version; the next update sees it is current and removes the .new.
        File.Copy(Skill("plan") + TemplateInstaller.NewVersionExtension, Skill("plan"), overwrite: true);
        await _bed.Run("skills", "--update");
        Assert.False(File.Exists(Skill("plan") + TemplateInstaller.NewVersionExtension));
        Assert.Contains("already up to date", _bed.Out.ToString());
    }

    [Fact]
    public async Task Files_from_before_the_record_are_kept_because_nobody_can_tell_whether_they_were_changed()
    {
        await _bed.Run("init");
        File.Delete(RecordPath);
        await File.WriteAllTextAsync(Skill("plan"), "# an older plan skill\n", Ct);

        await _bed.Run("skills", "--update");

        Assert.Equal("# an older plan skill\n", await File.ReadAllTextAsync(Skill("plan"), Ct));
        Assert.True(File.Exists(Skill("plan") + TemplateInstaller.NewVersionExtension));
        Assert.Contains("installed before fdd recorded its files", _bed.Out.ToString());
        Assert.True(File.Exists(RecordPath)); // from now on the record exists
    }

    [Fact]
    public async Task Line_endings_changed_by_a_checkout_are_not_a_change()
    {
        await _bed.Run("init");
        var crlf = (await File.ReadAllTextAsync(Skill("plan"), Ct)).Replace("\r\n", "\n").Replace("\n", "\r\n");
        await File.WriteAllTextAsync(Skill("plan"), crlf, Ct);

        await _bed.Run("skills", "--update");

        Assert.False(File.Exists(Skill("plan") + TemplateInstaller.NewVersionExtension));
        Assert.Contains($"{TemplateInstaller.Templates.Count} file(s) were already up to date", _bed.Out.ToString());
    }

    [Fact]
    public async Task A_setup_document_someone_filled_in_is_kept_without_a_new_copy()
    {
        await _bed.Run("init");
        var description = Path.Combine(_bed.ProjectDirectory, "docs", "project-description.md");
        await File.WriteAllTextAsync(description, "# Our shop\n\nWe sell flowers.\n", Ct);

        await _bed.Run("skills", "--update");

        Assert.Equal("# Our shop\n\nWe sell flowers.\n", await File.ReadAllTextAsync(description, Ct));
        Assert.False(File.Exists(description + TemplateInstaller.NewVersionExtension));
        Assert.Contains("setup document(s) that differ from the new template", _bed.Out.ToString());
    }

    [Fact]
    public async Task An_unknown_agent_is_refused()
    {
        Assert.Equal(1, await _bed.Run("skills", "--agent", "claude,notepad"));
        Assert.Contains("unknown agent \"notepad\"", _bed.Error.ToString());
        Assert.Contains("Supported: claude, codex, gemini, copilot, cursor, opencode", _bed.Error.ToString());
    }

    [Theory]
    [MemberData(nameof(Skills))]
    public void Every_skill_has_a_name_matching_its_folder_and_a_description(string template)
    {
        var text = ReadTemplate(template);
        var folder = template.Split('/')[1];

        Assert.StartsWith("---", text);
        Assert.Matches($@"(?m)^name: {Regex.Escape(folder)}\s*$", text);
        Assert.Matches(@"(?m)^description: .{40,}$", text);
    }

    [Theory]
    [MemberData(nameof(Skills))]
    public void Every_tool_a_skill_names_exists_on_the_server(string template)
    {
        var tools = typeof(Fdd.Mcp.Tools.WorkItemTools).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods())
            .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .OfType<string>()
            .ToHashSet();

        var named = ToolName().Matches(ReadTemplate(template)).Select(m => m.Groups[1].Value)
            .Where(n => n.Contains('_'))
            .Distinct();

        Assert.All(named, n => Assert.True(tools.Contains(n), $"{template} names `{n}`, which is not an fdd tool."));
    }

    [Theory]
    [MemberData(nameof(Skills))]
    public void Every_mermaid_example_in_a_skill_imports_without_warnings(string template)
    {
        // An agent copies the examples, so a broken one would be imported with warnings in every project.
        foreach (Match example in MermaidExample().Matches(ReadTemplate(template)))
        {
            var model = Fdd.Core.DomainModel.MermaidParser.Parse(example.Groups["diagram"].Value);
            Assert.True(model.Warnings.Count == 0, $"{template}: {string.Join("; ", model.Warnings)}");
            Assert.NotEmpty(model.Classes);
        }
    }

    [GeneratedRegex(@"```mermaid\r?\n(?<diagram>.*?)```", RegexOptions.Singleline)]
    private static partial Regex MermaidExample();

    public static TheoryData<string> Skills() =>
        new(TemplateInstaller.Templates.Where(t => t.StartsWith("skills/", StringComparison.Ordinal)));

    private static string ReadTemplate(string template)
    {
        var assembly = typeof(TemplateInstaller).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(n => n.Replace('\\', '/') == "fdd-templates/" + template);
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
        return reader.ReadToEnd();
    }

    /// <summary>Backticked snake_case words, the way skills refer to tools.</summary>
    [GeneratedRegex(@"`([a-z]+(?:_[a-z]+)+)`")]
    private static partial Regex ToolName();
}
