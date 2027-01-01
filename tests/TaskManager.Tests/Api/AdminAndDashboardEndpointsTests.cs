using System.Net;
using TaskManager.Application.Categories;
using TaskManager.Application.Dashboard;
using TaskManager.Application.Tasks;
using TaskManager.Application.Users;
using TaskManager.Domain.Enums;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Api;

[Collection(ApiTestGroup.Name)]
public sealed class UsersEndpointsTests(ApiFactory factory)
{
    private static readonly Uri UsersUrl = new("/api/users", UriKind.Relative);

    [Fact]
    public async Task Regular_users_cannot_list_users()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var response = await client.GetAsync(UsersUrl);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Admin_lists_users_with_their_roles()
    {
        var (admin, _) = await factory.CreateAdminClientAsync();
        var (_, user) = await factory.CreateUserClientAsync("Listed Person");

        var users = await (await admin.GetAsync(UsersUrl)).ReadAsAsync<List<UserDto>>();

        var listed = Assert.Single(users, u => u.Id == user.Id);
        Assert.Equal("Listed Person", listed.FullName);
        Assert.Equal(["User"], listed.Roles);
        Assert.Contains(users, u => u.Email == ApiFactory.AdminEmail && u.Roles.Contains("Admin"));
    }
}

[Collection(ApiTestGroup.Name)]
public sealed class CategoriesEndpointsTests(ApiFactory factory)
{
    private static Uri Url(string path) => new(path, UriKind.Relative);

    private static CategoryRequest NewCategory() => new("Cat " + Guid.NewGuid().ToString("N")[..8], "#123ABC");

    [Fact]
    public async Task Everyone_signed_in_can_read_the_seeded_categories()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var categories = await (await client.GetAsync(Url("/api/categories"))).ReadAsAsync<List<CategoryDto>>();

        Assert.Superset(
            new HashSet<string> { "Work", "Personal", "Learning", "Health" },
            categories.Select(c => c.Name).ToHashSet());
    }

    [Fact]
    public async Task Regular_users_cannot_change_categories()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostJsonAsync("/api/categories", NewCategory())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(Url($"/api/categories/{Guid.NewGuid()}"))).StatusCode);
    }

    [Fact]
    public async Task Admin_manages_the_full_category_lifecycle()
    {
        var (admin, _) = await factory.CreateAdminClientAsync();
        var request = NewCategory();

        var created = await admin.PostJsonAsync("/api/categories", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var category = await created.ReadAsAsync<CategoryDto>();

        var renamed = await (await admin.PutJsonAsync($"/api/categories/{category.Id}", request with { Name = request.Name + " v2" }))
            .ReadAsAsync<CategoryDto>();
        Assert.Equal(request.Name + " v2", renamed.Name);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(Url($"/api/categories/{category.Id}"))).StatusCode);
        await (await admin.DeleteAsync(Url($"/api/categories/{category.Id}"))).AssertProblemAsync(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Duplicate_names_conflict_regardless_of_case()
    {
        var (admin, _) = await factory.CreateAdminClientAsync();

        var response = await admin.PostJsonAsync("/api/categories", new CategoryRequest("WORK", "#000000"));

        await response.AssertProblemAsync(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    public async Task Colors_must_be_six_digit_hex(string color)
    {
        var (admin, _) = await factory.CreateAdminClientAsync();

        var response = await admin.PostJsonAsync("/api/categories", NewCategory() with { Color = color });

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest);
        Assert.Contains("COLOR", problem.ErrorFields());
    }
}

[Collection(ApiTestGroup.Name)]
public sealed class DashboardEndpointsTests(ApiFactory factory)
{
    private static readonly Uri SummaryUrl = new("/api/dashboard/summary", UriKind.Relative);

    [Fact]
    public async Task A_users_summary_counts_only_their_own_tasks()
    {
        var (client, _) = await factory.CreateUserClientAsync();
        var (other, _) = await factory.CreateUserClientAsync();
        await other.PostJsonAsync("/api/tasks", new CreateTaskRequest("Not mine", null));

        await client.PostJsonAsync("/api/tasks", new CreateTaskRequest("Pending one", null));
        await client.PostJsonAsync("/api/tasks", new CreateTaskRequest("Started", null, Status: TaskItemStatus.InProgress));
        await client.PostJsonAsync("/api/tasks", new CreateTaskRequest("Done", null, Status: TaskItemStatus.Completed));
        await client.PostJsonAsync("/api/tasks", new CreateTaskRequest("Late", null, DueDate: DateTime.UtcNow.AddDays(-2)));

        var summary = await (await client.GetAsync(SummaryUrl)).ReadAsAsync<DashboardSummary>();

        Assert.Equal(new DashboardSummary(IsAllTasks: false, Total: 4, Pending: 2, InProgress: 1, Completed: 1, Overdue: 1, DueThisWeek: 0), summary);
    }

    [Fact]
    public async Task The_admin_summary_covers_all_tasks()
    {
        var (admin, _) = await factory.CreateAdminClientAsync();
        var (client, _) = await factory.CreateUserClientAsync();
        var before = await (await admin.GetAsync(SummaryUrl)).ReadAsAsync<DashboardSummary>();

        await client.PostJsonAsync("/api/tasks", new CreateTaskRequest("Counted for admin", null));
        var after = await (await admin.GetAsync(SummaryUrl)).ReadAsAsync<DashboardSummary>();

        Assert.True(after.IsAllTasks);
        Assert.Equal(before.Total + 1, after.Total);
    }

    [Fact]
    public async Task The_dashboard_requires_sign_in()
    {
        var response = await factory.CreateAnonymousClient().GetAsync(SummaryUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
