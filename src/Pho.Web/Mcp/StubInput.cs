using System.ComponentModel;
using Pho.Domain;

namespace Pho.Web.Mcp;

/// <summary>
/// A stub definition as an agent writes it: the same fields the admin interface's stub editor
/// offers (SPEC.md 8.4), turned into a <see cref="StubDraft"/> so it is validated exactly like an
/// edit made in the editor.
/// </summary>
public sealed record StubInput
{
    [Description("Display name. Leave empty to name the stub after its method and path, e.g. 'GET /orders'.")]
    public string? Name { get; init; }

    [Description("Optional free-text description.")]
    public string? Description { get; init; }

    [Description("The group the stub belongs to; omit for the top level.")]
    public Guid? GroupId { get; init; }

    [Description("Whether the stub is served. Defaults to true.")]
    public bool Enabled { get; init; } = true;

    [Description("HTTP method to match: Any, Get, Post, Put, Patch, Delete, Head or Options.")]
    public HttpMethodMatch Method { get; init; } = HttpMethodMatch.Get;

    [Description("How the path compares: Exact, Wildcard ('*' or '{name}' matches one path segment) or Regex.")]
    public PathMatchType PathType { get; init; } = PathMatchType.Exact;

    [Description("The request path to match, e.g. /orders/42. Required.")]
    public string Path { get; init; } = "";

    [Description("Query-string parameter rules; every rule must hold.")]
    public IReadOnlyList<RuleInput>? QueryParams { get; init; }

    [Description("Request header rules; header names compare case-insensitively.")]
    public IReadOnlyList<RuleInput>? RequestHeaders { get; init; }

    [Description("Optional rule on the request body; omit to accept any body.")]
    public BodyRuleInput? BodyRule { get; init; }

    [Description("Response status code (100-599). Defaults to 200.")]
    public int Status { get; init; } = 200;

    [Description("Response headers, in order.")]
    public IReadOnlyList<HeaderInput>? ResponseHeaders { get; init; }

    [Description("Response body, sent verbatim.")]
    public string? ResponseBody { get; init; }

    public StubDraft ToDraft(Guid? id) => new()
    {
        Id = id,
        Name = Name ?? "",
        Description = Description ?? "",
        GroupId = GroupId,
        Enabled = Enabled,
        Method = Method,
        PathType = PathType,
        Path = Path ?? "",
        QueryParams = (QueryParams ?? Array.Empty<RuleInput>()).Select(r => r.ToDraft()).ToList(),
        RequestHeaders = (RequestHeaders ?? Array.Empty<RuleInput>()).Select(r => r.ToDraft()).ToList(),
        MatchBody = BodyRule is not null,
        BodyMatchType = BodyRule?.Type ?? MatchRuleType.Equals,
        BodyMatchValue = BodyRule?.Value ?? "",
        BodyIgnoreCase = BodyRule?.IgnoreCase ?? false,
        Status = Status,
        ResponseHeaders = (ResponseHeaders ?? Array.Empty<HeaderInput>())
            .Select(h => new HeaderDraft { Name = h.Name ?? "", Value = h.Value ?? "" }).ToList(),
        Body = ResponseBody ?? ""
    };
}

/// <summary>A query-parameter or request-header rule (SPEC.md 5.4).</summary>
public sealed record RuleInput
{
    [Description("Parameter or header name.")]
    public string? Name { get; init; }

    [Description("Equals, Contains, Regex, Present or Absent.")]
    public MatchRuleType Type { get; init; } = MatchRuleType.Equals;

    [Description("The value to compare; ignored for Present and Absent.")]
    public string? Value { get; init; }

    [Description("Compare ignoring case; only Equals and Contains use it.")]
    public bool IgnoreCase { get; init; }

    public ParamRuleDraft ToDraft()
        => new() { Name = Name ?? "", Type = Type, Value = Value ?? "", IgnoreCase = IgnoreCase };
}

/// <summary>The rule on the request body (SPEC.md 5.4).</summary>
public sealed record BodyRuleInput
{
    [Description("Equals, Contains, Regex, Present or Absent.")]
    public MatchRuleType Type { get; init; } = MatchRuleType.Equals;

    [Description("The value to compare; ignored for Present and Absent.")]
    public string? Value { get; init; }

    [Description("Compare ignoring case; only Equals and Contains use it.")]
    public bool IgnoreCase { get; init; }
}

/// <summary>One response header.</summary>
public sealed record HeaderInput
{
    public string? Name { get; init; }

    public string? Value { get; init; }
}
