using Fdd.Cli.Commands;

namespace Fdd.Cli.Tests;

public sealed class CliTests : IDisposable
{
    private readonly CliTestBed _bed = new();

    public void Dispose() => _bed.Dispose();

    [Fact]
    public async Task Migrate_finds_the_database_through_mcp_json()
    {
        Assert.Equal(0, await _bed.Run("init"));

        Assert.Equal(0, await _bed.Run("migrate"));
        Assert.Contains("up to date", _bed.Out.ToString());
    }

    [Fact]
    public async Task Migrate_before_init_says_to_run_init()
    {
        Assert.Equal(1, await _bed.Run("migrate"));
        Assert.Contains("fdd init", _bed.Error.ToString());
    }

    [Fact]
    public async Task Migrate_applies_migrations_to_an_empty_database_file()
    {
        var database = Path.Combine(_bed.DataRoot, "empty.db");
        Directory.CreateDirectory(_bed.DataRoot);
        await File.WriteAllBytesAsync(database, [], TestContext.Current.CancellationToken);

        Assert.Equal(0, await _bed.Run("migrate", "--db", database));
        Assert.Contains("Applied", _bed.Out.ToString());
        Assert.Contains("Initial", _bed.Out.ToString());
    }

    [Theory]
    [InlineData(new[] { "deploy" }, 2)]
    [InlineData(new string[0], 2)]
    [InlineData(new[] { "--help" }, 0)]
    [InlineData(new[] { "--version" }, 0)]
    [InlineData(new[] { "init", "--help" }, 0)]
    [InlineData(new[] { "init", "--preset" }, 2)]
    public async Task Exit_codes(string[] args, int expected) =>
        Assert.Equal(expected, await _bed.Run(args));

    [Fact]
    public void Arguments_parse_in_both_styles()
    {
        var args = CliArgs.Parse(["init", "--name", "Sam", "--email=sam@example.test", "--force"]);

        Assert.Equal("init", args.Command);
        Assert.Equal("Sam", args["name"]);
        Assert.Equal("sam@example.test", args["email"]);
        Assert.True(args.Has("force"));
        Assert.Empty(args.Problems);
    }
}
