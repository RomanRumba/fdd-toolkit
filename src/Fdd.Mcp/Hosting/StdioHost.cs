using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdd.Mcp.Hosting;

/// <summary>
/// Local mode: the agent starts this process and talks MCP over stdin/stdout. Stdout carries only
/// protocol messages, so all logging goes to stderr.
/// </summary>
internal static class StdioHost
{
    public static async Task<int> Run(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = [] });
        builder.Configuration.AddCommandLine(args, FddServerOptions.Switches.ToDictionary());
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        try
        {
            var options = FddServerOptions.From(builder.Configuration);
            builder.Services.AddFddMcpServer(options).WithStdioServerTransport();

            using var host = builder.Build();
            await McpServerSetup.PrepareDatabase(host.Services, CancellationToken.None);
            await host.RunAsync();
            return 0;
        }
        catch (FddConfigurationException e)
        {
            await Console.Error.WriteLineAsync(e.Message);
            return 2;
        }
    }
}
