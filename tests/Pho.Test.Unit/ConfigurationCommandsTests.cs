using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace Pho.Test.Unit;

public class ConfigurationCommandsTests
{
    private readonly InMemoryConfiguration _config = new();

    private static StubDraft Draft(string name = "orders", string path = "/orders", Guid? groupId = null)
        => new() { Name = name, Path = path, GroupId = groupId };

    [Fact]
    public async Task Saving_a_new_stub_creates_it_and_records_one_revision()
    {
        var stub = await _config.Commands.SaveStubAsync(Draft());

        _config.StubRepository.Items.Should().ContainKey(stub.Id);
        _config.Summaries.Should().Equal("Saved stub 'orders'");
    }

    [Fact]
    public async Task Saving_an_invalid_stub_is_rejected_with_the_editor_errors_and_changes_nothing()
    {
        var act = () => _config.Commands.SaveStubAsync(Draft(path: " "));

        (await act.Should().ThrowAsync<CommandRejectedException>())
            .Which.Errors.Should().Equal("Path is required.");
        _config.StubRepository.Items.Should().BeEmpty();
        _config.Summaries.Should().BeEmpty();
    }

    [Fact]
    public async Task A_stub_saved_without_a_name_is_named_after_its_method_and_path()
    {
        var stub = await _config.Commands.SaveStubAsync(Draft(name: ""));

        stub.Name.Should().Be("GET /orders");
        _config.Summaries.Should().Equal("Saved stub 'GET /orders'");
    }

    [Fact]
    public async Task Saving_an_existing_stub_updates_it_in_place()
    {
        var stub = await _config.Commands.SaveStubAsync(Draft());
        var edit = StubDraft.From(stub);
        edit.Status = 201;

        var saved = await _config.Commands.SaveStubAsync(edit);

        saved.Id.Should().Be(stub.Id);
        _config.StubRepository.Items.Should().ContainSingle()
            .Which.Value.Response.Status.Should().Be(201);
        _config.Summaries.Should().Equal("Saved stub 'orders'", "Saved stub 'orders'");
    }

    [Fact]
    public async Task Saving_into_a_group_that_does_not_exist_is_rejected()
    {
        var missing = Guid.NewGuid();

        var act = () => _config.Commands.SaveStubAsync(Draft(groupId: missing));

        (await act.Should().ThrowAsync<CommandRejectedException>())
            .Which.Errors.Should().Equal($"Group {missing} does not exist.");
        _config.StubRepository.Items.Should().BeEmpty();
        _config.Summaries.Should().BeEmpty();
    }

    [Fact]
    public async Task Saving_a_stub_that_does_not_exist_is_rejected()
    {
        var draft = StubDraft.From(StubDraft.ForNewStub().ToStub());

        var act = () => _config.Commands.SaveStubAsync(draft);

        (await act.Should().ThrowAsync<CommandRejectedException>())
            .Which.Errors.Should().Equal($"Stub {draft.Id} does not exist.");
        _config.Summaries.Should().BeEmpty();
    }

    [Fact]
    public async Task Duplicating_a_stub_adds_a_copy_and_records_one_revision()
    {
        var stub = await _config.Commands.SaveStubAsync(Draft());

        var copy = await _config.Commands.DuplicateStubAsync(stub.Id);

        copy.Id.Should().NotBe(stub.Id);
        _config.StubRepository.Items.Should().HaveCount(2);
        _config.Summaries.Last().Should().Be($"Duplicated stub '{copy.Name}'");
    }

    [Fact]
    public async Task Duplicating_a_stub_that_does_not_exist_is_rejected()
    {
        var missing = Guid.NewGuid();

        var act = () => _config.Commands.DuplicateStubAsync(missing);

        (await act.Should().ThrowAsync<CommandRejectedException>())
            .Which.Errors.Should().Equal($"Stub {missing} does not exist.");
        _config.Summaries.Should().BeEmpty();
    }

    [Fact]
    public async Task Disabling_one_stub_records_it_by_name()
    {
        var stub = await _config.Commands.SaveStubAsync(Draft());

        var changed = await _config.Commands.SetEnabledAsync(new[] { stub.Id }, enabled: false);

        changed.Should().Be(1);
        _config.StubRepository.Items[stub.Id].Enabled.Should().BeFalse();
        _config.Summaries.Last().Should().Be("Disabled stub 'orders'");
    }

    [Fact]
    public async Task Enabling_a_group_enables_every_stub_inside_it_in_one_revision()
    {
        var group = await _config.Commands.AddGroupAsync("billing", parentId: null);
        var a = Draft("a", "/a", group.Id);
        var b = Draft("b", "/b", group.Id);
        a.Enabled = b.Enabled = false;
        await _config.Commands.SaveStubAsync(a);
        await _config.Commands.SaveStubAsync(b);

        var changed = await _config.Commands.SetEnabledAsync(new[] { group.Id }, enabled: true);

        changed.Should().Be(2);
        _config.StubRepository.Items.Values.Should().OnlyContain(s => s.Enabled);
        _config.Summaries.Last().Should().Be("Enabled 2 stubs");
    }

    [Fact]
    public async Task Enabling_stubs_that_are_already_enabled_records_nothing()
    {
        var stub = await _config.Commands.SaveStubAsync(Draft());

        var changed = await _config.Commands.SetEnabledAsync(new[] { stub.Id }, enabled: true);

        changed.Should().Be(0);
        _config.Summaries.Should().HaveCount(1);
    }

    [Fact]
    public async Task Enabling_an_unknown_id_is_rejected()
    {
        var missing = Guid.NewGuid();

        var act = () => _config.Commands.SetEnabledAsync(new[] { missing }, enabled: true);

        (await act.Should().ThrowAsync<CommandRejectedException>())
            .Which.Errors.Should().Equal($"No stub or group has id {missing}.");
    }

    [Fact]
    public async Task Adding_a_group_records_it_with_its_parent()
    {
        var parent = await _config.Commands.AddGroupAsync("billing", parentId: null);

        var child = await _config.Commands.AddGroupAsync("  invoices ", parent.Id);

        child.Name.Should().Be("invoices");
        child.ParentGroupId.Should().Be(parent.Id);
        _config.Summaries.Should().Equal("Added group 'billing'", "Added group 'invoices' inside 'billing'");
    }

    [Fact]
    public async Task Adding_a_group_without_a_name_or_under_an_unknown_parent_is_rejected()
    {
        var missing = Guid.NewGuid();

        var blank = () => _config.Commands.AddGroupAsync(" ", parentId: null);
        var orphan = () => _config.Commands.AddGroupAsync("x", missing);

        (await blank.Should().ThrowAsync<CommandRejectedException>())
            .Which.Errors.Should().Equal("Group name is required.");
        (await orphan.Should().ThrowAsync<CommandRejectedException>())
            .Which.Errors.Should().Equal($"Group {missing} does not exist.");
        _config.GroupRepository.Items.Should().BeEmpty();
        _config.Summaries.Should().BeEmpty();
    }

    [Fact]
    public async Task Deleting_a_group_cascades_in_one_revision()
    {
        var group = await _config.Commands.AddGroupAsync("billing", parentId: null);
        await _config.Commands.SaveStubAsync(Draft("a", "/a", group.Id));

        var plan = await _config.Commands.DeleteAsync(new[] { group.Id });

        plan.Describe().Should().Be("1 group and 1 stub");
        _config.GroupRepository.Items.Should().BeEmpty();
        _config.StubRepository.Items.Should().BeEmpty();
        _config.Summaries.Last().Should().Be("Deleted 1 group and 1 stub");
    }

    [Fact]
    public async Task Deleting_an_unknown_id_is_rejected_and_deletes_nothing()
    {
        var stub = await _config.Commands.SaveStubAsync(Draft());
        var missing = Guid.NewGuid();

        var act = () => _config.Commands.DeleteAsync(new[] { stub.Id, missing });

        (await act.Should().ThrowAsync<CommandRejectedException>())
            .Which.Errors.Should().Equal($"No stub or group has id {missing}.");
        _config.StubRepository.Items.Should().ContainKey(stub.Id);
        _config.Summaries.Should().HaveCount(1);
    }

    [Fact]
    public async Task Moving_one_row_records_its_label_and_destination()
    {
        var group = await _config.Commands.AddGroupAsync("billing", parentId: null);
        var stub = await _config.Commands.SaveStubAsync(Draft());

        var moved = await _config.Commands.MoveAsync(new[] { stub.Id }, group.Id);

        moved.Should().Be(1);
        _config.StubRepository.Items[stub.Id].GroupId.Should().Be(group.Id);
        _config.Summaries.Last().Should().Be("Moved 'orders' to 'billing'");
    }

    [Fact]
    public async Task Moving_several_rows_to_the_top_level_records_the_count()
    {
        var group = await _config.Commands.AddGroupAsync("billing", parentId: null);
        var a = await _config.Commands.SaveStubAsync(Draft("a", "/a", group.Id));
        var b = await _config.Commands.SaveStubAsync(Draft("b", "/b", group.Id));

        var moved = await _config.Commands.MoveAsync(new[] { a.Id, b.Id }, targetGroupId: null);

        moved.Should().Be(2);
        _config.Summaries.Last().Should().Be("Moved 2 rows to the top level");
    }

    [Fact]
    public async Task A_move_that_changes_nothing_records_nothing()
    {
        var stub = await _config.Commands.SaveStubAsync(Draft());

        var moved = await _config.Commands.MoveAsync(new[] { stub.Id }, targetGroupId: null);

        moved.Should().Be(0);
        _config.Summaries.Should().HaveCount(1);
    }

    [Fact]
    public async Task Moving_into_an_unknown_group_is_rejected()
    {
        var stub = await _config.Commands.SaveStubAsync(Draft());
        var missing = Guid.NewGuid();

        var act = () => _config.Commands.MoveAsync(new[] { stub.Id }, missing);

        (await act.Should().ThrowAsync<CommandRejectedException>())
            .Which.Errors.Should().Equal($"Group {missing} does not exist.");
    }

    [Fact]
    public async Task Importing_records_one_revision_naming_the_mode()
    {
        await _config.Commands.ImportAsync("valid", ImportMode.Merge);

        _config.StubRepository.Items.Values.Should().ContainSingle(s => s.Name == "imported");
        _config.Summaries.Should().Equal("Imported configuration (Merge)");
    }

    [Fact]
    public async Task A_rejected_import_reports_the_reason_and_records_nothing()
    {
        var act = () => _config.Commands.ImportAsync("{", ImportMode.ReplaceAll);

        (await act.Should().ThrowAsync<CommandRejectedException>())
            .Which.Errors.Should().Equal("The file is not valid JSON.");
        _config.Summaries.Should().BeEmpty();
    }

    [Fact]
    public async Task Undo_and_redo_report_whether_they_did_anything()
    {
        (await _config.Commands.UndoAsync()).Should().BeFalse();
        await _config.Commands.SaveStubAsync(Draft());

        (await _config.Commands.UndoAsync()).Should().BeTrue();
        _config.StubRepository.Items.Should().BeEmpty();
        (await _config.Commands.RedoAsync()).Should().BeTrue();
        _config.StubRepository.Items.Should().HaveCount(1);
        (await _config.Commands.RedoAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task History_lists_every_revision_and_the_current_position()
    {
        await _config.Commands.SaveStubAsync(Draft());
        await _config.Commands.AddGroupAsync("billing", parentId: null);
        await _config.Commands.UndoAsync();

        var history = await _config.History.ListAsync();

        history.Revisions.Select(r => (r.Sequence, r.Summary)).Should().Equal(
            (1, "Saved stub 'orders'"), (2, "Added group 'billing'"));
        history.CurrentSequence.Should().Be(1);
        history.CanUndo.Should().BeTrue();
        history.CanRedo.Should().BeTrue();
    }
}
