namespace Fdd.Cli.Commands;

/// <summary>
/// Keeps an agent session on its own branch. The session's git runs with hooks of the runner, which refuse a push and a
/// change to each other branch, tag or stash, and then call the hooks of the repository. So the main branch moves only after the
/// runner's own checks. It stops mistakes; it is not a sandbox against a program that wants to get around it.
/// </summary>
internal static class GitGuard
{
    public const string BranchVariable = "FDD_SESSION_BRANCH";

    /// <summary>1: the session reviews or completes code, so its commits hold only the feature file.</summary>
    public const string ReviewedVariable = "FDD_SESSION_REVIEWED";

    private static readonly string[] OtherHooks =
    [
        "applypatch-msg", "pre-applypatch", "post-applypatch", "pre-commit", "pre-merge-commit", "prepare-commit-msg", "commit-msg",
        "post-commit", "pre-rebase", "post-checkout", "post-merge", "post-rewrite",
    ];

    /// <summary>Writes the hooks.</summary>
    public static async Task Prepare(string repository, string agentsDirectory, CancellationToken ct)
    {
        var folder = FolderIn(agentsDirectory);
        // The repository's own hooks: a relative core.hooksPath is relative to the worktree, where git starts a hook.
        var (set, configured) = await Git.Run(repository, "config", "--get", "core.hooksPath");
        var own = Quoted(set == 0 && configured.Length > 0 ? configured
            : Path.GetFullPath((await Git.Run(repository, "rev-parse", "--git-path", "hooks")).Output, repository));
        var common = Quoted(Path.GetFullPath((await Git.Run(repository, "rev-parse", "--git-common-dir")).Output, repository));

        // A session also uses other repositories, such as a test's own one or a clone: nothing is refused there.
        string Script(string hook, string refuse) =>
            $"""
            #!/bin/sh
            here=$(cd "$(git rev-parse --git-common-dir 2>/dev/null)" 2>/dev/null && pwd -P)
            if [ "$here" = "$(cd {common} && pwd -P)" ]; then
            hook={own}/{hook}
            {refuse}
            else
            hook="$here/hooks/{hook}"
            fi
            """.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        const string Call = "[ -x \"$hook\" ] && exec \"$hook\" \"$@\"\nexit 0\n";

        Directory.CreateDirectory(folder);
        foreach (var hook in OtherHooks)
            await Write(folder, hook, Script(hook, ":") + Call, ct);
        await Write(folder, "pre-push", Script("pre-push", "echo 'fdd: an agent session does not push. A human decides that.' >&2\nexit 1") + Call, ct);
        await Write(folder, "reference-transaction", "#!/bin/sh\ninput=$(cat)\n" + Script("reference-transaction",
            $$"""
            if [ "$1" = prepared ]; then
              printf '%s\n' "$input" | while read -r old new ref; do
                case "$ref" in
                  "refs/heads/${{{BranchVariable}}:-none}")
                    [ "${{{ReviewedVariable}}:-}" = 1 ] || continue
                    if git diff --name-only "$old" "$new" | grep -v 'docs/features/[^/]*\.md$' >&2; then
                      echo "fdd: this code was reviewed, so this session changes only the feature file. For a fix, send the feature back with return_to_build." >&2
                      exit 1
                    fi ;;
                  refs/heads/*|refs/tags/*|refs/stash)
                    echo "fdd: an agent session changes only its own branch, not $ref." >&2
                    exit 1 ;;
                esac
              done || exit 1
            fi
            """) + "[ -x \"$hook\" ] && { printf '%s\\n' \"$input\" | \"$hook\" \"$@\"; exit $?; }\nexit 0\n", ct);

    }

    private static string FolderIn(string agentsDirectory) => Path.Combine(agentsDirectory, "hooks");

    /// <summary>The variables that make a session use the hooks. No branch: it may change none.</summary>
    public static IReadOnlyDictionary<string, string> Variables(string agentsDirectory, string? branch, bool reviewed) =>
        new Dictionary<string, string>
        {
            ["GIT_CONFIG_COUNT"] = "1",
            ["GIT_CONFIG_KEY_0"] = "core.hooksPath",
            ["GIT_CONFIG_VALUE_0"] = FolderIn(agentsDirectory).Replace('\\', '/'),
            [BranchVariable] = branch ?? "none",
            [ReviewedVariable] = reviewed ? "1" : "",
        };

    private static string Quoted(string path) => "'" + path.Replace('\\', '/').Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    private static async Task Write(string folder, string name, string script, CancellationToken ct)
    {
        var path = Path.Combine(folder, name);
        if (File.Exists(path) && await File.ReadAllTextAsync(path, ct) == script)
            return;
        await File.WriteAllTextAsync(path, script, ct);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
