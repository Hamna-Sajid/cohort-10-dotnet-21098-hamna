namespace TaskManager.Domain.Enums;

/// <summary>
/// Lifecycle state of a task. Named TaskItemStatus to avoid clashing with
/// System.Threading.Tasks.TaskStatus, which is in scope through implicit usings.
/// </summary>
public enum TaskItemStatus
{
    Pending = 0,
    InProgress = 1,
    Completed = 2
}
