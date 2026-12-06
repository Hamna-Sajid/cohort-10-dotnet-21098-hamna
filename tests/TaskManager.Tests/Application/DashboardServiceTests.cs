using TaskManager.Domain.Enums;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Application;

public class DashboardServiceTests
{
    private static async Task<TaskTestHost> SeedAsync()
    {
        var host = new TaskTestHost();
        var now = TaskTestHost.Start.UtcDateTime;

        host.ActAsAlice();
        await host.CreateAsync("A1", status: TaskItemStatus.Pending, dueDate: now.AddDays(-1)); // overdue
        await host.CreateAsync("A2", status: TaskItemStatus.InProgress, dueDate: now.AddDays(3)); // due this week
        await host.CreateAsync("A3", status: TaskItemStatus.Completed, dueDate: now.AddDays(-2)); // done, not overdue

        host.ActAsBob();
        await host.CreateAsync("B1", status: TaskItemStatus.Pending);
        await host.CreateAsync("B2", status: TaskItemStatus.Pending, dueDate: now.AddDays(30));

        return host;
    }

    [Fact]
    public async Task User_sees_counts_for_own_tasks_only()
    {
        await using var host = await SeedAsync();
        host.ActAsAlice();

        var summary = await host.Dashboard.GetSummaryAsync();

        Assert.False(summary.IsAllTasks);
        Assert.Equal(3, summary.Total);
        Assert.Equal(1, summary.Pending);
        Assert.Equal(1, summary.InProgress);
        Assert.Equal(1, summary.Completed);
        Assert.Equal(1, summary.Overdue);
        Assert.Equal(1, summary.DueThisWeek);
    }

    [Fact]
    public async Task Admin_sees_counts_for_all_tasks()
    {
        await using var host = await SeedAsync();
        host.ActAsAdmin();

        var summary = await host.Dashboard.GetSummaryAsync();

        Assert.True(summary.IsAllTasks);
        Assert.Equal(5, summary.Total);
        Assert.Equal(3, summary.Pending);
        Assert.Equal(1, summary.InProgress);
        Assert.Equal(1, summary.Completed);
    }

    [Fact]
    public async Task Empty_dashboard_has_zero_counts()
    {
        await using var host = new TaskTestHost();

        var summary = await host.Dashboard.GetSummaryAsync();

        Assert.Equal(0, summary.Total);
        Assert.Equal(0, summary.Pending);
    }
}
