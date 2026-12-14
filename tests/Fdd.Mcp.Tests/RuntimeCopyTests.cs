using Fdd.Mcp.Hosting;

namespace Fdd.Mcp.Tests;

/// <summary>fdd-mcp install-runtime: the copy that .mcp.json starts, so the installed tool is never locked.</summary>
public sealed class RuntimeCopyTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "fdd-runtime-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void The_server_is_copied_once_to_a_folder_of_its_version_with_its_subfolders()
    {
        var source = Path.Combine(_folder, "tool");
        Directory.CreateDirectory(Path.Combine(source, "runtimes", "win"));
        File.WriteAllText(Path.Combine(source, "fdd-mcp.dll"), "server");
        File.WriteAllText(Path.Combine(source, "runtimes", "win", "native.dll"), "native");
        var root = Path.Combine(_folder, "runtime");

        var entry = RuntimeCopy.Install(source, root, "1.2.3");
        File.WriteAllText(Path.Combine(source, "fdd-mcp.dll"), "changed");
        var again = RuntimeCopy.Install(source, root, "1.2.3");

        Assert.Equal(Path.Combine(root, "1.2.3", "fdd-mcp.dll"), entry);
        Assert.Equal(entry, again);
        Assert.Equal("server", File.ReadAllText(entry)); // a complete copy is used as it is
        Assert.True(File.Exists(Path.Combine(root, "1.2.3", "runtimes", "win", "native.dll")));
        Assert.Equal(["1.2.3"], Directory.GetDirectories(root).Select(Path.GetFileName));
    }

    [Fact]
    public void A_ready_to_run_server_copies_only_its_own_files()
    {
        var source = Path.Combine(_folder, "bin");
        Directory.CreateDirectory(source);
        var name = RuntimeCopy.EntryName(singleFile: true);
        File.WriteAllText(Path.Combine(source, name), "server");
        File.WriteAllText(Path.Combine(source, "fdd-mcp.runtimeconfig.json"), "{}");
        File.WriteAllText(Path.Combine(source, OperatingSystem.IsWindows() ? "fdd.exe" : "fdd"), "cli");
        var root = Path.Combine(_folder, "runtime");

        var entry = RuntimeCopy.Install(source, root, "1.2.3", singleFile: true);

        Assert.Equal(Path.Combine(root, "1.2.3", name), entry);
        Assert.Equal(
            new[] { ".complete", "fdd-mcp.runtimeconfig.json", name }.Order(),
            Directory.GetFiles(Path.Combine(root, "1.2.3")).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void An_incomplete_copy_is_made_again()
    {
        var source = Path.Combine(_folder, "tool");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "fdd-mcp.dll"), "server");
        var root = Path.Combine(_folder, "runtime");
        Directory.CreateDirectory(Path.Combine(root, "1.2.3"));
        File.WriteAllText(Path.Combine(root, "1.2.3", "fdd-mcp.dll"), "half");

        var entry = RuntimeCopy.Install(source, root, "1.2.3");

        Assert.Equal("server", File.ReadAllText(entry));
    }
}
