using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TaskManager.Application.Categories;
using TaskManager.Application.Common.Exceptions;
using TaskManager.Application.Common.Interfaces;
using TaskManager.Application.Common.Models;
using TaskManager.Domain.Entities;
using TaskManager.Domain.Enums;

namespace TaskManager.Application.Tasks;

public sealed partial class TaskService(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ITaskNotifier notifier,
    ILogger<TaskService> logger) : ITaskService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task<PagedResult<TaskDto>> GetTasksAsync(TaskQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var now = Now;
        var tasks = Filter(VisibleTasks(), query, now);

        var total = await tasks.CountAsync(cancellationToken);
        var pageSize = Math.Clamp(query.PageSize, 1, TaskQuery.MaxPageSize);
        var page = Math.Max(query.Page, 1);

        var items = await Sort(tasks, query.SortBy, query.SortDescending)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(ToDto(now))
            .ToListAsync(cancellationToken);

        return new PagedResult<TaskDto>(items, page, pageSize, total);
    }

    public async Task<TaskDto> GetTaskAsync(Guid id, CancellationToken cancellationToken = default) =>
        await VisibleTasks()
            .Where(t => t.Id == id)
            .Select(ToDto(Now))
            .FirstOrDefaultAsync(cancellationToken)
        ?? throw new NotFoundException("Task", id);

    public async Task<TaskDto> CreateTaskAsync(CreateTaskRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var userId = currentUser.UserId;
        var assigneeId = await ResolveAssigneeAsync(request.AssignedToId, currentAssigneeId: null, cancellationToken);
        await EnsureCategoryExistsAsync(request.CategoryId, cancellationToken);

        var task = new TaskItem
        {
            Title = request.Title.Trim(),
            Description = NormalizeDescription(request.Description),
            Priority = request.Priority,
            Status = request.Status,
            DueDate = DateTimeUtc.Normalize(request.DueDate),
            CategoryId = request.CategoryId,
            AssignedToId = assigneeId,
            CreatedById = userId,
        };

        db.Tasks.Add(task);
        await db.SaveChangesAsync(cancellationToken);

        LogTaskCreated(logger, task.Id, userId, assigneeId);
        await NotifyAsync(TaskChangeKind.Created, task, [assigneeId]);
        return await GetTaskAsync(task.Id, cancellationToken);
    }

    public async Task<TaskDto> UpdateTaskAsync(Guid id, UpdateTaskRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var task = await FindVisibleTaskAsync(id, cancellationToken);
        var previousAssigneeId = task.AssignedToId;
        var assigneeId = await ResolveAssigneeAsync(request.AssignedToId, task.AssignedToId, cancellationToken);
        await EnsureCategoryExistsAsync(request.CategoryId, cancellationToken);

        task.Title = request.Title.Trim();
        task.Description = NormalizeDescription(request.Description);
        task.Priority = request.Priority;
        task.Status = request.Status;
        task.DueDate = DateTimeUtc.Normalize(request.DueDate);
        task.CategoryId = request.CategoryId;
        task.AssignedToId = assigneeId;

        await db.SaveChangesAsync(cancellationToken);

        LogTaskUpdated(logger, task.Id, currentUser.UserId);
        await NotifyAsync(TaskChangeKind.Updated, task, [assigneeId]);
        if (previousAssigneeId != assigneeId)
        {
            // The previous assignee can no longer see the task, so they get only its id.
            await notifier.NotifyAsync(
                new TaskChange(TaskChangeKind.Unassigned, task.Id, string.Empty, default, [previousAssigneeId]),
                CancellationToken.None);
        }

        return await GetTaskAsync(task.Id, cancellationToken);
    }

    public async Task<TaskDto> UpdateStatusAsync(Guid id, UpdateTaskStatusRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var status = request.Status ?? throw new ValidationException(nameof(request.Status), "Status is required.");

        var task = await FindVisibleTaskAsync(id, cancellationToken);
        var previous = task.Status;
        task.Status = status;
        await db.SaveChangesAsync(cancellationToken);

        LogStatusChanged(logger, task.Id, previous, status, currentUser.UserId);
        await NotifyAsync(TaskChangeKind.StatusChanged, task, [task.AssignedToId]);
        return await GetTaskAsync(task.Id, cancellationToken);
    }

    public async Task DeleteTaskAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var task = await FindVisibleTaskAsync(id, cancellationToken);

        db.Tasks.Remove(task);
        await db.SaveChangesAsync(cancellationToken);

        LogTaskDeleted(logger, id, currentUser.UserId);
        await NotifyAsync(TaskChangeKind.Deleted, task, [task.AssignedToId]);
    }

    // The change is already committed, so other clients are told even if this request is
    // cancelled meanwhile.
    private Task NotifyAsync(TaskChangeKind kind, TaskItem task, Guid[] affectedUserIds) =>
        notifier.NotifyAsync(
            new TaskChange(kind, task.Id, task.Title, task.Status, affectedUserIds.Distinct().ToArray()),
            CancellationToken.None);

    private IQueryable<TaskItem> VisibleTasks() => db.Tasks.VisibleTo(currentUser);

    private async Task<TaskItem> FindVisibleTaskAsync(Guid id, CancellationToken cancellationToken) =>
        await VisibleTasks().FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
        ?? throw new NotFoundException("Task", id);

    /// <summary>
    /// Applies the assignment rules: users can only assign to themselves; admins can assign
    /// to any existing user. A null request keeps the current assignee (or the caller for new tasks).
    /// </summary>
    private async Task<Guid> ResolveAssigneeAsync(Guid? requestedId, Guid? currentAssigneeId, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var fallback = currentAssigneeId ?? userId;

        if (requestedId is null || requestedId == fallback)
        {
            return fallback;
        }

        if (!currentUser.IsAdmin)
        {
            throw new ForbiddenException("Only admins can assign tasks to other users.");
        }

        var exists = await db.Users.AnyAsync(u => u.Id == requestedId, cancellationToken);
        if (!exists)
        {
            throw new ValidationException(nameof(CreateTaskRequest.AssignedToId), "The selected user does not exist.");
        }

        return requestedId.Value;
    }

    private async Task EnsureCategoryExistsAsync(Guid? categoryId, CancellationToken cancellationToken)
    {
        if (categoryId is null)
        {
            return;
        }

        if (!await db.Categories.AnyAsync(c => c.Id == categoryId, cancellationToken))
        {
            throw new ValidationException(nameof(CreateTaskRequest.CategoryId), "The selected category does not exist.");
        }
    }

    private static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    internal static IQueryable<TaskItem> Filter(IQueryable<TaskItem> tasks, TaskQuery query, DateTime now)
    {
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            tasks = tasks.Where(t => t.Title.Contains(term) || (t.Description != null && t.Description.Contains(term)));
        }

        if (query.Status is { } status)
        {
            tasks = tasks.Where(t => t.Status == status);
        }

        if (query.Priority is { } priority)
        {
            tasks = tasks.Where(t => t.Priority == priority);
        }

        if (query.CategoryId is { } categoryId)
        {
            tasks = tasks.Where(t => t.CategoryId == categoryId);
        }

        if (query.AssignedToId is { } assigneeId)
        {
            tasks = tasks.Where(t => t.AssignedToId == assigneeId);
        }

        if (DateTimeUtc.Normalize(query.DueFrom) is { } dueFrom)
        {
            tasks = tasks.Where(t => t.DueDate >= dueFrom);
        }

        if (DateTimeUtc.Normalize(query.DueTo) is { } dueTo)
        {
            tasks = tasks.Where(t => t.DueDate <= dueTo);
        }

        if (query.Overdue is { } overdue)
        {
            tasks = overdue
                ? tasks.Where(t => t.DueDate < now && t.Status != TaskItemStatus.Completed)
                : tasks.Where(t => t.DueDate == null || t.DueDate >= now || t.Status == TaskItemStatus.Completed);
        }

        return tasks;
    }

    // Status and priority are stored as strings, so sort by their rank rather than alphabetically.
    private static readonly Expression<Func<TaskItem, int>> PriorityRank = t =>
        t.Priority == TaskPriority.Critical ? 3
        : t.Priority == TaskPriority.High ? 2
        : t.Priority == TaskPriority.Medium ? 1
        : 0;

    private static readonly Expression<Func<TaskItem, int>> StatusRank = t =>
        t.Status == TaskItemStatus.Completed ? 2
        : t.Status == TaskItemStatus.InProgress ? 1
        : 0;

    internal static IQueryable<TaskItem> Sort(IQueryable<TaskItem> tasks, TaskSortField field, bool descending)
    {
        var sorted = field switch
        {
            // Tasks without a due date always go last.
            TaskSortField.DueDate => descending
                ? tasks.OrderBy(t => t.DueDate == null).ThenByDescending(t => t.DueDate)
                : tasks.OrderBy(t => t.DueDate == null).ThenBy(t => t.DueDate),
            TaskSortField.Priority => tasks.OrderBy(PriorityRank, descending),
            TaskSortField.Status => tasks.OrderBy(StatusRank, descending),
            TaskSortField.Title => tasks.OrderBy(t => t.Title, descending),
            TaskSortField.UpdatedAt => tasks.OrderBy(t => t.UpdatedAt, descending),
            _ => tasks.OrderBy(t => t.CreatedAt, descending),
        };

        // Stable order so pages never overlap or skip tasks.
        return sorted.ThenBy(t => t.Id);
    }

    private static Expression<Func<TaskItem, TaskDto>> ToDto(DateTime now) => t => new TaskDto(
        t.Id,
        t.Title,
        t.Description,
        t.Status,
        t.Priority,
        t.DueDate,
        t.Category == null ? null : new CategoryDto(t.Category.Id, t.Category.Name, t.Category.Color),
        new UserSummaryDto(t.AssignedTo!.Id, t.AssignedTo.FullName, t.AssignedTo.Email ?? string.Empty),
        new UserSummaryDto(t.CreatedBy!.Id, t.CreatedBy.FullName, t.CreatedBy.Email ?? string.Empty),
        t.CreatedAt,
        t.UpdatedAt,
        t.CompletedAt,
        t.DueDate != null && t.DueDate < now && t.Status != TaskItemStatus.Completed);

    [LoggerMessage(Level = LogLevel.Information, Message = "Task {TaskId} created by {UserId} and assigned to {AssigneeId}")]
    private static partial void LogTaskCreated(ILogger logger, Guid taskId, Guid userId, Guid assigneeId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Task {TaskId} updated by {UserId}")]
    private static partial void LogTaskUpdated(ILogger logger, Guid taskId, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Task {TaskId} status changed from {From} to {To} by {UserId}")]
    private static partial void LogStatusChanged(ILogger logger, Guid taskId, TaskItemStatus from, TaskItemStatus to, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Task {TaskId} deleted by {UserId}")]
    private static partial void LogTaskDeleted(ILogger logger, Guid taskId, Guid userId);
}
