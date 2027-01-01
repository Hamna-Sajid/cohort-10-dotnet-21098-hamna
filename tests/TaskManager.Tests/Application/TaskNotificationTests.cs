using TaskManager.Application.Common.Exceptions;
using TaskManager.Application.Tasks;
using TaskManager.Domain.Enums;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Application;

public sealed class TaskNotificationTests
{
    [Fact]
    public async Task Creating_a_task_notifies_its_assignee()
    {
        await using var host = new TaskTestHost();

        var task = await host.CreateAsync("Write report");

        var change = Assert.Single(host.Notifications.Changes);
        Assert.Equal(new[] { host.Alice.Id }, change.AffectedUserIds);
        Assert.Equal((TaskChangeKind.Created, task.Id, "Write report", TaskItemStatus.Pending),
            (change.Kind, change.TaskId, change.Title, change.Status));
    }

    [Fact]
    public async Task Admin_assigning_a_new_task_notifies_the_assignee_not_the_admin()
    {
        await using var host = new TaskTestHost();
        host.ActAsAdmin();

        await host.CreateAsync("For Bob", assignedToId: host.Bob.Id);

        Assert.Equal(new[] { host.Bob.Id }, host.Notifications.Last.AffectedUserIds);
    }

    [Fact]
    public async Task Reassigning_sends_the_new_content_only_to_the_new_assignee()
    {
        await using var host = new TaskTestHost();
        var task = await host.CreateAsync("Hand over");
        host.ActAsAdmin();
        host.Notifications.Clear();

        await host.Tasks.UpdateTaskAsync(task.Id, new UpdateTaskRequest("Secret new title", null, TaskPriority.Medium, TaskItemStatus.Pending, null, null, host.Bob.Id));

        Assert.Equal(2, host.Notifications.Changes.Count);
        var updated = host.Notifications.Changes[0];
        Assert.Equal((TaskChangeKind.Updated, "Secret new title"), (updated.Kind, updated.Title));
        Assert.Equal(new[] { host.Bob.Id }, updated.AffectedUserIds);

        // The previous assignee is told only that the task left their list: no title, no status.
        var unassigned = host.Notifications.Changes[1];
        Assert.Equal((TaskChangeKind.Unassigned, task.Id, string.Empty), (unassigned.Kind, unassigned.TaskId, unassigned.Title));
        Assert.Equal(new[] { host.Alice.Id }, unassigned.AffectedUserIds);
    }

    [Fact]
    public async Task An_edit_without_reassignment_names_the_assignee_once()
    {
        await using var host = new TaskTestHost();
        var task = await host.CreateAsync("Edit me");

        await host.Tasks.UpdateTaskAsync(task.Id, new UpdateTaskRequest("Edited", null, TaskPriority.High, TaskItemStatus.Pending, null, null));

        Assert.Equal(new[] { host.Alice.Id }, host.Notifications.Last.AffectedUserIds);
        Assert.Equal("Edited", host.Notifications.Last.Title);
    }

    [Fact]
    public async Task Status_changes_carry_the_new_status()
    {
        await using var host = new TaskTestHost();
        var task = await host.CreateAsync("Finish me");

        await host.Tasks.UpdateStatusAsync(task.Id, new UpdateTaskStatusRequest(TaskItemStatus.Completed));

        Assert.Equal((TaskChangeKind.StatusChanged, TaskItemStatus.Completed), (host.Notifications.Last.Kind, host.Notifications.Last.Status));
    }

    [Fact]
    public async Task Deleting_notifies_with_the_deleted_tasks_title()
    {
        await using var host = new TaskTestHost();
        var task = await host.CreateAsync("Remove me");

        await host.Tasks.DeleteTaskAsync(task.Id);

        Assert.Equal((TaskChangeKind.Deleted, task.Id, "Remove me"), (host.Notifications.Last.Kind, host.Notifications.Last.TaskId, host.Notifications.Last.Title));
    }

    [Fact]
    public async Task Rejected_changes_notify_nobody()
    {
        await using var host = new TaskTestHost();
        var task = await host.CreateAsync("Alice's");
        host.Notifications.Clear();
        host.ActAsBob();

        await Assert.ThrowsAsync<NotFoundException>(() => host.Tasks.DeleteTaskAsync(task.Id));
        await Assert.ThrowsAsync<ForbiddenException>(() => host.CreateAsync("Sneaky", assignedToId: host.Alice.Id));

        Assert.Empty(host.Notifications.Changes);
    }
}
