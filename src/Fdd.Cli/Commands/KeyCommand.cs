using Fdd.Core.Security;

namespace Fdd.Cli.Commands;

/// <summary>`fdd key`: creates an encryption key for connection credentials and says how to set it.</summary>
internal static class KeyCommand
{
    public const string Help =
        """
        fdd key

          Creates a new random key for encrypting connection credentials, and shows how to set it.
          The key is never stored by the toolkit. Keep it safe: without it, stored credentials cannot be
          read, and replacing it means entering every connection's secret again (fdd connection secret).
        """;

    public static async Task<int> Run(CliEnvironment env)
    {
        var key = EnvironmentKeyProvider.NewKey();
        var existing = Environment.GetEnvironmentVariable(EnvironmentKeyProvider.Variable);

        await env.Out.WriteLineAsync(
            $"""
            A new encryption key:

              {key}

            Set it for your user account, so both fdd and the fdd server (started by your agent) see it:

              Windows (PowerShell):  [Environment]::SetEnvironmentVariable("{EnvironmentKeyProvider.Variable}", "{key}", "User")
              macOS / Linux:         add  export {EnvironmentKeyProvider.Variable}="{key}"  to your shell profile

            Then restart your terminal and your agent. On a server, set it in the service's environment.
            """);
        if (!string.IsNullOrEmpty(existing))
            await env.Out.WriteLineAsync(
                $"{EnvironmentKeyProvider.Variable} is already set. Replacing it makes stored credentials unreadable until each is entered again.");
        return 0;
    }
}
