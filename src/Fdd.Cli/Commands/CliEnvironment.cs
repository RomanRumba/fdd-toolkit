using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Commands;

/// <summary>What the commands read from and write to outside their arguments, so tests can replace it.</summary>
internal sealed record CliEnvironment(
    TextWriter Out,
    TextWriter Error,
    string CurrentDirectory,
    string DataRoot,
    string ToolDirectory,
    Func<string, string?> GitConfig,
    Func<string, string?>? SecretReader = null,
    Action<IServiceCollection>? ConfigureServices = null,
    Func<string, string?>? PathLookup = null,
    Func<string, string?>? EnvironmentVariable = null,
    Func<HttpMessageHandler>? HttpHandler = null,
    Func<AgentSession, CancellationToken, Task<int?>>? AgentSessionRunner = null,
    Func<string, CancellationToken, Task<(ServerRuntime? Runtime, string? Problem)>>? RuntimeInstaller = null,
    Func<TimeSpan, CancellationToken, Task>? Waiter = null)
{
    /// <summary>Runs one agent session to its end: its exit code, or null when it ran out of time and was stopped.</summary>
    public Task<int?> RunAgentSession(AgentSession session, CancellationToken ct) =>
        AgentSessionRunner is { } runner ? runner(session, ct) : AgentProcess.Run(session, this, ct);

    /// <summary>Waits before the next look for work.</summary>
    public Task Wait(TimeSpan time, CancellationToken ct) => Waiter is { } waiter ? waiter(time, ct) : Task.Delay(time, ct);

    /// <summary>The full path of a command on the PATH (such as an installed dotnet tool), or null.</summary>
    public string? FindOnPath(string command) => (PathLookup ?? SearchPath)(command);

    public string? GetVariable(string name) => EnvironmentVariable?.Invoke(name);

    /// <summary>An HTTP client for talking to a team server.</summary>
    public HttpClient CreateHttpClient() => HttpHandler is { } handler ? new HttpClient(handler(), disposeHandler: true) : new HttpClient();

    private static string? SearchPath(string command)
    {
        var names = OperatingSystem.IsWindows() ? new[] { command + ".exe", command + ".cmd" } : new[] { command };
        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in names)
            {
                var candidate = Path.Combine(folder.Trim(), name);
                if (File.Exists(candidate))
                    return candidate;
            }
        }
        return null;
    }

    public static CliEnvironment Real() => new(
        Console.Out,
        Console.Error,
        Directory.GetCurrentDirectory(),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "fdd"),
        AppContext.BaseDirectory,
        ReadGitConfig,
        ReadSecretFromConsole,
        ConfigureServices: null,
        PathLookup: null,
        EnvironmentVariable: Environment.GetEnvironmentVariable,
        HttpHandler: null);

    /// <summary>Asks for a secret without showing it. From a pipe (scripts), reads one line.</summary>
    public string? ReadSecret(string prompt) => (SecretReader ?? ReadSecretFromConsole)(prompt);

    private static string? ReadSecretFromConsole(string prompt)
    {
        if (Console.IsInputRedirected)
            return Console.In.ReadLine();

        Console.Error.Write(prompt);
        var secret = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
                break;
            if (key.Key == ConsoleKey.Backspace)
            {
                if (secret.Length > 0)
                    secret.Length--;
                continue;
            }
            if (!char.IsControl(key.KeyChar))
                secret.Append(key.KeyChar);
        }
        Console.Error.WriteLine();
        return secret.ToString();
    }

    public string ServerExecutable => Path.Combine(ToolDirectory, OperatingSystem.IsWindows() ? "fdd-mcp.exe" : "fdd-mcp");

    private static string? ReadGitConfig(string key)
    {
        try
        {
            using var git = Process.Start(new ProcessStartInfo("git", ["config", "--get", key])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            });
            if (git is null)
                return null;
            var value = git.StandardOutput.ReadToEnd().Trim();
            git.WaitForExit();
            return git.ExitCode == 0 && value.Length > 0 ? value : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null; // git is not installed
        }
    }
}
