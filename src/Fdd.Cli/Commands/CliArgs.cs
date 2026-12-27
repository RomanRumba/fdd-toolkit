namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd &lt;command&gt; [--option value] [--flag]`. Small on purpose: the CLI only does init and migrate.
/// </summary>
internal sealed class CliArgs
{
    private static readonly HashSet<string> FlagNames = ["force", "help", "version", "update", "yes", "no-skills", "no-verify", "once", "allow-missing-code"];

    private CliArgs(string? command, string? action, string? target, Dictionary<string, string> options, HashSet<string> flags, List<string> problems)
    {
        Command = command;
        Action = action;
        Target = target;
        Options = options;
        Flags = flags;
        Problems = problems;
    }

    public string? Command { get; }

    /// <summary>The second word, for commands with sub-actions: `fdd connection add`.</summary>
    public string? Action { get; }

    /// <summary>The third word, only for `fdd agent hand-off <feature>`.</summary>
    public string? Target { get; }

    public IReadOnlyDictionary<string, string> Options { get; }
    public IReadOnlySet<string> Flags { get; }
    public IReadOnlyList<string> Problems { get; }

    public string? this[string option] => Options.TryGetValue(option, out var value) ? value : null;

    public bool Has(string flag) => Flags.Contains(flag);

    public static CliArgs Parse(string[] args)
    {
        string? command = null;
        string? action = null;
        string? target = null;
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var problems = new List<string>();

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg is "-h" or "/?")
            {
                flags.Add("help");
                continue;
            }
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (command is null)
                    command = arg.ToLowerInvariant();
                else if (action is null)
                    action = arg.ToLowerInvariant();
                else if (target is null && command == "agent" && action == "hand-off")
                    target = arg;
                else
                    problems.Add($"Unexpected argument \"{arg}\".");
                continue;
            }

            var name = arg[2..];
            string? inlineValue = null;
            if (name.IndexOf('=') is var eq and > 0)
            {
                inlineValue = name[(eq + 1)..];
                name = name[..eq];
            }

            if (FlagNames.Contains(name))
                flags.Add(name);
            else if (inlineValue is not null)
                options[name] = inlineValue;
            else if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                options[name] = args[++i];
            else
                problems.Add($"--{name} needs a value.");
        }

        return new CliArgs(command, action, target, options, flags, problems);
    }
}
