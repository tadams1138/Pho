using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Pho.Test.Integration;

/// <summary>
/// The agent endpoint's mechanism: where it is served, that it needs no credentials, how it reports
/// errors. What each tool does is specified in the acceptance feature for agent access.
/// </summary>
public class McpEndpointTests
{
    private static readonly string[] ExpectedTools =
    {
        "list_tree", "get_stub", "create_stub", "update_stub", "duplicate_stub", "set_enabled",
        "delete_items", "move_items", "add_group",
        "get_history", "undo", "redo",
        "list_received_requests", "get_received_request", "clear_received_requests",
        "export_configuration", "import_configuration",
        "format_body", "basic_auth_rule"
    };

    [Fact]
    public async Task An_agent_connects_without_credentials_and_discovers_every_tool()
    {
        await using var host = new McpHost();
        await using var client = await host.ConnectAsync();

        var tools = await client.ListToolsAsync();

        tools.Select(t => t.Name).Should().BeEquivalentTo(ExpectedTools);
        tools.Should().OnlyContain(t => !string.IsNullOrWhiteSpace(t.Description));
    }

    [Fact]
    public async Task The_endpoint_offers_resources_for_the_read_only_views()
    {
        await using var host = new McpHost();
        await using var client = await host.ConnectAsync();

        var resources = await client.ListResourcesAsync();
        var templates = await client.ListResourceTemplatesAsync();

        resources.Select(r => r.Uri).Should().BeEquivalentTo("pho://tree", "pho://history", "pho://export");
        templates.Select(t => t.UriTemplate).Should().BeEquivalentTo(
            "pho://stubs/{id}", "pho://received-requests/{id}");
    }

    [Fact]
    public async Task The_endpoint_is_served_under_the_configured_sub_path()
    {
        await using var host = new McpHost(pathBase: "/Pho");
        await using var client = await host.ConnectAsync("/Pho/mcp");

        var tools = await client.ListToolsAsync();

        tools.Should().NotBeEmpty();
    }

    [Fact]
    public async Task A_rejected_change_is_a_tool_error_with_the_reason()
    {
        await using var host = new McpHost();
        await using var client = await host.ConnectAsync();
        var missing = Guid.NewGuid();

        var result = await client.CallAsync("duplicate_stub", new { id = missing });

        result.IsError.Should().BeTrue();
        result.Text().Should().Contain($"Stub {missing} does not exist.");
    }

    [Fact]
    public async Task On_the_mock_surface_the_endpoint_path_is_ordinary_mock_traffic()
    {
        var log = new FakeReceivedRequestLog();
        await using var host = new McpHost(services: services =>
        {
            services.AddSingleton<Pho.Web.IMockTrafficPolicy, AlwaysMockTrafficPolicy>();
            services.AddSingleton<IReceivedRequestLog>(log);
        });
        var http = host.Factory.CreateClient();

        var response = await http.PostAsync("/mcp", new StringContent("{}", Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        log.Records.Should().ContainSingle(r => r.Path == "/mcp");
    }

    [Fact]
    public async Task Agent_traffic_is_not_recorded_as_received_requests()
    {
        var log = new FakeReceivedRequestLog();
        await using var host = new McpHost(services: services => services.AddSingleton<IReceivedRequestLog>(log));
        await using var client = await host.ConnectAsync();

        await client.CallAsync("list_tree");

        log.Records.Should().BeEmpty();
    }
}
