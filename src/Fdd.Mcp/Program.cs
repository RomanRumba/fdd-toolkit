using Fdd.Mcp.Hosting;

// fdd-mcp                    local mode: MCP over stdio, started by the agent (see .mcp.json).
// fdd-mcp serve ...          team mode: one central server over HTTP (see HttpHost).
// fdd-mcp install-runtime    copies this server to a folder of its version, for .mcp.json (see RuntimeCopy).
// fdd-mcp --version          the toolkit version.
return args switch
{
    ["serve", .. var rest] => await HttpHost.Run(rest),
    ["install-runtime", .. var rest] => await RuntimeCopy.Run(rest),
    ["--version"] => await PrintVersion(),
    _ => await StdioHost.Run(args),
};

static async Task<int> PrintVersion()
{
    await Console.Out.WriteLineAsync(Fdd.Core.Persistence.Versions.FddVersion.Current);
    return 0;
}
