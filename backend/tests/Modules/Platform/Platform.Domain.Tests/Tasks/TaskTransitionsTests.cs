using Construction.Platform.Core.Application.Tasks;
using Xunit;

namespace Construction.Platform.Domain.Tests.Tasks;

public sealed class TaskTransitionsTests
{
    [Theory]
    [InlineData("open", true)]
    [InlineData("in_progress", false)]
    [InlineData("snoozed", false)]
    [InlineData("done", false)]
    [InlineData("cancelled", false)]
    public void CanStart_only_allows_open(string status, bool expected) =>
        Assert.Equal(expected, TaskTransitions.CanStart(status));

    [Theory]
    [InlineData("open", true)]
    [InlineData("in_progress", true)]
    [InlineData("snoozed", true)]
    [InlineData("done", false)]
    [InlineData("cancelled", false)]
    public void CanComplete_allows_active_and_snoozed_only(string status, bool expected) =>
        Assert.Equal(expected, TaskTransitions.CanComplete(status));

    [Theory]
    [InlineData("open", true)]
    [InlineData("in_progress", true)]
    [InlineData("snoozed", false)]
    [InlineData("done", false)]
    [InlineData("cancelled", false)]
    public void CanSnooze_allows_open_and_in_progress_only(string status, bool expected) =>
        Assert.Equal(expected, TaskTransitions.CanSnooze(status));

    [Theory]
    [InlineData("open", "todo")]
    [InlineData("in_progress", "doing")]
    [InlineData("snoozed", "waiting")]
    [InlineData("done", "done")]
    [InlineData("cancelled", null)]
    public void ColumnOf_maps_backend_status_to_board_column(string status, string? expected) =>
        Assert.Equal(expected, TaskTransitions.ColumnOf(status));

    [Theory]
    [InlineData("procurement.supplier_invoice", "money")]
    [InlineData("procurement.purchase_order", "procurement")]
    [InlineData("planning.activity", "site")]
    [InlineData("docs.document", "quality")]
    [InlineData("contracts.contract", "money")]
    [InlineData(null, null)]
    public void ModuleOfEntityType_maps_source_module(string? entityType, string? expected) =>
        Assert.Equal(expected, TaskTransitions.ModuleOfEntityType(entityType));

    [Theory]
    [InlineData("snoozed", true)]
    [InlineData("open", false)]
    [InlineData("in_progress", false)]
    [InlineData("done", false)]
    [InlineData("cancelled", false)]
    public void CanResume_only_allows_snoozed(string status, bool expected) =>
        Assert.Equal(expected, TaskTransitions.CanResume(status));

    [Fact]
    public void Comment_rules_use_canonical_platform_codes()
    {
        Assert.Equal("platform.comment_not_found", TaskRules.CommentNotFound().Code);
        Assert.Equal("platform.comment_forbidden", TaskRules.CommentForbidden().Code);
        Assert.Equal("platform.comment_edit_window_closed", TaskRules.CommentEditWindowClosed().Code);
        Assert.Equal(15, TaskRules.CommentEditWindowMinutes);
    }

    [Fact]
    public void Done_and_cancelled_are_final()
    {
        Assert.True(TaskTransitions.IsFinal(TaskTransitions.Done));
        Assert.True(TaskTransitions.IsFinal(TaskTransitions.Cancelled));
        Assert.False(TaskTransitions.IsFinal(TaskTransitions.Open));
        Assert.False(TaskTransitions.IsFinal(TaskTransitions.InProgress));
        Assert.False(TaskTransitions.IsFinal(TaskTransitions.Snoozed));
    }

    [Fact]
    public void Rules_validation_messages_use_canonical_platform_codes()
    {
        Assert.Equal("platform.task_invalid_transition", TaskRules.InvalidTransition("done", "start").Code);
        Assert.Equal("platform.task_forbidden", TaskRules.NotAssigneeOrManager().Code);
        Assert.Equal("platform.task_snooze_invalid", TaskRules.SnoozeUntilRequired().Code);
        Assert.Equal("platform.task_source_invalid", TaskRules.SourceRecordInvalid().Code);
    }
}
