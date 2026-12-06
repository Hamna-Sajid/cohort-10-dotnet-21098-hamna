using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TaskManager.Application.Categories;
using TaskManager.Application.Dashboard;
using TaskManager.Application.Tasks;
using TaskManager.Application.Tasks.Transfer;
using TaskManager.Domain.Constants;
using TaskManager.Domain.Entities;
using TaskManager.Domain.Enums;
using TaskManager.Infrastructure.Persistence;

namespace TaskManager.Tests.TestSupport;

/// <summary>
/// In-memory database with an admin and two regular users, plus services wired to a
/// switchable current user.
/// </summary>
public sealed class TaskTestHost : IAsyncDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 5, 10, 9, 0, 0, TimeSpan.Zero);

    public TaskTestHost()
    {
        Db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
            Clock);
        Db.Database.EnsureCreated(); // seeds categories and roles

        Db.Users.AddRange(Admin, Alice, Bob);
        Db.SaveChanges();

        Tasks = new TaskService(Db, CurrentUser, Clock, Notifications, NullLogger<TaskService>.Instance);
        Categories = new CategoryService(Db, CurrentUser, NullLogger<CategoryService>.Instance);
        Dashboard = new DashboardService(Db, CurrentUser, Clock);
        Transfer = new TaskTransferService(Db, CurrentUser, Clock, Notifications, NullLogger<TaskTransferService>.Instance);

        ActAsAlice();
    }

    public ApplicationUser Admin { get; } = NewUser("Ada Admin", "admin@test.local");
    public ApplicationUser Alice { get; } = NewUser("Alice", "alice@test.local");
    public ApplicationUser Bob { get; } = NewUser("Bob", "bob@test.local");

    public MutableTimeProvider Clock { get; } = new(Start);
    public FakeCurrentUser CurrentUser { get; } = new();
    public RecordingTaskNotifier Notifications { get; } = new();
    public AppDbContext Db { get; }
    public TaskService Tasks { get; }
    public CategoryService Categories { get; }
    public DashboardService Dashboard { get; }
    public TaskTransferService Transfer { get; }

    public static Guid WorkCategoryId => SeedData.Categories[0].Id;

    public void ActAsAdmin() => CurrentUser.SignInAs(Admin.Id, Roles.Admin);
    public void ActAsAlice() => CurrentUser.SignInAs(Alice.Id, Roles.User);
    public void ActAsBob() => CurrentUser.SignInAs(Bob.Id, Roles.User);

    public Task<TaskDto> CreateAsync(
        string title,
        TaskPriority priority = TaskPriority.Medium,
        TaskItemStatus status = TaskItemStatus.Pending,
        DateTime? dueDate = null,
        Guid? categoryId = null,
        Guid? assignedToId = null,
        string? description = null) =>
        Tasks.CreateTaskAsync(new CreateTaskRequest(title, description, priority, status, dueDate, categoryId, assignedToId));

    public ValueTask DisposeAsync() => Db.DisposeAsync();

    private static ApplicationUser NewUser(string name, string email) => new()
    {
        Id = Guid.NewGuid(),
        FullName = name,
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        UserName = email,
    };
}
