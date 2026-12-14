using Fdd.Core.Persistence;
using Fdd.Mcp.Hosting;
using Microsoft.Extensions.Configuration;

namespace Fdd.Mcp.Tests;

public sealed class ConfigurationTests
{
    [Fact]
    public void Switches_from_mcp_json_args_are_read()
    {
        var project = Guid.CreateVersion7();
        var person = Guid.CreateVersion7();

        // A rooted path on this operating system: C:\ on Windows, / on Linux and macOS.
        var database = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "data", "fdd.db");
        var options = FddServerOptions.From(Configuration(
            ["--db", database, "--project", project.ToString(), "--person", person.ToString()]));

        Assert.Equal(new DatabaseSettings(DatabaseProvider.Sqlite, database), options.Database);
        Assert.Equal(project, options.ProjectId);
        Assert.Equal(person, options.PersonId);
    }

    [Fact]
    public void The_provider_is_the_users_choice_and_never_guessed()
    {
        var person = Guid.CreateVersion7().ToString();
        var project = Guid.CreateVersion7().ToString();

        var postgres = FddServerOptions.From(Configuration(
            ["--db-provider", "postgres", "--db", "Host=pg01;Database=fdd", "--project", project, "--person", person]));
        Assert.Equal(new DatabaseSettings(DatabaseProvider.Postgres, "Host=pg01;Database=fdd"), postgres.Database);

        // A connection string without a provider is refused, not taken for SQL Server or PostgreSQL.
        var error = Assert.Throws<FddConfigurationException>(() => FddServerOptions.From(Configuration(
            ["--db", "Host=pg01;Database=fdd", "--project", project, "--person", person])));
        Assert.Contains(error.Problems, p => p.Contains("--db-provider"));
    }

    [Fact]
    public void Environment_variables_are_used_when_no_switch_is_given()
    {
        var project = Guid.CreateVersion7();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FDD_DB"] = "fdd.db",
                ["FDD_PROJECT"] = project.ToString(),
                ["FDD_PERSON"] = Guid.CreateVersion7().ToString(),
            })
            .Build();

        Assert.Equal(project, FddServerOptions.From(config).ProjectId);
    }

    [Fact]
    public void Missing_settings_are_all_reported_at_once()
    {
        var error = Assert.Throws<FddConfigurationException>(() => FddServerOptions.From(Configuration([])));

        Assert.Equal(3, error.Problems.Count);
    }

    [Fact]
    public void A_project_id_that_is_not_a_guid_is_reported()
    {
        var error = Assert.Throws<FddConfigurationException>(() => FddServerOptions.From(Configuration(
            ["--db", "fdd.db", "--project", "my-project", "--person", Guid.CreateVersion7().ToString()])));

        Assert.Contains(error.Problems, p => p.Contains("project", StringComparison.OrdinalIgnoreCase));
    }

    private static IConfiguration Configuration(string[] args) =>
        new ConfigurationBuilder().AddCommandLine(args, FddServerOptions.Switches.ToDictionary()).Build();
}
