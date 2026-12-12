using Fdd.Mcp.Hosting;

// fdd-mcp              local mode: MCP over stdio, started by the agent (see .mcp.json).
// fdd-mcp serve ...    team mode: one central server over HTTP (see HttpHost).
return args is ["serve", .. var rest]
    ? await HttpHost.Run(rest)
    : await StdioHost.Run(args);
