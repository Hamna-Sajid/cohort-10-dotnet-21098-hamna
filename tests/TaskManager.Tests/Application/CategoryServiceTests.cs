using TaskManager.Application.Categories;
using TaskManager.Application.Common.Exceptions;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Application;

public class CategoryServiceTests
{
    [Fact]
    public async Task Lists_seeded_categories_alphabetically()
    {
        await using var host = new TaskTestHost();

        var categories = await host.Categories.GetAllAsync();

        Assert.Equal(["Health", "Learning", "Personal", "Work"], categories.Select(c => c.Name));
    }

    [Fact]
    public async Task Admin_can_create_category()
    {
        await using var host = new TaskTestHost();
        host.ActAsAdmin();

        var created = await host.Categories.CreateAsync(new CategoryRequest(" Errands ", "#aabbcc"));

        Assert.Equal("Errands", created.Name);
        Assert.Equal("#AABBCC", created.Color);
    }

    [Fact]
    public async Task Regular_user_cannot_manage_categories()
    {
        await using var host = new TaskTestHost();

        await Assert.ThrowsAsync<ForbiddenException>(() => host.Categories.CreateAsync(new CategoryRequest("Mine", "#000000")));
        await Assert.ThrowsAsync<ForbiddenException>(() => host.Categories.DeleteAsync(TaskTestHost.WorkCategoryId));
    }

    [Fact]
    public async Task Duplicate_name_ignoring_case_is_a_conflict()
    {
        await using var host = new TaskTestHost();
        host.ActAsAdmin();

        await Assert.ThrowsAsync<ConflictException>(() => host.Categories.CreateAsync(new CategoryRequest("work", "#000000")));
    }

    [Fact]
    public async Task Renaming_category_to_its_own_name_is_allowed()
    {
        await using var host = new TaskTestHost();
        host.ActAsAdmin();

        var updated = await host.Categories.UpdateAsync(TaskTestHost.WorkCategoryId, new CategoryRequest("Work", "#111111"));

        Assert.Equal("#111111", updated.Color);
    }

    [Fact]
    public async Task Deleting_unknown_category_is_not_found()
    {
        await using var host = new TaskTestHost();
        host.ActAsAdmin();

        await Assert.ThrowsAsync<NotFoundException>(() => host.Categories.DeleteAsync(Guid.NewGuid()));
    }
}
