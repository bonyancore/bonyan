using Construction.Kernel;
using Construction.Platform.Contracts;

namespace Construction.Platform.Core.Application.Tasks;

/// <summary>Validation and authorization rules shared by every Platform task action (PLT-220).</summary>
public static class TaskRules
{
    public const string ViewAllPermission = "platform.task.view_all";
    public const string CreatePermission = "platform.task.create";
    public const string ManagePermission = "platform.task.manage";
    public const string CommentCreatePermission = "platform.comment.create";
    public const string CommentModeratePermission = "platform.comment.moderate";

    public const string ApprovalTitleCode = "tasks.titles.approval";
    public const string ApprovalCompletedTitleCode = "tasks.titles.approvalDecided";

    public const int MaxTitleLength = 300;
    public const int MaxDescriptionLength = 4000;
    public const int MaxCommentLength = 4000;
    public const int MaxReasonLength = 500;
    public const int CommentEditWindowMinutes = 15;

    public static Error InvalidStatus() =>
        Error.Validation(PlatformErrorCodes.TaskInvalidFilter, "status must be one of open, in_progress, done, cancelled, snoozed.");

    public static Error InvalidKind() =>
        Error.Validation(PlatformErrorCodes.TaskInvalidFilter, "kind is not a documented task kind.");

    public static Error InvalidPriority() =>
        Error.Validation(PlatformErrorCodes.TaskValidationFailed, "priority must be low, normal, high or urgent.");

    public static Error InvalidTransition(string from, string action) =>
        Error.Conflict(
            PlatformErrorCodes.TaskInvalidTransition,
            $"Task status '{from}' does not allow the '{action}' action.");

    public static Error NotAssigneeOrManager() =>
        Error.Forbidden(
            PlatformErrorCodes.TaskForbidden,
            "Only the assignee or a user with platform.task.manage can perform this action.");

    public static Error PreconditionFailed() =>
        Error.PreconditionFailed(
            PlatformErrorCodes.PreconditionFailed,
            "The task was modified by another request.");

    public static Error SnoozeUntilRequired() =>
        Error.Validation(
            PlatformErrorCodes.TaskSnoozeInvalid,
            "A future snoozedUntil time is required to snooze a task.");

    public static Error SourceRecordInvalid() =>
        Error.Validation(
            PlatformErrorCodes.TaskSourceInvalid,
            "Both entityType and entityId are required for a source record reference.");

    public static Error CommentNotFound() =>
        Error.NotFound(
            PlatformErrorCodes.CommentNotFound, PlatformErrorCodes.English(PlatformErrorCodes.CommentNotFound));

    public static Error CommentForbidden() =>
        Error.Forbidden(
            PlatformErrorCodes.CommentForbidden,
            "Only the comment author or a comment moderator can perform this action.");

    public static Error CommentEditWindowClosed() =>
        Error.Conflict(
            PlatformErrorCodes.CommentEditWindowClosed,
            "The comment edit window has closed.");
}
