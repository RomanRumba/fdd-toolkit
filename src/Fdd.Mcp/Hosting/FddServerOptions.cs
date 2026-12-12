using Fdd.Core.Persistence;
using Microsoft.Extensions.Configuration;

namespace Fdd.Mcp.Hosting;

/// <summary>
/// Where the local server finds its database, and who it acts for. In local mode there is one person:
/// the developer running the agent. `fdd init` writes these into the project's .mcp.json.
/// </summary>
public sealed class FddServerOptions
{
    /// <summary>The database and the provider the user chose: usually a SQLite file kept outside the repo.</summary>
    public DatabaseSettings Database { get; set; } = new(DatabaseProvider.Sqlite, "");

    public Guid ProjectId { get; set; }

    /// <summary>The local person every tool call acts as.</summary>
    public Guid PersonId { get; set; }

    /// <summary>Command-line switches, for .mcp.json args.</summary>
    public static readonly IReadOnlyDictionary<string, string> Switches = new Dictionary<string, string>
    {
        ["--db"] = "Fdd:Database",
        ["--db-provider"] = "Fdd:DatabaseProvider",
        ["--project"] = "Fdd:ProjectId",
        ["--person"] = "Fdd:PersonId",
    };

    /// <summary>Reads switches first, then the FDD_DB, FDD_DB_PROVIDER, FDD_PROJECT and FDD_PERSON environment variables.</summary>
    public static FddServerOptions From(IConfiguration config)
    {
        string? Read(string key, string env) => config[key] is { Length: > 0 } v ? v : config[env];

        var problems = new List<string>();
        var options = new FddServerOptions();

        var (database, problem) = FddDatabase.Parse(Read("Fdd:DatabaseProvider", "FDD_DB_PROVIDER"), Read("Fdd:Database", "FDD_DB"));
        if (database is not null)
            options.Database = database;
        else
            problems.Add(problem!);
        if (Guid.TryParse(Read("Fdd:ProjectId", "FDD_PROJECT"), out var project))
            options.ProjectId = project;
        else
            problems.Add("No project id. Pass --project <id> or set FDD_PROJECT.");
        if (Guid.TryParse(Read("Fdd:PersonId", "FDD_PERSON"), out var person))
            options.PersonId = person;
        else
            problems.Add("No person id. Pass --person <id> or set FDD_PERSON.");

        if (problems.Count > 0)
            throw new FddConfigurationException(problems);
        return options;
    }
}

public sealed class FddConfigurationException(IReadOnlyList<string> problems)
    : Exception("The fdd MCP server is not configured: " + string.Join(" ", problems))
{
    public IReadOnlyList<string> Problems { get; } = problems;
}
