using TaskManager.Domain.Enums;

namespace TaskManager.Application.Tasks;

public enum TaskChangeKind
{
    Created,
    Updated,
    StatusChanged,
    Deleted,

    /// <summary>Many tasks arrived at once from a file; TaskId is empty and Count says how many.</summary>
    Imported,

    /// <summary>
    /// The task was reassigned away from the affected users, who can no longer see it. Carries
    /// only the task id (no title or status), and is sent to those users only, not to admins.
    /// </summary>
    Unassigned,
}

/// <summary>
/// Something happened to a task. <see cref="AffectedUserIds"/> are the regular users who
/// should hear about it (the assignee); admins see every task and are always told, except
/// for <see cref="TaskChangeKind.Unassigned"/>, which goes only to the previous assignee.
/// </summary>
public sealed record TaskChange(
    TaskChangeKind Kind,
    Guid TaskId,
    string Title,
    TaskItemStatus Status,
    IReadOnlyCollection<Guid> AffectedUserIds,
    int Count = 1);

/// <summary>Pushes task changes to connected clients (implemented with SignalR in the API).</summary>
public interface ITaskNotifier
{
    /// <summary>Must not throw: a failed notification never fails the change itself.</summary>
    Task NotifyAsync(TaskChange change, CancellationToken cancellationToken = default);
}
