using Microsoft.EntityFrameworkCore;
using TaskManager.Application.Common.Interfaces;
using TaskManager.Application.Tasks;
using TaskManager.Domain.Enums;

namespace TaskManager.Application.Dashboard;

/// <param name="IsAllTasks">True for admins, whose counts cover every task in the system.</param>
public sealed record DashboardSummary(
    bool IsAllTasks,
    int Total,
    int Pending,
    int InProgress,
    int Completed,
    int Overdue,
    int DueThisWeek);

public interface IDashboardService
{
    Task<DashboardSummary> GetSummaryAsync(CancellationToken cancellationToken = default);
}

public sealed class DashboardService(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : IDashboardService
{
    public async Task<DashboardSummary> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var weekFromNow = now.AddDays(7);

        // Same visibility rule as the task list, so the counts always match what the user can open.
        var tasks = db.Tasks.VisibleTo(currentUser);

        var byStatus = await tasks
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, cancellationToken);

        var open = tasks.Where(t => t.Status != TaskItemStatus.Completed && t.DueDate != null);
        var overdue = await open.CountAsync(t => t.DueDate < now, cancellationToken);
        var dueThisWeek = await open.CountAsync(t => t.DueDate >= now && t.DueDate < weekFromNow, cancellationToken);

        return new DashboardSummary(
            IsAllTasks: currentUser.IsAdmin,
            Total: byStatus.Values.Sum(),
            Pending: byStatus.GetValueOrDefault(TaskItemStatus.Pending),
            InProgress: byStatus.GetValueOrDefault(TaskItemStatus.InProgress),
            Completed: byStatus.GetValueOrDefault(TaskItemStatus.Completed),
            Overdue: overdue,
            DueThisWeek: dueThisWeek);
    }
}
