using TaskManager.Application.Common.Interfaces;
using TaskManager.Domain.Entities;

namespace TaskManager.Application.Tasks;

public static class TaskVisibility
{
    /// <summary>
    /// The single rule for which tasks a user may see: admins see all tasks, everyone else only
    /// tasks assigned to them. Used by the task list, task detail and dashboard alike.
    /// </summary>
    public static IQueryable<TaskItem> VisibleTo(this IQueryable<TaskItem> tasks, ICurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(user);

        if (user.IsAdmin)
        {
            return tasks;
        }

        var userId = user.UserId;
        return tasks.Where(t => t.AssignedToId == userId);
    }
}
