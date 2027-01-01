using TaskManager.Application.Tasks;

namespace TaskManager.Tests.TestSupport;

/// <summary>Collects task change notifications instead of sending them.</summary>
public sealed class RecordingTaskNotifier : ITaskNotifier
{
    private readonly List<TaskChange> _changes = [];

    public IReadOnlyList<TaskChange> Changes => _changes;

    public TaskChange Last => _changes[^1];

    public Task NotifyAsync(TaskChange change, CancellationToken cancellationToken = default)
    {
        _changes.Add(change);
        return Task.CompletedTask;
    }

    public void Clear() => _changes.Clear();
}
