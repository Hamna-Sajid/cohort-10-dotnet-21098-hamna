using System.Net;
using System.Text.Json;
using TaskManager.Application.Common.Models;
using TaskManager.Application.Tasks;
using TaskManager.Domain.Enums;
using TaskManager.Infrastructure.Persistence;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Api;

[Collection(ApiTestGroup.Name)]
public sealed class TaskEndpointsTests(ApiFactory factory)
{
    private static readonly Guid WorkCategoryId = SeedData.Categories[0].Id;

    private static CreateTaskRequest NewTask(
        string title = "Write the report",
        TaskPriority priority = TaskPriority.Medium,
        Guid? assignedToId = null) =>
        new(title, "Details", priority, TaskItemStatus.Pending, DateTime.UtcNow.AddDays(3), WorkCategoryId, assignedToId);

    private static async Task<TaskDto> CreateAsync(HttpClient client, CreateTaskRequest request)
    {
        var response = await client.PostJsonAsync("/api/tasks", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<TaskDto>();
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task Anonymous_requests_are_rejected()
    {
        var client = factory.CreateAnonymousClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Url("/api/tasks"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostJsonAsync("/api/tasks", NewTask())).StatusCode);
    }

    [Fact]
    public async Task Creating_a_task_returns_201_with_location_and_assigns_it_to_the_creator()
    {
        var (client, user) = await factory.CreateUserClientAsync();

        var response = await client.PostJsonAsync("/api/tasks", NewTask());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var task = await response.ReadAsAsync<TaskDto>();
        Assert.Equal($"/api/tasks/{task.Id}", response.Headers.Location?.AbsolutePath);
        Assert.Equal(user.Id, task.AssignedTo.Id);
        Assert.Equal(user.Id, task.CreatedBy.Id);
        Assert.Equal("Work", task.Category?.Name);
    }

    [Fact]
    public async Task Enums_are_sent_as_strings_and_dates_as_utc()
    {
        var (client, _) = await factory.CreateUserClientAsync();
        var created = await CreateAsync(client, NewTask(priority: TaskPriority.High));

        var json = await (await client.GetAsync(Url($"/api/tasks/{created.Id}"))).ReadAsAsync<JsonElement>();

        Assert.Equal("High", json.GetProperty("priority").GetString());
        Assert.Equal("Pending", json.GetProperty("status").GetString());
        Assert.EndsWith("Z", json.GetProperty("createdAt").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Numeric_enum_values_are_rejected()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        // 2 is a defined priority (High), so only the string-only enum converter can reject it.
        var response = await client.PostJsonAsync("/api/tasks", new { title = "Sneaky", priority = (int)TaskPriority.High });

        await response.AssertProblemAsync(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Missing_title_is_a_validation_problem_naming_the_field()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var response = await client.PostJsonAsync("/api/tasks", new { description = "No title" });

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest);
        Assert.Contains("TITLE", problem.ErrorFields());
    }

    [Fact]
    public async Task Unknown_category_is_a_validation_problem()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var response = await client.PostJsonAsync("/api/tasks", NewTask() with { CategoryId = Guid.NewGuid() });

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest);
        Assert.Contains("CATEGORYID", problem.ErrorFields());
    }

    [Fact]
    public async Task A_user_cannot_assign_a_task_to_someone_else()
    {
        var (client, _) = await factory.CreateUserClientAsync();
        var (_, other) = await factory.CreateUserClientAsync();

        var response = await client.PostJsonAsync("/api/tasks", NewTask(assignedToId: other.Id));

        await response.AssertProblemAsync(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Another_users_task_looks_like_it_does_not_exist()
    {
        var (owner, _) = await factory.CreateUserClientAsync();
        var (intruder, _) = await factory.CreateUserClientAsync();
        var task = await CreateAsync(owner, NewTask());
        var url = $"/api/tasks/{task.Id}";
        var update = new UpdateTaskRequest("Hijacked", null, TaskPriority.Low, TaskItemStatus.Pending, null, null);

        await (await intruder.GetAsync(Url(url))).AssertProblemAsync(HttpStatusCode.NotFound);
        await (await intruder.PutJsonAsync(url, update)).AssertProblemAsync(HttpStatusCode.NotFound);
        await (await intruder.PatchJsonAsync($"{url}/status", new UpdateTaskStatusRequest(TaskItemStatus.Completed))).AssertProblemAsync(HttpStatusCode.NotFound);
        await (await intruder.DeleteAsync(Url(url))).AssertProblemAsync(HttpStatusCode.NotFound);

        var list = await (await intruder.GetAsync(Url("/api/tasks"))).ReadAsAsync<PagedResult<TaskDto>>();
        Assert.DoesNotContain(list.Items, t => t.Id == task.Id);

        // The owner still sees it untouched.
        var stillThere = await (await owner.GetAsync(Url(url))).ReadAsAsync<TaskDto>();
        Assert.Equal("Write the report", stillThere.Title);
    }

    [Fact]
    public async Task Admin_can_assign_a_task_and_the_assignee_then_sees_it()
    {
        var (admin, _) = await factory.CreateAdminClientAsync();
        var (userClient, user) = await factory.CreateUserClientAsync();

        var task = await CreateAsync(admin, NewTask("Prepare onboarding", assignedToId: user.Id));

        Assert.Equal(user.Id, task.AssignedTo.Id);
        var list = await (await userClient.GetAsync(Url("/api/tasks"))).ReadAsAsync<PagedResult<TaskDto>>();
        Assert.Contains(list.Items, t => t.Id == task.Id);
    }

    [Fact]
    public async Task Admin_assigning_to_an_unknown_user_is_a_validation_problem()
    {
        var (admin, _) = await factory.CreateAdminClientAsync();

        var response = await admin.PostJsonAsync("/api/tasks", NewTask(assignedToId: Guid.NewGuid()));

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest);
        Assert.Contains("ASSIGNEDTOID", problem.ErrorFields());
    }

    [Fact]
    public async Task Admin_sees_everyones_tasks_and_can_filter_by_assignee()
    {
        var (admin, _) = await factory.CreateAdminClientAsync();
        var (alice, aliceUser) = await factory.CreateUserClientAsync();
        var (bob, _) = await factory.CreateUserClientAsync();
        var aliceTask = await CreateAsync(alice, NewTask("Alice's task"));
        var bobTask = await CreateAsync(bob, NewTask("Bob's task"));

        var all = await (await admin.GetAsync(Url("/api/tasks?pageSize=100"))).ReadAsAsync<PagedResult<TaskDto>>();
        var onlyAlice = await (await admin.GetAsync(Url($"/api/tasks?assignedToId={aliceUser.Id}"))).ReadAsAsync<PagedResult<TaskDto>>();

        Assert.Contains(all.Items, t => t.Id == aliceTask.Id);
        Assert.Contains(all.Items, t => t.Id == bobTask.Id);
        Assert.Equal([aliceTask.Id], onlyAlice.Items.Select(t => t.Id));
    }

    [Fact]
    public async Task Search_filters_sorts_and_pages()
    {
        var (client, _) = await factory.CreateUserClientAsync();
        var tag = Guid.NewGuid().ToString("N")[..8];
        await CreateAsync(client, NewTask($"{tag} low", TaskPriority.Low));
        await CreateAsync(client, NewTask($"{tag} critical", TaskPriority.Critical));
        await CreateAsync(client, NewTask($"{tag} medium", TaskPriority.Medium));
        await CreateAsync(client, NewTask("Unrelated", TaskPriority.Critical));

        var page1 = await (await client.GetAsync(Url($"/api/tasks?search={tag}&sortBy=Priority&sortDescending=true&pageSize=2")))
            .ReadAsAsync<PagedResult<TaskDto>>();
        var page2 = await (await client.GetAsync(Url($"/api/tasks?search={tag}&sortBy=Priority&sortDescending=true&pageSize=2&page=2")))
            .ReadAsAsync<PagedResult<TaskDto>>();

        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal([TaskPriority.Critical, TaskPriority.Medium], page1.Items.Select(t => t.Priority));
        Assert.Equal([TaskPriority.Low], page2.Items.Select(t => t.Priority));
    }

    [Theory]
    [InlineData("pageSize=101")]
    [InlineData("page=0")]
    [InlineData("status=Done")]
    public async Task Invalid_query_parameters_are_rejected(string query)
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var response = await client.GetAsync(Url($"/api/tasks?{query}"));

        await response.AssertProblemAsync(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Update_replaces_the_editable_fields()
    {
        var (client, _) = await factory.CreateUserClientAsync();
        var task = await CreateAsync(client, NewTask());

        var response = await client.PutJsonAsync($"/api/tasks/{task.Id}",
            new UpdateTaskRequest("Rewritten", null, TaskPriority.Critical, TaskItemStatus.InProgress, null, null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsAsync<TaskDto>();
        Assert.Equal("Rewritten", updated.Title);
        Assert.Equal(TaskPriority.Critical, updated.Priority);
        Assert.Equal(TaskItemStatus.InProgress, updated.Status);
        Assert.Null(updated.Category);
        Assert.Null(updated.DueDate);
    }

    [Fact]
    public async Task Completing_a_task_stamps_completed_at_and_reopening_clears_it()
    {
        var (client, _) = await factory.CreateUserClientAsync();
        var task = await CreateAsync(client, NewTask());
        var url = $"/api/tasks/{task.Id}/status";

        var completed = await (await client.PatchJsonAsync(url, new UpdateTaskStatusRequest(TaskItemStatus.Completed))).ReadAsAsync<TaskDto>();
        var reopened = await (await client.PatchJsonAsync(url, new UpdateTaskStatusRequest(TaskItemStatus.Pending))).ReadAsAsync<TaskDto>();

        Assert.Equal(TaskItemStatus.Completed, completed.Status);
        Assert.NotNull(completed.CompletedAt);
        Assert.Null(reopened.CompletedAt);
    }

    [Fact]
    public async Task Status_patch_requires_a_status()
    {
        var (client, _) = await factory.CreateUserClientAsync();
        var task = await CreateAsync(client, NewTask());

        var response = await client.PatchJsonAsync($"/api/tasks/{task.Id}/status", new { });

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest);
        Assert.Contains("STATUS", problem.ErrorFields());
    }

    [Fact]
    public async Task Delete_returns_204_and_the_task_is_gone()
    {
        var (client, _) = await factory.CreateUserClientAsync();
        var task = await CreateAsync(client, NewTask());

        var response = await client.DeleteAsync(Url($"/api/tasks/{task.Id}"));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await (await client.GetAsync(Url($"/api/tasks/{task.Id}"))).AssertProblemAsync(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Non_guid_ids_do_not_match_any_route()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var response = await client.GetAsync(Url("/api/tasks/not-a-guid"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
