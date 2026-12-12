using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Pho.Domain;

/// <summary>
/// Whole-configuration undo/redo (F6). Every change records a new revision capturing the
/// entire configuration; undo/redo step a pointer through the revisions and restore state.
/// Making a new change after undo discards the forward (redo) revisions.
/// See SPEC.md section 5.8 (H-1 to H-10) and F6.
/// </summary>
public sealed class ConfigHistoryService
{
    private readonly IConfigHistoryStore _store;

    public ConfigHistoryService(IConfigHistoryStore store)
    {
        _store = store;
    }

    /// <summary>Records the current configuration as a new revision after a change.</summary>
    public async Task RecordAsync(string summary)
    {
        var current = await _store.GetCurrentSequenceAsync();
        await _store.TruncateAfterAsync(current);

        var snapshot = await _store.CaptureAsync();
        var next = current + 1;
        await _store.AppendRevisionAsync(next, summary, snapshot);
        await _store.SetCurrentSequenceAsync(next);
    }

    /// <summary>Every revision, oldest first, with the current position (H-1, H-3).</summary>
    public async Task<ConfigHistory> ListAsync()
    {
        var revisions = await _store.ListRevisionsAsync();
        var current = await _store.GetCurrentSequenceAsync();
        return new ConfigHistory(revisions, current, current > 0, revisions.Any(r => r.Sequence == current + 1));
    }

    public async Task<bool> CanUndoAsync()
        => await _store.GetCurrentSequenceAsync() > 0;

    public async Task<bool> CanRedoAsync()
    {
        var current = await _store.GetCurrentSequenceAsync();
        return await _store.GetRevisionSnapshotAsync(current + 1) is not null;
    }

    public async Task UndoAsync()
    {
        var current = await _store.GetCurrentSequenceAsync();
        if (current <= 0) return;

        var target = current - 1;
        // Sequence 0 is the empty baseline: no stored snapshot, restore an empty configuration.
        var snapshot = await _store.GetRevisionSnapshotAsync(target) ?? ConfigSnapshot.Empty;
        await _store.RestoreAsync(snapshot);
        await _store.SetCurrentSequenceAsync(target);
    }

    public async Task RedoAsync()
    {
        var current = await _store.GetCurrentSequenceAsync();
        var target = current + 1;

        var snapshot = await _store.GetRevisionSnapshotAsync(target);
        if (snapshot is null) return;

        await _store.RestoreAsync(snapshot);
        await _store.SetCurrentSequenceAsync(target);
    }
}

/// <summary>The configuration history as a list: every revision and where the live configuration is.</summary>
public sealed record ConfigHistory(
    IReadOnlyList<ConfigRevisionInfo> Revisions, int CurrentSequence, bool CanUndo, bool CanRedo);
