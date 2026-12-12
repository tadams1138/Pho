using ModelContextProtocol;
using Pho.Domain;

namespace Pho.Web.Mcp;

/// <summary>
/// Read-only views of Pho for the agent interface, shared by its tools and its resources.
/// </summary>
public sealed class PhoViews
{
    private readonly StubService _stubs;
    private readonly GroupService _groups;
    private readonly ConfigHistoryService _history;
    private readonly IReceivedRequestLog _received;

    public PhoViews(StubService stubs, GroupService groups, ConfigHistoryService history, IReceivedRequestLog received)
    {
        _stubs = stubs;
        _groups = groups;
        _history = history;
        _received = received;
    }

    public async Task<TreeView> TreeAsync()
    {
        var groups = await _groups.ListAsync();
        var stubs = await _stubs.ListAsync();

        return new TreeView(
            groups.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).Select(GroupView.From).ToList(),
            stubs.OrderBy(s => StubLabel.For(s), StringComparer.OrdinalIgnoreCase).Select(StubSummaryView.From).ToList());
    }

    public async Task<StubView> StubAsync(Guid id)
        => StubView.From(await _stubs.GetAsync(id) ?? throw new McpException($"Stub {id} does not exist."));

    public async Task<HistoryView> HistoryAsync() => HistoryView.From(await _history.ListAsync());

    public async Task<ReceivedRequestView> ReceivedRequestAsync(Guid id)
        => ReceivedRequestView.From(await _received.GetAsync(id)
                                    ?? throw new McpException($"Received request {id} does not exist."));
}

public sealed record TreeView(IReadOnlyList<GroupView> Groups, IReadOnlyList<StubSummaryView> Stubs);

public sealed record GroupView(Guid Id, string Name, Guid? ParentGroupId)
{
    public static GroupView From(Group group) => new(group.Id, group.Name, group.ParentGroupId);
}

public sealed record StubSummaryView(Guid Id, string Label, Guid? GroupId, bool Enabled, HttpMethodMatch Method, string Path)
{
    public static StubSummaryView From(Stub stub)
        => new(stub.Id, StubLabel.For(stub), stub.GroupId, stub.Enabled, stub.Request.Method, stub.Request.Path.Value);
}

/// <summary>A stub's full definition, in the same shape <see cref="StubInput"/> accepts plus its id.</summary>
public sealed record StubView
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public string? Description { get; init; }
    public Guid? GroupId { get; init; }
    public bool Enabled { get; init; }
    public HttpMethodMatch Method { get; init; }
    public PathMatchType PathType { get; init; }
    public string Path { get; init; } = "";
    public IReadOnlyList<RuleInput> QueryParams { get; init; } = Array.Empty<RuleInput>();
    public IReadOnlyList<RuleInput> RequestHeaders { get; init; } = Array.Empty<RuleInput>();
    public BodyRuleInput? BodyRule { get; init; }
    public int Status { get; init; }
    public IReadOnlyList<HeaderInput> ResponseHeaders { get; init; } = Array.Empty<HeaderInput>();
    public string ResponseBody { get; init; } = "";

    public static StubView From(Stub stub) => new()
    {
        Id = stub.Id,
        Name = stub.Name,
        Description = stub.Description,
        GroupId = stub.GroupId,
        Enabled = stub.Enabled,
        Method = stub.Request.Method,
        PathType = stub.Request.Path.Type,
        Path = stub.Request.Path.Value,
        QueryParams = stub.Request.QueryParams.Select(Rule).ToList(),
        RequestHeaders = stub.Request.Headers.Select(Rule).ToList(),
        BodyRule = stub.Request.Body is { } body
            ? new BodyRuleInput { Type = body.Type, Value = body.Value, IgnoreCase = body.IgnoreCase }
            : null,
        Status = stub.Response.Status,
        ResponseHeaders = stub.Response.Headers.Select(h => new HeaderInput { Name = h.Name, Value = h.Value }).ToList(),
        ResponseBody = stub.Response.Body
    };

    private static RuleInput Rule(ParamMatcher matcher) => new()
    {
        Name = matcher.Name,
        Type = matcher.Rule.Type,
        Value = matcher.Rule.Value,
        IgnoreCase = matcher.Rule.IgnoreCase
    };
}

public sealed record RevisionView(int Sequence, DateTimeOffset CreatedAt, string Summary, bool IsCurrent);

public sealed record HistoryView(IReadOnlyList<RevisionView> Revisions, int CurrentSequence, bool CanUndo, bool CanRedo)
{
    public static HistoryView From(ConfigHistory history)
        => new(
            history.Revisions
                .Select(r => new RevisionView(r.Sequence, r.CreatedAt, r.Summary, r.Sequence == history.CurrentSequence))
                .ToList(),
            history.CurrentSequence,
            history.CanUndo,
            history.CanRedo);
}

public sealed record ReceivedSummaryView(
    Guid Id, DateTime ReceivedAt, string Method, string Path, string Query, MatchOutcome Outcome, int ResponseStatus);

public sealed record ReceivedPageView(IReadOnlyList<ReceivedSummaryView> Items, int TotalCount, int Page, int PageSize)
{
    public static ReceivedPageView From(PagedResult<ReceivedRequest> page)
        => new(
            page.Items.Select(r => new ReceivedSummaryView(
                r.Id, r.ReceivedAt, r.Method, r.Path, r.Query, r.Outcome, r.ResponseStatus)).ToList(),
            page.TotalCount,
            page.Page,
            page.PageSize);
}

public sealed record ReceivedRequestView(
    Guid Id,
    DateTime ReceivedAt,
    string Method,
    string Path,
    string Query,
    IReadOnlyDictionary<string, string?> Headers,
    string Body,
    MatchOutcome Outcome,
    IReadOnlyList<Guid> MatchedStubIds,
    int ResponseStatus)
{
    public static ReceivedRequestView From(ReceivedRequest r)
        => new(r.Id, r.ReceivedAt, r.Method, r.Path, r.Query, r.Headers, r.Body, r.Outcome, r.MatchedStubIds, r.ResponseStatus);
}

public sealed record ChangeCount(int Changed);

public sealed record DeletedView(int GroupsDeleted, int StubsDeleted);

public sealed record FormatView(bool Valid, string? Formatted, string? Error);
