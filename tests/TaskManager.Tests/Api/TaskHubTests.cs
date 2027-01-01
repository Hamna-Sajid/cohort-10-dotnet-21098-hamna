using System.Net;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using TaskManager.Api.Realtime;
using TaskManager.Application.Tasks;
using TaskManager.Domain.Constants;
using TaskManager.Domain.Entities;
using TaskManager.Domain.Enums;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Api;

[Collection(ApiTestGroup.Name)]
public sealed class TaskHubTests(ApiFactory factory) : IAsyncLifetime
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1);
    private readonly List<Inbox> _inboxes = [];

    /// <summary>A live hub connection that collects every TaskChanged message.</summary>
    private sealed class Inbox(HubConnection connection) : IAsyncDisposable
    {
        private readonly Channel<TaskChangedMessage> _messages = Channel.CreateUnbounded<TaskChangedMessage>();

        public HubConnection Connection { get; } = connection;

        public void Listen() => Connection.On<TaskChangedMessage>("TaskChanged", m => _messages.Writer.TryWrite(m));

        public async Task<TaskChangedMessage> NextAboutAsync(Guid taskId)
        {
            using var timeout = new CancellationTokenSource(Wait);
            while (true)
            {
                var message = await _messages.Reader.ReadAsync(timeout.Token);
                if (message.TaskId == taskId)
                {
                    return message;
                }
            }
        }

        /// <summary>
        /// Watches the inbox for the whole interval, so a message that arrives late still counts.
        /// </summary>
        public async Task<bool> HearsAboutWithinAsync(Guid taskId, TimeSpan interval)
        {
            using var window = new CancellationTokenSource(interval);
            try
            {
                while (true)
                {
                    var message = await _messages.Reader.ReadAsync(window.Token);
                    if (message.TaskId == taskId)
                    {
                        return true;
                    }
                }
            }
            catch (OperationCanceledException) when (window.IsCancellationRequested)
            {
                return false;
            }
        }

        public ValueTask DisposeAsync() => Connection.DisposeAsync();
    }

    private HubConnection Connect(string? token)
    {
        _ = factory.Server; // make sure the in-memory server is running
        return new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, TaskHub.Path.TrimStart('/')), options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                options.AccessTokenProvider = () => Task.FromResult(token);
            })
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();
    }

    private async Task<Inbox> ListenAsAsync(ApplicationUser user, string role)
    {
        var inbox = new Inbox(Connect(factory.CreateToken(user, role)));
        inbox.Listen();
        await inbox.Connection.StartAsync();
        _inboxes.Add(inbox);
        return inbox;
    }

    private static async Task<TaskDto> CreateAsync(HttpClient client, CreateTaskRequest request)
    {
        var response = await client.PostJsonAsync("/api/tasks", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<TaskDto>();
    }

    [Fact]
    public async Task The_assignee_hears_about_a_task_assigned_to_them_and_others_do_not()
    {
        var (admin, adminUser) = await factory.CreateAdminClientAsync();
        var (_, alice) = await factory.CreateUserClientAsync();
        var (_, bob) = await factory.CreateUserClientAsync();
        var aliceInbox = await ListenAsAsync(alice, Roles.User);
        var bobInbox = await ListenAsAsync(bob, Roles.User);

        var task = await CreateAsync(admin, new CreateTaskRequest("Quarterly review", null, AssignedToId: alice.Id));

        var message = await aliceInbox.NextAboutAsync(task.Id);
        Assert.Equal(new TaskChangedMessage("Created", task.Id, "Quarterly review", "Pending", adminUser.Id, adminUser.FullName), message);
        Assert.False(await bobInbox.HearsAboutWithinAsync(task.Id, Quiet));
    }

    [Fact]
    public async Task Admins_hear_about_changes_made_by_regular_users()
    {
        var (_, adminUser) = await factory.CreateAdminClientAsync();
        var (client, user) = await factory.CreateUserClientAsync("Status Changer");
        var adminInbox = await ListenAsAsync(adminUser, Roles.Admin);
        var task = await CreateAsync(client, new CreateTaskRequest("Mine", null));
        await adminInbox.NextAboutAsync(task.Id); // the "Created" message

        await client.PatchJsonAsync($"/api/tasks/{task.Id}/status", new UpdateTaskStatusRequest(TaskItemStatus.Completed));

        var message = await adminInbox.NextAboutAsync(task.Id);
        Assert.Equal(("StatusChanged", "Completed", user.Id, "Status Changer"), (message.Kind, message.Status, message.ActorId, message.ActorName));
    }

    [Fact]
    public async Task A_reassigned_task_tells_the_previous_assignee_only_that_it_left_their_list()
    {
        var (admin, _) = await factory.CreateAdminClientAsync();
        var (_, alice) = await factory.CreateUserClientAsync();
        var (_, bob) = await factory.CreateUserClientAsync();
        var task = await CreateAsync(admin, new CreateTaskRequest("Handover", null, AssignedToId: alice.Id));
        var aliceInbox = await ListenAsAsync(alice, Roles.User);
        var bobInbox = await ListenAsAsync(bob, Roles.User);

        await admin.PutJsonAsync($"/api/tasks/{task.Id}",
            new UpdateTaskRequest("New private title", null, TaskPriority.Medium, TaskItemStatus.Pending, null, null, bob.Id));

        var toAlice = await aliceInbox.NextAboutAsync(task.Id);
        Assert.Equal(("Unassigned", string.Empty), (toAlice.Kind, toAlice.Title));
        var toBob = await bobInbox.NextAboutAsync(task.Id);
        Assert.Equal(("Updated", "New private title"), (toBob.Kind, toBob.Title));
    }

    [Fact]
    public async Task Deleting_announces_the_deletion()
    {
        var (client, user) = await factory.CreateUserClientAsync();
        var task = await CreateAsync(client, new CreateTaskRequest("Short-lived", null));
        var inbox = await ListenAsAsync(user, Roles.User);

        await client.DeleteAsync(new Uri($"/api/tasks/{task.Id}", UriKind.Relative));

        var message = await inbox.NextAboutAsync(task.Id);
        Assert.Equal(("Deleted", "Short-lived"), (message.Kind, message.Title));
    }

    [Fact]
    public async Task Connecting_without_a_token_is_refused()
    {
        await using var connection = Connect(token: null);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }

    [Fact]
    public async Task The_query_string_token_is_accepted_by_the_hub_but_not_by_the_rest_api()
    {
        var (_, user) = await factory.CreateUserClientAsync();
        var token = factory.CreateToken(user, Roles.User);
        var client = factory.CreateAnonymousClient();

        var negotiate = await client.PostAsync(
            new Uri($"{TaskHub.Path}/negotiate?negotiateVersion=1&access_token={token}", UriKind.Relative), content: null);
        var api = await client.GetAsync(new Uri($"/api/auth/me?access_token={token}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, negotiate.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var inbox in _inboxes)
        {
            await inbox.DisposeAsync();
        }
    }
}
