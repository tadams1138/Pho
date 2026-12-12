using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Pho.Test.Integration;

/// <summary>
/// The real app on a private in-memory SQLite database, with an MCP client connected to its admin
/// surface the way an agent would connect: no credentials, Streamable HTTP.
/// </summary>
public sealed class McpHost : IAsyncDisposable
{
    private readonly SqliteConnection _keepAlive;

    public McpHost(string? pathBase = null, Action<IServiceCollection>? services = null)
    {
        var connectionString = $"Data Source=file:pho-mcp-{Guid.NewGuid():N}?mode=memory&cache=shared";
        _keepAlive = new SqliteConnection(connectionString);
        _keepAlive.Open();
        using (var context = new PhoDbContext(new DbContextOptionsBuilder<PhoDbContext>().UseSqlite(_keepAlive).Options))
        {
            context.Database.EnsureCreated();
        }

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Pho", connectionString);
            if (pathBase is not null) builder.UseSetting("Pho:PathBase", pathBase);
            if (services is not null) builder.ConfigureServices(services);
        });
    }

    public WebApplicationFactory<Program> Factory { get; }

    public T Get<T>() where T : notnull => Factory.Services.CreateScope().ServiceProvider.GetRequiredService<T>();

    public async Task<McpClient> ConnectAsync(string endpoint = "/mcp", string clientName = "test-agent")
    {
        var http = Factory.CreateClient();
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, endpoint),
                TransportMode = HttpTransportMode.StreamableHttp
            },
            http,
            ownsHttpClient: true);

        return await McpClient.CreateAsync(
            transport,
            new McpClientOptions { ClientInfo = new Implementation { Name = clientName, Version = "1.0" } });
    }

    public async ValueTask DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _keepAlive.DisposeAsync();
    }
}

public static class McpResults
{
    /// <summary>The text of a tool result's first content block.</summary>
    public static string Text(this CallToolResult result)
        => result.Content.OfType<TextContentBlock>().First().Text;

    public static JsonElement Json(this CallToolResult result)
        => JsonDocument.Parse(result.Text()).RootElement.Clone();

    public static async Task<CallToolResult> CallAsync(this McpClient client, string tool, object? arguments = null)
        => await client.CallToolAsync(tool, arguments is null
            ? new Dictionary<string, object?>()
            : JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(arguments))!);
}
