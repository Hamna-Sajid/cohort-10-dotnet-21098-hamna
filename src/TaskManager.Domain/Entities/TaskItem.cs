using TaskManager.Domain.Enums;

namespace TaskManager.Domain.Entities;

public class TaskItem
{
    public Guid Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public TaskItemStatus Status { get; set; } = TaskItemStatus.Pending;

    public TaskPriority Priority { get; set; } = TaskPriority.Medium;

    public DateTime? DueDate { get; set; }

    public Guid? CategoryId { get; set; }
    public Category? Category { get; set; }

    public Guid AssignedToId { get; set; }
    public ApplicationUser? AssignedTo { get; set; }

    public Guid CreatedById { get; set; }
    public ApplicationUser? CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Set when Status moves to Completed, cleared if it moves back.</summary>
    public DateTime? CompletedAt { get; set; }
}
