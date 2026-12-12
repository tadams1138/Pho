using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Pho.Web.Mcp;

/// <summary>JSON for the agent interface: camelCase, enums by name, indented for readability.</summary>
public static class McpJson
{
    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(ModelContextProtocol.McpJsonUtilities.DefaultOptions)
        {
            WriteIndented = true
        };
        options.Converters.Add(new JsonStringEnumConverter());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}

public static class McpRegistration
{
    /// <summary>
    /// Registers the agent interface: Streamable HTTP, no authentication (SPEC.md U-2), its tools and
    /// resources. The endpoint itself is mapped by Program on the admin surface.
    /// </summary>
    public static IServiceCollection AddPhoMcp(this IServiceCollection services)
    {
        services.AddScoped<PhoViews>();
        services.AddMcpServer(options => options.ServerInfo = new() { Name = "pho", Version = "1.0" })
            .WithHttpTransport()
            .WithTools<PhoTools>(McpJson.Options)
            .WithResources<PhoResources>();

        return services;
    }
}
