using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.JsonWebTokens;
using TaskManager.Domain.Constants;

namespace TaskManager.Api.Realtime;

/// <summary>Message pushed to clients when a task they can see changes.</summary>
/// <param name="Kind">Created, Updated, StatusChanged, Deleted or Imported.</param>
/// <param name="Status">The task's status after the change.</param>
/// <param name="ActorId">Who made the change, so clients can skip notices about their own edits.</param>
/// <param name="Count">Number of tasks affected (more than one only for Imported).</param>
public sealed record TaskChangedMessage(
    string Kind,
    Guid TaskId,
    string Title,
    string Status,
    Guid? ActorId,
    string? ActorName,
    int Count = 1);

/// <summary>Methods the server calls on connected clients.</summary>
public interface ITaskHubClient
{
    Task TaskChanged(TaskChangedMessage message);
}

/// <summary>
/// Real-time task updates. The hub is receive-only: changes go through the REST API, and
/// the hub only tells each connection about tasks its user can see.
/// </summary>
[Authorize]
public sealed class TaskHub : Hub<ITaskHubClient>
{
    public const string Path = "/hubs/tasks";
    public const string AdminsGroup = "admins";

    public static string UserGroup(Guid userId) => $"user:{userId}";

    public override async Task OnConnectedAsync()
    {
        var user = Context.User;
        if (Guid.TryParse(user?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
        }

        if (user?.IsInRole(Roles.Admin) == true)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, AdminsGroup);
        }

        await base.OnConnectedAsync();
    }
}
