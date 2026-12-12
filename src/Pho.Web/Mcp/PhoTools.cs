using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Pho.Domain;

namespace Pho.Web.Mcp;

/// <summary>
/// The agent interface's tools (SPEC.md F13): every action of the admin interface, each a thin
/// wrapper over the same in-process services the UI calls, so validation, errors and history are
/// identical. A refused change is reported as a tool error and changes nothing.
/// </summary>
[McpServerToolType]
public sealed class PhoTools
{
    private readonly ConfigurationCommands _commands;
    private readonly PhoViews _views;
    private readonly IReceivedRequestLog _received;
    private readonly IConfigPorter _porter;

    public PhoTools(ConfigurationCommands commands, PhoViews views, IReceivedRequestLog received, IConfigPorter porter)
    {
        _commands = commands;
        _views = views;
        _received = received;
        _porter = porter;
    }

    // ---- reading the configuration -------------------------------------------------------------

    [McpServerTool(Name = "list_tree", ReadOnly = true)]
    [Description("Lists every group and stub. Groups carry their parent group id (null = top level); " +
                 "stubs carry their group id, label, method, path and whether they are enabled.")]
    public Task<TreeView> ListTreeAsync() => _views.TreeAsync();

    [McpServerTool(Name = "get_stub", ReadOnly = true)]
    [Description("Gets one stub's full definition: matching rules and response.")]
    public Task<StubView> GetStubAsync([Description("The stub's id.")] Guid id) => Guard(() => _views.StubAsync(id));

    // ---- changing the configuration ------------------------------------------------------------

    [McpServerTool(Name = "create_stub")]
    [Description("Creates a stub. Validated like the admin interface's editor. Returns the saved stub.")]
    public Task<StubView> CreateStubAsync(StubInput stub)
        => Guard(async () => StubView.From(await _commands.SaveStubAsync(stub.ToDraft(id: null))));

    [McpServerTool(Name = "update_stub", Idempotent = true)]
    [Description("Replaces a stub's whole definition (read it with get_stub first and send it back changed). " +
                 "Validated like the admin interface's editor. Returns the saved stub.")]
    public Task<StubView> UpdateStubAsync([Description("The stub's id.")] Guid id, StubInput stub)
        => Guard(async () => StubView.From(await _commands.SaveStubAsync(stub.ToDraft(id))));

    [McpServerTool(Name = "duplicate_stub")]
    [Description("Copies a stub into the same group. The copy is created disabled, named 'Copy of ...'.")]
    public Task<StubView> DuplicateStubAsync([Description("The stub to copy.")] Guid id)
        => Guard(async () => StubView.From(await _commands.DuplicateStubAsync(id)));

    [McpServerTool(Name = "set_enabled", Idempotent = true)]
    [Description("Enables or disables stubs. A group id covers every stub inside it, at any depth. " +
                 "Returns how many stubs changed.")]
    public Task<ChangeCount> SetEnabledAsync(
        [Description("Stub and/or group ids.")] Guid[] ids,
        [Description("true to enable, false to disable.")] bool enabled)
        => Guard(async () => new ChangeCount(await _commands.SetEnabledAsync(ids, enabled)));

    [McpServerTool(Name = "delete_items", Destructive = true)]
    [Description("Deletes stubs and groups in one undoable step. A group is deleted with everything inside it.")]
    public Task<DeletedView> DeleteItemsAsync([Description("Stub and/or group ids.")] Guid[] ids)
        => Guard(async () =>
        {
            var plan = await _commands.DeleteAsync(ids);
            return new DeletedView(plan.GroupCount, plan.StubCount);
        });

    [McpServerTool(Name = "move_items", Idempotent = true)]
    [Description("Moves stubs and groups into a group, or to the top level. Moves that are impossible " +
                 "(a group into itself or its own descendant) or change nothing are skipped. Returns how many moved.")]
    public Task<ChangeCount> MoveItemsAsync(
        [Description("Stub and/or group ids.")] Guid[] ids,
        [Description("The destination group; omit for the top level.")] Guid? targetGroupId = null)
        => Guard(async () => new ChangeCount(await _commands.MoveAsync(ids, targetGroupId)));

    [McpServerTool(Name = "add_group")]
    [Description("Adds a group at the top level or inside another group.")]
    public Task<GroupView> AddGroupAsync(
        [Description("The group's name.")] string name,
        [Description("The parent group; omit for the top level.")] Guid? parentGroupId = null)
        => Guard(async () => GroupView.From(await _commands.AddGroupAsync(name, parentGroupId)));

    // ---- history -------------------------------------------------------------------------------

    [McpServerTool(Name = "get_history", ReadOnly = true)]
    [Description("Lists the configuration history: every revision with its summary and time, the current " +
                 "position, and whether undo and redo are available. History is shared with the admin interface.")]
    public Task<HistoryView> GetHistoryAsync() => _views.HistoryAsync();

    [McpServerTool(Name = "undo")]
    [Description("Undoes the latest configuration change, whoever made it. Returns the history afterwards.")]
    public async Task<HistoryView> UndoAsync()
    {
        await _commands.UndoAsync();
        return await _views.HistoryAsync();
    }

    [McpServerTool(Name = "redo")]
    [Description("Redoes the change undone last. Returns the history afterwards.")]
    public async Task<HistoryView> RedoAsync()
    {
        await _commands.RedoAsync();
        return await _views.HistoryAsync();
    }

    // ---- received requests ---------------------------------------------------------------------

    [McpServerTool(Name = "list_received_requests", ReadOnly = true)]
    [Description("Lists requests the mock-serving surface received, newest first, without headers and bodies " +
                 "(use get_received_request for those).")]
    public async Task<ReceivedPageView> ListReceivedRequestsAsync(
        [Description("Only this HTTP method, e.g. POST.")] string? method = null,
        [Description("Only requests whose path contains this text.")] string? pathContains = null,
        [Description("Page number, from 1.")] int page = 1,
        [Description("Requests per page, 1-200.")] int pageSize = 50)
    {
        if (page < 1) throw new McpException("page must be 1 or more.");
        if (pageSize is < 1 or > 200) throw new McpException("pageSize must be between 1 and 200.");

        var result = await _received.QueryAsync(method, pathContains, page, pageSize);
        return ReceivedPageView.From(result);
    }

    [McpServerTool(Name = "get_received_request", ReadOnly = true)]
    [Description("Gets one received request in full: time, method, path, query, every header, the whole " +
                 "body, the match outcome, the matched stub ids and the status returned.")]
    public Task<ReceivedRequestView> GetReceivedRequestAsync([Description("The received request's id.")] Guid id)
        => Guard(() => _views.ReceivedRequestAsync(id));

    [McpServerTool(Name = "clear_received_requests", Destructive = true, Idempotent = true)]
    [Description("Deletes every received request. Not a configuration change: it cannot be undone.")]
    public async Task<string> ClearReceivedRequestsAsync()
    {
        await _received.ClearAsync();
        return "Cleared.";
    }

    // ---- backup --------------------------------------------------------------------------------

    [McpServerTool(Name = "export_configuration", ReadOnly = true)]
    [Description("Exports every stub and group as the same document the admin interface downloads.")]
    public Task<string> ExportConfigurationAsync() => _porter.ExportJsonAsync();

    [McpServerTool(Name = "import_configuration", Destructive = true)]
    [Description("Imports an exported document in one undoable step. ReplaceAll replaces the whole " +
                 "configuration; Merge adds or overwrites by identity and leaves everything else alone.")]
    public Task<string> ImportConfigurationAsync(
        [Description("The exported document's text.")] string document,
        [Description("ReplaceAll or Merge.")] ImportMode mode)
        => Guard(async () =>
        {
            await _commands.ImportAsync(document, mode);
            return "Imported.";
        });

    // ---- helpers -------------------------------------------------------------------------------

    [McpServerTool(Name = "format_body", ReadOnly = true, Idempotent = true)]
    [Description("Checks and pretty-prints a JSON or XML body, reporting where it is invalid.")]
    public FormatView FormatBody(
        [Description("The body text.")] string body,
        [Description("Json or Xml.")] BodyFormat format)
    {
        var result = format == BodyFormat.Json ? BodyFormatter.FormatJson(body) : BodyFormatter.FormatXml(body);
        return new FormatView(result.Ok, result.Ok ? result.Output : null, result.Error);
    }

    [McpServerTool(Name = "basic_auth_rule", ReadOnly = true, Idempotent = true)]
    [Description("Builds the request-header rule that matches HTTP Basic credentials, ready to put in a " +
                 "stub's requestHeaders (replacing any Authorization rule already there).")]
    public RuleInput BasicAuthRule(
        [Description("The user id.")] string userId,
        [Description("The password.")] string password)
        => new() { Name = BasicAuth.HeaderName, Type = MatchRuleType.Regex, Value = BasicAuth.EncodePattern(userId, password) };

    /// <summary>Turns a refused change into a tool error carrying the same message the UI shows.</summary>
    private static async Task<T> Guard<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (CommandRejectedException ex)
        {
            throw new McpException(ex.Message, ex);
        }
    }
}

public enum BodyFormat
{
    Json,
    Xml
}
