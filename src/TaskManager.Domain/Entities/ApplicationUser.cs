using Microsoft.AspNetCore.Identity;

namespace TaskManager.Domain.Entities;

public class ApplicationUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    /// <summary>Tasks this user is responsible for.</summary>
    public ICollection<TaskItem> AssignedTasks { get; set; } = [];

    /// <summary>Tasks this user created (for regular users this matches AssignedTasks).</summary>
    public ICollection<TaskItem> CreatedTasks { get; set; } = [];
}
