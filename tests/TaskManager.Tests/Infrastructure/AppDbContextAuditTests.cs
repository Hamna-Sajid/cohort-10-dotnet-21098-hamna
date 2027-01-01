using Microsoft.EntityFrameworkCore;
using TaskManager.Domain.Entities;
using TaskManager.Domain.Enums;
using TaskManager.Infrastructure.Persistence;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Infrastructure;

public class AppDbContextAuditTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private static AppDbContext CreateContext(TimeProvider clock) => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options,
        clock);

    private static TaskItem NewTask(TaskItemStatus status = TaskItemStatus.Pending)
    {
        var userId = Guid.NewGuid();
        return new TaskItem { Title = "Write tests", Status = status, AssignedToId = userId, CreatedById = userId };
    }

    [Fact]
    public async Task New_task_gets_created_and_updated_timestamps()
    {
        var clock = new MutableTimeProvider(Start);
        await using var db = CreateContext(clock);

        var task = NewTask();
        db.Tasks.Add(task);
        await db.SaveChangesAsync();

        Assert.Equal(Start.UtcDateTime, task.CreatedAt);
        Assert.Equal(Start.UtcDateTime, task.UpdatedAt);
        Assert.Null(task.CompletedAt);
    }

    [Fact]
    public async Task Modifying_task_updates_only_UpdatedAt()
    {
        var clock = new MutableTimeProvider(Start);
        await using var db = CreateContext(clock);
        var task = NewTask();
        db.Tasks.Add(task);
        await db.SaveChangesAsync();

        clock.Advance(TimeSpan.FromHours(2));
        task.Title = "Write more tests";
        await db.SaveChangesAsync();

        Assert.Equal(Start.UtcDateTime, task.CreatedAt);
        Assert.Equal(Start.AddHours(2).UtcDateTime, task.UpdatedAt);
    }

    [Fact]
    public async Task Completing_task_sets_CompletedAt_and_reopening_clears_it()
    {
        var clock = new MutableTimeProvider(Start);
        await using var db = CreateContext(clock);
        var task = NewTask();
        db.Tasks.Add(task);
        await db.SaveChangesAsync();

        clock.Advance(TimeSpan.FromDays(1));
        task.Status = TaskItemStatus.Completed;
        await db.SaveChangesAsync();
        Assert.Equal(Start.AddDays(1).UtcDateTime, task.CompletedAt);

        task.Status = TaskItemStatus.InProgress;
        await db.SaveChangesAsync();
        Assert.Null(task.CompletedAt);
    }

    [Fact]
    public async Task Task_created_as_completed_gets_CompletedAt()
    {
        var clock = new MutableTimeProvider(Start);
        await using var db = CreateContext(clock);

        var task = NewTask(TaskItemStatus.Completed);
        db.Tasks.Add(task);
        await db.SaveChangesAsync();

        Assert.Equal(Start.UtcDateTime, task.CompletedAt);
    }
}
