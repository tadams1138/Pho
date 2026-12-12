using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Pho.Domain;

/// <summary>
/// The configuration changes an author can make, each recorded as exactly one configuration
/// revision (SPEC.md H-1, H-2).
/// </summary>
public sealed class ConfigurationCommands
{
    private readonly StubService _stubs;
    private readonly GroupService _groups;
    private readonly TreeEditService _treeEdit;
    private readonly ConfigHistoryService _history;
    private readonly IConfigPorter _porter;

    public ConfigurationCommands(
        StubService stubs, GroupService groups, TreeEditService treeEdit,
        ConfigHistoryService history, IConfigPorter porter)
    {
        _stubs = stubs;
        _groups = groups;
        _treeEdit = treeEdit;
        _history = history;
        _porter = porter;
    }

    public async Task<Stub> SaveStubAsync(StubDraft draft)
    {
        // A stub left unnamed is saved under its method and path (F1.4).
        draft.ApplyDefaultName();

        var errors = draft.Validate();
        if (errors.Count > 0) throw new CommandRejectedException(errors);
        if (draft.GroupId is Guid groupId) await RequireGroupAsync(groupId);

        Stub saved;
        if (draft.Id is Guid id)
        {
            saved = await RequireStubAsync(id);
            draft.ApplyTo(saved);
            await _stubs.UpdateAsync(saved);
        }
        else
        {
            saved = await _stubs.CreateAsync(draft.ToStub());
        }

        await _history.RecordAsync($"Saved stub '{saved.Name}'");
        return saved;
    }

    /// <summary>Copies a stub into the same group, created disabled (F1.8).</summary>
    public async Task<Stub> DuplicateStubAsync(Guid id)
    {
        await RequireStubAsync(id);

        var copy = await _stubs.DuplicateAsync(id);
        await _history.RecordAsync($"Duplicated stub '{copy.Name}'");
        return copy;
    }

    /// <summary>
    /// Enables or disables every stub the ids cover — stubs named directly plus every stub inside a
    /// named group — as one revision (F2.5). Stubs already in that state are left alone; when none
    /// change, nothing is recorded. Returns how many stubs changed.
    /// </summary>
    public async Task<int> SetEnabledAsync(IReadOnlyCollection<Guid> ids, bool enabled)
    {
        var tree = await RequireTreeIdsAsync(ids);
        var targets = TreeStubSelection.Collect(tree, ids).Where(s => s.Enabled != enabled).ToList();
        if (targets.Count == 0) return 0;

        foreach (var stub in targets) await _stubs.SetEnabledAsync(stub.Id, enabled);

        var verb = enabled ? "Enabled" : "Disabled";
        await _history.RecordAsync(targets.Count == 1
            ? $"{verb} stub '{StubLabel.For(targets[0])}'"
            : $"{verb} {targets.Count} stubs");
        return targets.Count;
    }

    /// <summary>Adds a group at the top level or inside <paramref name="parentId"/> (F3).</summary>
    public async Task<Group> AddGroupAsync(string name, Guid? parentId)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new CommandRejectedException("Group name is required.");

        var trimmed = name.Trim();
        var parent = parentId is Guid p ? await RequireGroupAsync(p) : null;

        var group = await _groups.CreateAsync(trimmed, parentId);
        await _history.RecordAsync(parent is null
            ? $"Added group '{trimmed}'"
            : $"Added group '{trimmed}' inside '{parent.Name}'");
        return group;
    }

    /// <summary>
    /// Deletes every named stub and group — a group with everything inside it — as one revision
    /// (F1.9, F3). Nothing is deleted when any id is unknown.
    /// </summary>
    public async Task<DeletionPlan> DeleteAsync(IReadOnlyCollection<Guid> ids)
    {
        await RequireTreeIdsAsync(ids);

        var plan = await _treeEdit.DeleteAsync(ids);
        if (!plan.IsEmpty) await _history.RecordAsync($"Deleted {plan.Describe()}");
        return plan;
    }

    /// <summary>
    /// Moves the named rows into <paramref name="targetGroupId"/> (null = the top level) as one
    /// revision, skipping moves that are illegal or change nothing (F3). Returns how many moved.
    /// </summary>
    public async Task<int> MoveAsync(IReadOnlyCollection<Guid> ids, Guid? targetGroupId)
    {
        var tree = await RequireTreeIdsAsync(ids);
        var target = targetGroupId is Guid t ? await RequireGroupAsync(t) : null;

        var moved = await _treeEdit.MoveAsync(ids, targetGroupId);
        if (moved == 0) return 0;

        var destination = target is null ? "the top level" : $"'{target.Name}'";
        await _history.RecordAsync(moved == 1 && ids.Count == 1
            ? $"Moved '{LabelOf(tree, ids.First())}' to {destination}"
            : $"Moved {moved} {(moved == 1 ? "row" : "rows")} to {destination}");
        return moved;
    }

    private static string LabelOf(GroupNode tree, Guid id)
        => TreeFlattener.Flatten(tree).First(row => row.Id == id).Label;

    /// <summary>
    /// Imports an exported configuration, replacing everything or merging by identity, as one
    /// revision (F7). A file that cannot be read is rejected with the reason and changes nothing.
    /// </summary>
    public async Task ImportAsync(string json, ImportMode mode)
    {
        try
        {
            await _porter.ImportJsonAsync(json, mode);
        }
        catch (InvalidOperationException ex)
        {
            throw new CommandRejectedException(ex.Message);
        }

        await _history.RecordAsync($"Imported configuration ({mode})");
    }

    /// <summary>Steps back one revision (F6). False when there was nothing to undo.</summary>
    public async Task<bool> UndoAsync()
    {
        if (!await _history.CanUndoAsync()) return false;

        await _history.UndoAsync();
        return true;
    }

    /// <summary>Steps forward one revision (F6). False when there was nothing to redo.</summary>
    public async Task<bool> RedoAsync()
    {
        if (!await _history.CanRedoAsync()) return false;

        await _history.RedoAsync();
        return true;
    }

    /// <summary>The current tree, after checking that every id names a stub or group in it.</summary>
    private async Task<GroupNode> RequireTreeIdsAsync(IEnumerable<Guid> ids)
    {
        var groups = await _groups.ListAsync();
        var stubs = await _stubs.ListAsync();
        foreach (var id in ids)
        {
            if (groups.All(g => g.Id != id) && stubs.All(s => s.Id != id))
                throw new CommandRejectedException($"No stub or group has id {id}.");
        }

        return GroupTree.Build(groups, stubs);
    }

    private async Task<Stub> RequireStubAsync(Guid id)
        => await _stubs.GetAsync(id) ?? throw new CommandRejectedException($"Stub {id} does not exist.");

    private async Task<Group> RequireGroupAsync(Guid id)
        => (await _groups.ListAsync()).FirstOrDefault(g => g.Id == id)
           ?? throw new CommandRejectedException($"Group {id} does not exist.");
}
