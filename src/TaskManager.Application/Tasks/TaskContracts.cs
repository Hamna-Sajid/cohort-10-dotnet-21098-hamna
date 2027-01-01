using System.ComponentModel.DataAnnotations;
using TaskManager.Application.Categories;
using TaskManager.Domain.Enums;

namespace TaskManager.Application.Tasks;

public sealed record UserSummaryDto(Guid Id, string FullName, string Email);

public sealed record TaskDto(
    Guid Id,
    string Title,
    string? Description,
    TaskItemStatus Status,
    TaskPriority Priority,
    DateTime? DueDate,
    CategoryDto? Category,
    UserSummaryDto AssignedTo,
    UserSummaryDto CreatedBy,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? CompletedAt,
    bool IsOverdue);

/// <summary>
/// Create a task. <see cref="AssignedToId"/> is only honoured for admins; regular users'
/// tasks are always assigned to themselves.
/// </summary>
public sealed record CreateTaskRequest(
    [Required, StringLength(200, MinimumLength = 1)] string Title,
    [StringLength(4000)] string? Description,
    [EnumDataType(typeof(TaskPriority))] TaskPriority Priority = TaskPriority.Medium,
    [EnumDataType(typeof(TaskItemStatus))] TaskItemStatus Status = TaskItemStatus.Pending,
    DateTime? DueDate = null,
    Guid? CategoryId = null,
    Guid? AssignedToId = null);

/// <summary>
/// Full update of a task. Leaving <see cref="AssignedToId"/> null keeps the current assignee.
/// </summary>
public sealed record UpdateTaskRequest(
    [Required, StringLength(200, MinimumLength = 1)] string Title,
    [StringLength(4000)] string? Description,
    [EnumDataType(typeof(TaskPriority))] TaskPriority Priority,
    [EnumDataType(typeof(TaskItemStatus))] TaskItemStatus Status,
    DateTime? DueDate,
    Guid? CategoryId,
    Guid? AssignedToId = null);

public sealed record UpdateTaskStatusRequest(
    [Required, EnumDataType(typeof(TaskItemStatus))] TaskItemStatus? Status);

public enum TaskSortField
{
    CreatedAt,
    UpdatedAt,
    DueDate,
    Priority,
    Status,
    Title,
}

/// <summary>Search, filter, sort and paging options for the task list.</summary>
public sealed class TaskQuery
{
    public const int MaxPageSize = 100;

    /// <summary>Matches title or description.</summary>
    [StringLength(200)]
    public string? Search { get; init; }

    public TaskItemStatus? Status { get; init; }

    public TaskPriority? Priority { get; init; }

    public Guid? CategoryId { get; init; }

    /// <summary>Filter by assignee. Meaningful for admins; users only ever see their own tasks.</summary>
    public Guid? AssignedToId { get; init; }

    public DateTime? DueFrom { get; init; }

    public DateTime? DueTo { get; init; }

    /// <summary>true: only overdue tasks (past due and not completed).</summary>
    public bool? Overdue { get; init; }

    public TaskSortField SortBy { get; init; } = TaskSortField.CreatedAt;

    public bool SortDescending { get; init; } = true;

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; init; } = 20;
}
