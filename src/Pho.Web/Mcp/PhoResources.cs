using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Pho.Domain;

namespace Pho.Web.Mcp;

/// <summary>
/// Read-only views an agent can load as context (SPEC.md F13): the tree, one stub, one received
/// request, the history and the export document. Each is JSON, shaped like the matching tool's result.
/// </summary>
[McpServerResourceType]
public sealed class PhoResources
{
    private readonly PhoViews _views;
    private readonly IConfigPorter _porter;

    public PhoResources(PhoViews views, IConfigPorter porter)
    {
        _views = views;
        _porter = porter;
    }

    [McpServerResource(UriTemplate = "pho://tree", Name = "tree", MimeType = "application/json")]
    [Description("Every group and stub.")]
    public async Task<string> TreeAsync() => Json(await _views.TreeAsync());

    [McpServerResource(UriTemplate = "pho://history", Name = "history", MimeType = "application/json")]
    [Description("The configuration history and the current position.")]
    public async Task<string> HistoryAsync() => Json(await _views.HistoryAsync());

    [McpServerResource(UriTemplate = "pho://export", Name = "export", MimeType = "application/json")]
    [Description("The full configuration as an export document.")]
    public Task<string> ExportAsync() => _porter.ExportJsonAsync();

    [McpServerResource(UriTemplate = "pho://stubs/{id}", Name = "stub", MimeType = "application/json")]
    [Description("One stub's full definition.")]
    public async Task<string> StubAsync(string id) => Json(await _views.StubAsync(ParseId(id)));

    [McpServerResource(UriTemplate = "pho://received-requests/{id}", Name = "received-request", MimeType = "application/json")]
    [Description("One received request in full.")]
    public async Task<string> ReceivedRequestAsync(string id) => Json(await _views.ReceivedRequestAsync(ParseId(id)));

    private static Guid ParseId(string id)
        => Guid.TryParse(id, out var parsed) ? parsed : throw new McpException($"'{id}' is not an id.");

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, McpJson.Options);
}
