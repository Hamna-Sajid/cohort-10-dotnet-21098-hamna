using TaskManager.Application.Common.Exceptions;
using TaskManager.Application.Tasks;
using TaskManager.Domain.Enums;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Application;

public class TaskServiceTests
{
    // ---- Creating and assigning -------------------------------------------------------

    [Fact]
    public async Task User_task_is_assigned_to_themselves()
    {
        await using var host = new TaskTestHost();

        var task = await host.CreateAsync("Buy groceries", TaskPriority.High, categoryId: TaskTestHost.WorkCategoryId);

        Assert.Equal(host.Alice.Id, task.AssignedTo.Id);
        Assert.Equal(host.Alice.Id, task.CreatedBy.Id);
        Assert.Equal(TaskPriority.High, task.Priority);
        Assert.Equal("Work", task.Category?.Name);
        Assert.Equal(TaskTestHost.Start.UtcDateTime, task.CreatedAt);
    }

    [Fact]
    public async Task User_cannot_assign_task_to_someone_else()
    {
        await using var host = new TaskTestHost();

        await Assert.ThrowsAsync<ForbiddenException>(() => host.CreateAsync("Sneaky", assignedToId: host.Bob.Id));
        Assert.Empty(host.Db.Tasks);
    }

    [Fact]
    public async Task User_may_name_themselves_as_assignee()
    {
        await using var host = new TaskTestHost();

        var task = await host.CreateAsync("Mine", assignedToId: host.Alice.Id);

        Assert.Equal(host.Alice.Id, task.AssignedTo.Id);
    }

    [Fact]
    public async Task Admin_can_assign_task_to_any_user()
    {
        await using var host = new TaskTestHost();
        host.ActAsAdmin();

        var task = await host.CreateAsync("Quarterly report", assignedToId: host.Bob.Id);

        Assert.Equal(host.Bob.Id, task.AssignedTo.Id);
        Assert.Equal(host.Admin.Id, task.CreatedBy.Id);
    }

    [Fact]
    public async Task Admin_task_without_assignee_is_assigned_to_admin()
    {
        await using var host = new TaskTestHost();
        host.ActAsAdmin();

        var task = await host.CreateAsync("Admin chores");

        Assert.Equal(host.Admin.Id, task.AssignedTo.Id);
    }

    [Fact]
    public async Task Assigning_to_unknown_user_is_a_validation_error()
    {
        await using var host = new TaskTestHost();
        host.ActAsAdmin();

        var error = await Assert.ThrowsAsync<ValidationException>(() => host.CreateAsync("Ghost", assignedToId: Guid.NewGuid()));

        Assert.True(error.Errors.ContainsKey("AssignedToId"));
    }

    [Fact]
    public async Task Unknown_category_is_a_validation_error()
    {
        await using var host = new TaskTestHost();

        var error = await Assert.ThrowsAsync<ValidationException>(() => host.CreateAsync("Lost", categoryId: Guid.NewGuid()));

        Assert.True(error.Errors.ContainsKey("CategoryId"));
    }

    [Fact]
    public async Task Title_and_description_are_trimmed_and_blank_description_is_null()
    {
        await using var host = new TaskTestHost();

        var task = await host.CreateAsync("  Padded  ", description: "   ");

        Assert.Equal("Padded", task.Title);
        Assert.Null(task.Description);
    }

    [Fact]
    public async Task Due_date_without_offset_is_treated_as_utc()
    {
        await using var host = new TaskTestHost();
        var unspecified = new DateTime(2026, 6, 1, 17, 0, 0, DateTimeKind.Unspecified);

        var task = await host.CreateAsync("Deadline", dueDate: unspecified);

        Assert.Equal(DateTimeKind.Utc, task.DueDate!.Value.Kind);
        Assert.Equal(17, task.DueDate.Value.Hour);
    }

    // ---- Visibility --------------------------------------------------------------------

    [Fact]
    public async Task User_cannot_see_other_users_tasks()
    {
        await using var host = new TaskTestHost();
        host.ActAsBob();
        var bobsTask = await host.CreateAsync("Bob's secret");

        host.ActAsAlice();
        await Assert.ThrowsAsync<NotFoundException>(() => host.Tasks.GetTaskAsync(bobsTask.Id));
        var list = await host.Tasks.GetTasksAsync(new TaskQuery());
        Assert.Empty(list.Items);
    }

    [Fact]
    public async Task User_sees_tasks_admin_assigned_to_them()
    {
        await using var host = new TaskTestHost();
        host.ActAsAdmin();
        var assigned = await host.CreateAsync("From admin", assignedToId: host.Alice.Id);

        host.ActAsAlice();
        var task = await host.Tasks.GetTaskAsync(assigned.Id);

        Assert.Equal("From admin", task.Title);
    }

    [Fact]
    public async Task Admin_sees_all_tasks()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("Alice's");
        host.ActAsBob();
        await host.CreateAsync("Bob's");

        host.ActAsAdmin();
        var list = await host.Tasks.GetTasksAsync(new TaskQuery());

        Assert.Equal(2, list.TotalCount);
    }

    // ---- Updating and deleting --------------------------------------------------------

    [Fact]
    public async Task User_can_update_own_task()
    {
        await using var host = new TaskTestHost();
        var task = await host.CreateAsync("Draft");

        host.Clock.Advance(TimeSpan.FromHours(1));
        var updated = await host.Tasks.UpdateTaskAsync(task.Id, new UpdateTaskRequest(
            "Final", "Now with details", TaskPriority.Critical, TaskItemStatus.InProgress, null, TaskTestHost.WorkCategoryId));

        Assert.Equal("Final", updated.Title);
        Assert.Equal(TaskPriority.Critical, updated.Priority);
        Assert.Equal(TaskItemStatus.InProgress, updated.Status);
        Assert.Equal(host.Alice.Id, updated.AssignedTo.Id);
        Assert.Equal(TaskTestHost.Start.AddHours(1).UtcDateTime, updated.UpdatedAt);
    }

    [Fact]
    public async Task User_cannot_reassign_their_task()
    {
        await using var host = new TaskTestHost();
        var task = await host.CreateAsync("Keep me");

        await Assert.ThrowsAsync<ForbiddenException>(() => host.Tasks.UpdateTaskAsync(task.Id, new UpdateTaskRequest(
            "Keep me", null, TaskPriority.Medium, TaskItemStatus.Pending, null, null, host.Bob.Id)));
    }

    [Fact]
    public async Task Admin_can_reassign_a_task()
    {
        await using var host = new TaskTestHost();
        var task = await host.CreateAsync("Handover");

        host.ActAsAdmin();
        var updated = await host.Tasks.UpdateTaskAsync(task.Id, new UpdateTaskRequest(
            "Handover", null, TaskPriority.Medium, TaskItemStatus.Pending, null, null, host.Bob.Id));

        Assert.Equal(host.Bob.Id, updated.AssignedTo.Id);
    }

    [Fact]
    public async Task User_cannot_update_or_delete_other_users_task()
    {
        await using var host = new TaskTestHost();
        host.ActAsBob();
        var task = await host.CreateAsync("Bob's");

        host.ActAsAlice();
        await Assert.ThrowsAsync<NotFoundException>(() => host.Tasks.UpdateStatusAsync(task.Id, new UpdateTaskStatusRequest(TaskItemStatus.Completed)));
        await Assert.ThrowsAsync<NotFoundException>(() => host.Tasks.DeleteTaskAsync(task.Id));
        Assert.Single(host.Db.Tasks);
    }

    [Fact]
    public async Task Status_change_to_completed_sets_completion_time()
    {
        await using var host = new TaskTestHost();
        var task = await host.CreateAsync("Finish me");

        host.Clock.Advance(TimeSpan.FromDays(2));
        var done = await host.Tasks.UpdateStatusAsync(task.Id, new UpdateTaskStatusRequest(TaskItemStatus.Completed));

        Assert.Equal(TaskItemStatus.Completed, done.Status);
        Assert.Equal(TaskTestHost.Start.AddDays(2).UtcDateTime, done.CompletedAt);
    }

    [Fact]
    public async Task Delete_removes_task()
    {
        await using var host = new TaskTestHost();
        var task = await host.CreateAsync("Temporary");

        await host.Tasks.DeleteTaskAsync(task.Id);

        Assert.Empty(host.Db.Tasks);
        await Assert.ThrowsAsync<NotFoundException>(() => host.Tasks.GetTaskAsync(task.Id));
    }

    // ---- Search, filter, sort, page ---------------------------------------------------

    [Fact]
    public async Task Search_matches_title_or_description()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("Write report");
        await host.CreateAsync("Call mum", description: "about the report");
        await host.CreateAsync("Gym");

        var result = await host.Tasks.GetTasksAsync(new TaskQuery { Search = "report" });

        Assert.Equal(2, result.TotalCount);
    }

    [Fact]
    public async Task Filters_by_status_priority_and_category()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("A", TaskPriority.High, TaskItemStatus.InProgress, categoryId: TaskTestHost.WorkCategoryId);
        await host.CreateAsync("B", TaskPriority.High, TaskItemStatus.Pending, categoryId: TaskTestHost.WorkCategoryId);
        await host.CreateAsync("C", TaskPriority.Low, TaskItemStatus.InProgress);

        var result = await host.Tasks.GetTasksAsync(new TaskQuery
        {
            Status = TaskItemStatus.InProgress,
            Priority = TaskPriority.High,
            CategoryId = TaskTestHost.WorkCategoryId,
        });

        Assert.Equal("A", Assert.Single(result.Items).Title);
    }

    [Fact]
    public async Task Overdue_filter_excludes_completed_and_future_tasks()
    {
        await using var host = new TaskTestHost();
        var yesterday = TaskTestHost.Start.UtcDateTime.AddDays(-1);
        await host.CreateAsync("Late", dueDate: yesterday);
        await host.CreateAsync("Late but done", status: TaskItemStatus.Completed, dueDate: yesterday);
        await host.CreateAsync("Future", dueDate: yesterday.AddDays(5));
        await host.CreateAsync("No due date");

        var result = await host.Tasks.GetTasksAsync(new TaskQuery { Overdue = true });

        var late = Assert.Single(result.Items);
        Assert.Equal("Late", late.Title);
        Assert.True(late.IsOverdue);
    }

    [Fact]
    public async Task Due_date_range_filter()
    {
        await using var host = new TaskTestHost();
        var day = TaskTestHost.Start.UtcDateTime;
        await host.CreateAsync("Too early", dueDate: day.AddDays(1));
        await host.CreateAsync("In range", dueDate: day.AddDays(3));
        await host.CreateAsync("Too late", dueDate: day.AddDays(10));

        var result = await host.Tasks.GetTasksAsync(new TaskQuery { DueFrom = day.AddDays(2), DueTo = day.AddDays(5) });

        Assert.Equal("In range", Assert.Single(result.Items).Title);
    }

    [Fact]
    public async Task Admin_can_filter_by_assignee()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("Alice's");
        host.ActAsBob();
        await host.CreateAsync("Bob's");

        host.ActAsAdmin();
        var result = await host.Tasks.GetTasksAsync(new TaskQuery { AssignedToId = host.Bob.Id });

        Assert.Equal("Bob's", Assert.Single(result.Items).Title);
    }

    [Fact]
    public async Task Sorting_by_priority_uses_rank_not_alphabetical_order()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("Medium", TaskPriority.Medium);
        await host.CreateAsync("Critical", TaskPriority.Critical);
        await host.CreateAsync("Low", TaskPriority.Low);
        await host.CreateAsync("High", TaskPriority.High);

        var result = await host.Tasks.GetTasksAsync(new TaskQuery { SortBy = TaskSortField.Priority, SortDescending = true });

        Assert.Equal(["Critical", "High", "Medium", "Low"], result.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task Sorting_by_due_date_puts_tasks_without_due_date_last()
    {
        await using var host = new TaskTestHost();
        var day = TaskTestHost.Start.UtcDateTime;
        await host.CreateAsync("None");
        await host.CreateAsync("Later", dueDate: day.AddDays(5));
        await host.CreateAsync("Sooner", dueDate: day.AddDays(1));

        var result = await host.Tasks.GetTasksAsync(new TaskQuery { SortBy = TaskSortField.DueDate, SortDescending = false });

        Assert.Equal(["Sooner", "Later", "None"], result.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task Paging_returns_requested_slice_and_totals()
    {
        await using var host = new TaskTestHost();
        for (var i = 1; i <= 5; i++)
        {
            await host.CreateAsync($"Task {i}");
            host.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var page2 = await host.Tasks.GetTasksAsync(new TaskQuery { SortBy = TaskSortField.CreatedAt, SortDescending = false, Page = 2, PageSize = 2 });

        Assert.Equal(["Task 3", "Task 4"], page2.Items.Select(t => t.Title));
        Assert.Equal(5, page2.TotalCount);
        Assert.Equal(3, page2.TotalPages);
    }

    [Fact]
    public async Task Sorting_by_status_follows_the_workflow_not_the_alphabet()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("Done", status: TaskItemStatus.Completed);
        await host.CreateAsync("Todo", status: TaskItemStatus.Pending);
        await host.CreateAsync("Doing", status: TaskItemStatus.InProgress);

        var result = await host.Tasks.GetTasksAsync(new TaskQuery { SortBy = TaskSortField.Status, SortDescending = false });

        Assert.Equal(["Todo", "Doing", "Done"], result.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task Sorting_by_title_is_alphabetical()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("Bravo");
        await host.CreateAsync("Charlie");
        await host.CreateAsync("Alpha");

        var result = await host.Tasks.GetTasksAsync(new TaskQuery { SortBy = TaskSortField.Title, SortDescending = false });

        Assert.Equal(["Alpha", "Bravo", "Charlie"], result.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task Sorting_by_updated_at_puts_recently_edited_tasks_first()
    {
        await using var host = new TaskTestHost();
        var old = await host.CreateAsync("Old but just edited");
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        await host.CreateAsync("Newer, untouched");
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        await host.Tasks.UpdateStatusAsync(old.Id, new UpdateTaskStatusRequest(TaskItemStatus.InProgress));

        var result = await host.Tasks.GetTasksAsync(new TaskQuery { SortBy = TaskSortField.UpdatedAt, SortDescending = true });

        Assert.Equal(["Old but just edited", "Newer, untouched"], result.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task Sorting_by_due_date_descending_still_puts_tasks_without_due_date_last()
    {
        await using var host = new TaskTestHost();
        var day = TaskTestHost.Start.UtcDateTime;
        await host.CreateAsync("None");
        await host.CreateAsync("Sooner", dueDate: day.AddDays(1));
        await host.CreateAsync("Later", dueDate: day.AddDays(5));

        var result = await host.Tasks.GetTasksAsync(new TaskQuery { SortBy = TaskSortField.DueDate, SortDescending = true });

        Assert.Equal(["Later", "Sooner", "None"], result.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task Local_due_dates_are_converted_to_utc()
    {
        await using var host = new TaskTestHost();
        var local = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Local);

        var task = await host.CreateAsync("Local time", dueDate: local);

        Assert.Equal(DateTimeKind.Utc, task.DueDate?.Kind);
        Assert.Equal(local.ToUniversalTime(), task.DueDate);
    }
}
