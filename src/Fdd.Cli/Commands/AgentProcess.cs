using System.Diagnostics;
using System.Text;

namespace Fdd.Cli.Commands;

/// <summary>One agent session to run: the command line, where, where its output goes, and how long it may take.</summary>
/// <param name="Environment">Variables the session gets in addition to the runner's own, such as the agent's token.</param>
internal sealed record AgentSession(
    IReadOnlyList<string> Command, string WorkingDirectory, string LogPath, TimeSpan Timeout,
    IReadOnlyDictionary<string, string>? Environment = null);

/// <summary>Runs an agent session as a process, with its output in a log file, and stops it when it runs out of time.</summary>
internal static class AgentProcess
{
    public static async Task<int?> Run(AgentSession session, CliEnvironment env, CancellationToken ct)
    {
        var executable = Path.IsPathRooted(session.Command[0]) ? session.Command[0] : env.FindOnPath(session.Command[0]);
        if (executable is null)
            throw new FileNotFoundException($"\"{session.Command[0]}\" is not on the PATH. Install it, or give another command with --command.");

        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = session.WorkingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var arg in session.Command.Skip(1))
            start.ArgumentList.Add(arg);
        foreach (var (name, value) in session.Environment ?? new Dictionary<string, string>())
            start.Environment[name] = value;

        Directory.CreateDirectory(Path.GetDirectoryName(session.LogPath)!);
        await using var log = new StreamWriter(session.LogPath, append: true, Encoding.UTF8) { AutoFlush = true };
        var gate = new object();
        void Write(string? line)
        {
            if (line is null)
                return;
            lock (gate)
                log.WriteLine(line);
        }

        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) => Write(e.Data);
        process.ErrorDataReceived += (_, e) => Write(e.Data);
        process.Start();
        process.StandardInput.Close(); // nobody answers: the session must not wait for input
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(session.Timeout);
        try
        {
            await process.WaitForExitAsync(limit.Token);
            process.WaitForExit(); // let the output handlers finish
            return process.ExitCode;
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Write($"fdd agent run: stopped after {session.Timeout.TotalMinutes:0} minutes.");
            if (ct.IsCancellationRequested)
                throw;
            return null;
        }
    }
}

/// <summary>Small git calls for the runner.</summary>
internal static class Git
{
    /// <summary>What git prints; its warnings and errors only when it fails, so nobody reads a warning as a file name.</summary>
    public static async Task<(int ExitCode, string Output)> Run(string directory, params string[] args)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in args)
            start.ArgumentList.Add(arg);
        using var git = Process.Start(start) ?? throw new InvalidOperationException("git did not start.");
        var output = git.StandardOutput.ReadToEndAsync();
        var error = git.StandardError.ReadToEndAsync();
        await git.WaitForExitAsync();
        return (git.ExitCode, ((await output) + (git.ExitCode == 0 ? "" : await error)).Trim());
    }
}
