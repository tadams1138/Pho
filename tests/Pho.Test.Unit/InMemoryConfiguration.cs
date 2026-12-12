using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Pho.Test.Unit;

/// <summary>
/// An in-memory Pho configuration — stubs, groups, history and the porter — wired the way the app
/// wires them, so application-level commands can be tested without a database.
/// </summary>
public sealed class InMemoryConfiguration
{
    public InMemoryConfiguration()
    {
        Stubs = new StubService(StubRepository);
        Groups = new GroupService(GroupRepository, StubRepository);
        History = new ConfigHistoryService(HistoryStore);
        Commands = new ConfigurationCommands(Stubs, Groups, new TreeEditService(Groups, Stubs), History, Porter);
        HistoryStore.Owner = this;
        Porter.Owner = this;
    }

    public InMemoryStubRepository StubRepository { get; } = new();
    public InMemoryGroupRepository GroupRepository { get; } = new();
    public InMemoryHistoryStore HistoryStore { get; } = new();
    public FakePorter Porter { get; } = new();

    public StubService Stubs { get; }
    public GroupService Groups { get; }
    public ConfigHistoryService History { get; }
    public ConfigurationCommands Commands { get; }

    public IReadOnlyList<string> Summaries => HistoryStore.Summaries;

    public sealed class InMemoryStubRepository : IStubRepository
    {
        public Dictionary<Guid, Stub> Items { get; } = new();

        public Task<IReadOnlyList<Stub>> ListAsync() => Task.FromResult<IReadOnlyList<Stub>>(Items.Values.ToList());
        public Task<Stub?> GetAsync(Guid id) => Task.FromResult(Items.GetValueOrDefault(id));
        // Strict, like the database: adding an existing id or updating a missing one fails.
        public Task AddAsync(Stub stub) { Items.Add(stub.Id, stub); return Task.CompletedTask; }
        public Task UpdateAsync(Stub stub)
        {
            if (!Items.ContainsKey(stub.Id)) throw new InvalidOperationException("No such stub.");
            Items[stub.Id] = stub;
            return Task.CompletedTask;
        }
        public Task DeleteAsync(Guid id) { Items.Remove(id); return Task.CompletedTask; }
    }

    public sealed class InMemoryGroupRepository : IGroupRepository
    {
        public Dictionary<Guid, Group> Items { get; } = new();

        public Task<IReadOnlyList<Group>> ListAsync() => Task.FromResult<IReadOnlyList<Group>>(Items.Values.ToList());
        public Task<Group?> GetAsync(Guid id) => Task.FromResult(Items.GetValueOrDefault(id));
        public Task AddAsync(Group group) { Items.Add(group.Id, group); return Task.CompletedTask; }
        public Task UpdateAsync(Group group) { Items[group.Id] = group; return Task.CompletedTask; }
        public Task DeleteAsync(Guid id) { Items.Remove(id); return Task.CompletedTask; }
    }

    public sealed class InMemoryHistoryStore : IConfigHistoryStore
    {
        public InMemoryConfiguration Owner { get; set; } = null!;
        private int _current;
        private readonly SortedDictionary<int, (ConfigRevisionInfo Info, ConfigSnapshot Snapshot)> _revisions = new();

        public List<string> Summaries => _revisions.Values.Select(r => r.Info.Summary).ToList();

        public Task<int> GetCurrentSequenceAsync() => Task.FromResult(_current);
        public Task SetCurrentSequenceAsync(int sequence) { _current = sequence; return Task.CompletedTask; }

        public Task<ConfigSnapshot> CaptureAsync()
            => Task.FromResult(new ConfigSnapshot(
                Owner.StubRepository.Items.Values.ToList(),
                Owner.GroupRepository.Items.Values.ToList()));

        public Task RestoreAsync(ConfigSnapshot snapshot)
        {
            Owner.StubRepository.Items.Clear();
            foreach (var stub in snapshot.Stubs) Owner.StubRepository.Items[stub.Id] = stub;
            Owner.GroupRepository.Items.Clear();
            foreach (var group in snapshot.Groups) Owner.GroupRepository.Items[group.Id] = group;
            return Task.CompletedTask;
        }

        public Task AppendRevisionAsync(int sequence, string summary, ConfigSnapshot snapshot)
        {
            _revisions[sequence] = (new ConfigRevisionInfo(sequence, DateTimeOffset.UtcNow, summary), snapshot);
            return Task.CompletedTask;
        }

        public Task TruncateAfterAsync(int sequence)
        {
            foreach (var key in _revisions.Keys.Where(k => k > sequence).ToList()) _revisions.Remove(key);
            return Task.CompletedTask;
        }

        public Task<ConfigSnapshot?> GetRevisionSnapshotAsync(int sequence)
            => Task.FromResult(_revisions.TryGetValue(sequence, out var r) ? r.Snapshot : null);

        public Task<IReadOnlyList<ConfigRevisionInfo>> ListRevisionsAsync()
            => Task.FromResult<IReadOnlyList<ConfigRevisionInfo>>(_revisions.Values.Select(r => r.Info).ToList());
    }

    /// <summary>Accepts "valid" (adds one stub named "imported") and rejects anything else.</summary>
    public sealed class FakePorter : IConfigPorter
    {
        public InMemoryConfiguration Owner { get; set; } = null!;

        public Task<string> ExportJsonAsync() => Task.FromResult("export");

        public Task ImportJsonAsync(string json, ImportMode mode)
        {
            if (json != "valid") throw new InvalidOperationException("The file is not valid JSON.");

            var stub = StubDraft.ForNewStub().ToStub();
            stub.Name = "imported";
            Owner.StubRepository.Items[stub.Id] = stub;
            return Task.CompletedTask;
        }
    }
}
