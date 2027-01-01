using TaskManager.Application.Common.Models;

namespace TaskManager.Application.Tasks;

/// <summary>
/// Task operations scoped to the current user: admins see and manage every task,
/// regular users only tasks assigned to them. Tasks outside a user's scope are reported
/// as not found, so their existence is not revealed.
/// </summary>
public interface ITaskService
{
    Task<PagedResult<TaskDto>> GetTasksAsync(TaskQuery query, CancellationToken cancellationToken = default);

    Task<TaskDto> GetTaskAsync(Guid id, CancellationToken cancellationToken = default);

    Task<TaskDto> CreateTaskAsync(CreateTaskRequest request, CancellationToken cancellationToken = default);

    Task<TaskDto> UpdateTaskAsync(Guid id, UpdateTaskRequest request, CancellationToken cancellationToken = default);

    Task<TaskDto> UpdateStatusAsync(Guid id, UpdateTaskStatusRequest request, CancellationToken cancellationToken = default);

    Task DeleteTaskAsync(Guid id, CancellationToken cancellationToken = default);
}
