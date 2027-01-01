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
}

/// <summary>
/// Something happened to a task. <see cref="AffectedUserIds"/> are the regular users who
/// should hear about it (the assignee, and the previous assignee after a reassignment);
/// admins see every task and are always told.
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
