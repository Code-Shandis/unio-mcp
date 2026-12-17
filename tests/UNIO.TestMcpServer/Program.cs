using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

var builder = Host.CreateApplicationBuilder(args);
// STDIO carries the protocol on stdout: nothing else may write there.
builder.Logging.ClearProviders();
builder.Services.AddMcpServer().WithStdioServerTransport().WithTools<TestTools>();
await builder.Build().RunAsync();

[McpServerToolType]
public sealed class TestTools
{
    [McpServerTool(Name = "echo"), Description("Echo")]
    public static string Echo(string message) => message;

    [McpServerTool(Name = "env"), Description("Value of an environment variable of this process, or <unset>")]
    public static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? "<unset>";
}
