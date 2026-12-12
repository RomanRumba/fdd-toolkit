using Fdd.Cli.Commands;
using Fdd.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fdd.Cli.Tests;

/// <summary>
/// A throwaway project folder, data folder and tool folder (with a stand-in fdd-mcp), and captured output.
/// </summary>
internal sealed class CliTestBed : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fdd-cli-tests", Guid.NewGuid().ToString("N"));

    public CliTestBed(string projectFolderName = "shop")
    {
        ProjectDirectory = Path.Combine(_root, projectFolderName);
        DataRoot = Path.Combine(_root, "data");
        ToolDirectory = Path.Combine(_root, "tools");
        Directory.CreateDirectory(ProjectDirectory);
        Directory.CreateDirectory(ToolDirectory);
        File.WriteAllText(Path.Combine(ToolDirectory, OperatingSystem.IsWindows() ? "fdd-mcp.exe" : "fdd-mcp"), "stand-in");
    }

    public string ProjectDirectory { get; }
    public string DataRoot { get; }
    public string ToolDirectory { get; }
    public Dictionary<string, string> Git { get; } = new()
    {
        ["user.name"] = "Sam Solo",
        ["user.email"] = "sam@example.test",
    };

    /// <summary>Where an installed fdd-mcp tool is on the PATH; null as if it were not installed.</summary>
    public string? InstalledServer { get; set; }

    /// <summary>What the hidden prompt returns.</summary>
    public string? Secret { get; set; }

    public List<string> Prompts { get; } = [];

    /// <summary>Environment variables the CLI sees (FDD_TOKEN, FDD_DB).</summary>
    public Dictionary<string, string> Variables { get; } = [];

    /// <summary>Where HTTP calls go, e.g. a test server; null for the real network.</summary>
    public Func<HttpMessageHandler>? HttpHandler { get; set; }

    /// <summary>The encryption key the CLI sees; null as if FDD_ENCRYPTION_KEY were not set.</summary>
    public byte[]? EncryptionKey { get; set; } = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);

    private sealed class TestKey(byte[]? key) : IEncryptionKeyProvider
    {
        public byte[]? GetKey() => key;
    }

    public StringWriter Out { get; private set; } = new();
    public StringWriter Error { get; private set; } = new();

    public string McpJsonPath => Path.Combine(ProjectDirectory, ".mcp.json");

    public async Task<int> Run(params string[] args)
    {
        Out = new StringWriter();
        Error = new StringWriter();
        var env = new CliEnvironment(Out, Error, ProjectDirectory, DataRoot, ToolDirectory,
            key => Git.TryGetValue(key, out var value) ? value : null,
            prompt =>
            {
                Prompts.Add(prompt);
                return Secret;
            },
            services => services.Replace(ServiceDescriptor.Singleton<IEncryptionKeyProvider>(new TestKey(EncryptionKey))),
            command => command == "fdd-mcp" ? InstalledServer : null,
            name => Variables.TryGetValue(name, out var value) ? value : null,
            HttpHandler);
        return await Cli.Run(args, env, TestContext.Current.CancellationToken);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A file still held open by the OS; the temp folder is cleaned up eventually.
        }
    }
}
