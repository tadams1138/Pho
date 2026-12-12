using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Pho.Test.Acceptance.Support;
using Reqnroll;

namespace Pho.Test.Acceptance.Steps;

/// <summary>
/// An AI agent driving Pho through its agent interface: an MCP client on the admin surface,
/// connected without credentials, calling the tools and reading the resources.
/// </summary>
[Binding]
public sealed class AgentSteps(PhoApp app, Configuration config)
{
    /// <summary>The product-language name of each operation, and the tool that offers it.</summary>
    private static readonly Dictionary<string, string> Operations = new()
    {
        ["list the stub tree"] = "list_tree",
        ["read a stub"] = "get_stub",
        ["create a stub"] = "create_stub",
        ["update a stub"] = "update_stub",
        ["duplicate a stub"] = "duplicate_stub",
        ["enable or disable stubs"] = "set_enabled",
        ["delete stubs and groups"] = "delete_items",
        ["move stubs and groups"] = "move_items",
        ["add a group"] = "add_group",
        ["read the configuration history"] = "get_history",
        ["undo"] = "undo",
        ["redo"] = "redo",
        ["list received requests"] = "list_received_requests",
        ["read a received request"] = "get_received_request",
        ["clear received requests"] = "clear_received_requests",
        ["export the configuration"] = "export_configuration",
        ["import a configuration"] = "import_configuration",
        ["format and validate a body"] = "format_body",
        ["build a Basic auth rule"] = "basic_auth_rule"
    };

    private McpClient? _client;
    private CallToolResult? _last;
    private JsonElement _receivedRequest;

    private async Task<McpClient> Client() => _client ??= await Connect("");

    private async Task<McpClient> Connect(string pathBase)
    {
        var http = app.Admin;
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, pathBase.TrimEnd('/') + "/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp
            },
            http,
            ownsHttpClient: false);

        return await McpClient.CreateAsync(
            transport,
            new McpClientOptions { ClientInfo = new Implementation { Name = "acceptance-agent", Version = "1.0" } });
    }

    private async Task<CallToolResult> Call(string tool, object? arguments = null)
    {
        var args = arguments is null
            ? new Dictionary<string, object?>()
            : JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(arguments))!;
        _last = await (await Client()).CallToolAsync(tool, args);

        return _last;
    }

    private async Task<JsonElement> CallOk(string tool, object? arguments = null)
    {
        var result = await Call(tool, arguments);
        result.IsError.Should().NotBe(true, "the agent's call to {0} should succeed, but got: {1}", tool, Text(result));

        return JsonDocument.Parse(Text(result)).RootElement.Clone();
    }

    private static string Text(CallToolResult result) => result.Content.OfType<TextContentBlock>().First().Text;

    [AfterScenario]
    public async Task Disconnect()
    {
        if (_client is not null) await _client.DisposeAsync();
    }

    // ---- connecting ----------------------------------------------------------------------------

    [When("an agent connects to Pho")]
    public async Task ConnectToPho() => await Client();

    [When("""^an agent connects to Pho under "([^"]*)"$""")]
    public async Task ConnectUnder(string pathBase) => _client = await Connect(pathBase);

    [Then("the agent is offered these operations:")]
    public async Task OfferedOperations(DataTable table)
    {
        var tools = (await (await Client()).ListToolsAsync()).Select(t => t.Name).ToList();
        var expected = table.Rows.Select(r => Operations[r["operation"]]).ToList();

        tools.Should().BeEquivalentTo(expected);
    }

    [Then("the agent is offered operations")]
    public async Task OfferedSomeOperations() => (await (await Client()).ListToolsAsync()).Should().NotBeEmpty();

    [Then("the agent can load the stub tree, a stub, a received request, the history and the export as context")]
    public async Task CanLoadContext()
    {
        var client = await Client();
        var resources = (await client.ListResourcesAsync()).Select(r => r.Uri).ToList();
        var templates = (await client.ListResourceTemplatesAsync()).Select(t => t.UriTemplate).ToList();

        resources.Should().BeEquivalentTo("pho://tree", "pho://history", "pho://export");
        templates.Should().BeEquivalentTo("pho://stubs/{id}", "pho://received-requests/{id}");

        var stub = await config.Stub("Charge");
        var read = await client.ReadResourceAsync($"pho://stubs/{stub.Id}");
        read.Contents.OfType<TextResourceContents>().Single().Text.Should().Contain("/charge");
    }

    // ---- authoring -----------------------------------------------------------------------------

    [When(@"^an agent creates a stub ""([^""]*)"" answering (\S+) (\S+) with status (\d+) and body ""(.*)""$")]
    public Task CreateStub(string name, string method, string path, int status, string body)
        => CallOk("create_stub", new
        {
            stub = new { name, method = Method(method), path, status, responseBody = body }
        });

    [When("an agent creates a stub with no path")]
    public Task CreateWithoutPath() => Call("create_stub", new { stub = new { name = "No path" } });

    [When(@"^an agent creates a stub with response status (\d+)$")]
    public Task CreateWithStatus(int status) => Call("create_stub", new { stub = new { name = "Odd", path = "/odd", status } });

    [When("an agent duplicates a stub that does not exist")]
    public Task DuplicateMissing() => Call("duplicate_stub", new { id = Guid.NewGuid() });

    [When("an agent imports a file that is not JSON")]
    public Task ImportNotJson() => Call("import_configuration", new { document = "this is not json", mode = "ReplaceAll" });

    [When("an agent adds a group inside a group that does not exist")]
    public Task AddGroupToMissing() => Call("add_group", new { name = "Orphan", parentGroupId = Guid.NewGuid() });

    [When("""^an agent disables the stub "([^"]*)"$""")]
    public async Task Disable(string name)
        => await CallOk("set_enabled", new { ids = new[] { (await config.Stub(name)).Id }, enabled = false });

    [When("""^an agent deletes the group "([^"]*)"$""")]
    public async Task DeleteGroup(string name)
        => await CallOk("delete_items", new { ids = new[] { (await config.Group(name)).Id } });

    [When("the agent lists the stub tree")]
    public Task ListTree() => CallOk("list_tree");

    [Then("""^the agent is told "([^"]*)"$""")]
    public void Told(string reason)
    {
        _last.Should().NotBeNull();
        _last!.IsError.Should().BeTrue();
        Text(_last).Should().Contain(reason);
    }

    [Then("""^no stub named "([^"]*)" is stored$""")]
    public async Task NoStubNamed(string name) => (await config.StubOrNull(name)).Should().BeNull();

    // ---- history -------------------------------------------------------------------------------

    [When("the agent undoes the latest change")]
    public Task Undo() => CallOk("undo");

    [When("the agent redoes the change")]
    public Task Redo() => CallOk("redo");

    [Then("""^the history the agent reads ends with "([^"]*)" as the current position$""")]
    public async Task HistoryEndsWith(string summary)
    {
        var history = await CallOk("get_history");
        var last = history.GetProperty("revisions").EnumerateArray().Last();

        last.GetProperty("summary").GetString().Should().Be(summary);
        last.GetProperty("isCurrent").GetBoolean().Should().BeTrue();
    }

    [Then("undo is offered to the agent")]
    public async Task UndoOffered() => (await CallOk("get_history")).GetProperty("canUndo").GetBoolean().Should().BeTrue();

    // ---- received requests ---------------------------------------------------------------------

    [When("the agent reads the newest received request")]
    public async Task ReadNewest()
    {
        var page = await CallOk("list_received_requests", new { page = 1, pageSize = 1 });
        var id = page.GetProperty("items")[0].GetProperty("id").GetGuid();
        _receivedRequest = await CallOk("get_received_request", new { id });
    }

    [Then(@"^the agent sees method (\S+), path (\S+) and query ""([^""]*)""$")]
    public void SeesRequestLine(string method, string path, string query)
    {
        _receivedRequest.GetProperty("method").GetString().Should().Be(method);
        _receivedRequest.GetProperty("path").GetString().Should().Be(path);
        _receivedRequest.GetProperty("query").GetString().Should().Be(query);
    }

    [Then("""^the agent sees the header "([^"]*)" with value "([^"]*)"$""")]
    public void SeesHeader(string name, string value)
        => _receivedRequest.GetProperty("headers").EnumerateObject()
            .Should().Contain(h => string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase) && h.Value.GetString() == value);

    [Then("""^the agent sees the body "(.*)"$""")]
    public void SeesBody(string body) => _receivedRequest.GetProperty("body").GetString().Should().Be(body);

    [Then("the agent sees that no stub matched")]
    public void SeesNoMatch() => _receivedRequest.GetProperty("outcome").GetString().Should().Be(nameof(MatchOutcome.NoMatch));

    [Then("no received requests are recorded")]
    public async Task NoneRecorded()
        => (await app.Get<IReceivedRequestLog>().QueryAsync(null, null, 1, 10)).TotalCount.Should().Be(0);

    private static string Method(string method)
        => method.Length == 0 ? method : char.ToUpperInvariant(method[0]) + method[1..].ToLowerInvariant();
}
