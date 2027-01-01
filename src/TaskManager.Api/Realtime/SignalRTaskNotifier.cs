using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.JsonWebTokens;
using TaskManager.Application.Tasks;

namespace TaskManager.Api.Realtime;

/// <summary>Sends task changes to the affected users' connections and to every admin.</summary>
public sealed partial class SignalRTaskNotifier(
    IHubContext<TaskHub, ITaskHubClient> hub,
    IHttpContextAccessor httpContextAccessor,
    ILogger<SignalRTaskNotifier> logger) : ITaskNotifier
{
    public async Task NotifyAsync(TaskChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var actor = httpContextAccessor.HttpContext?.User;
        var message = new TaskChangedMessage(
            change.Kind.ToString(),
            change.TaskId,
            change.Title,
            change.Status.ToString(),
            Guid.TryParse(actor?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var actorId) ? actorId : null,
            actor?.Identity?.Name,
            change.Count);

        var groups = change.AffectedUserIds.Select(TaskHub.UserGroup).ToList();
        if (change.Kind != TaskChangeKind.Unassigned)
        {
            groups.Add(TaskHub.AdminsGroup);
        }

        try
        {
            await hub.Clients.Groups(groups).TaskChanged(message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The change is saved; clients will catch up on their next fetch.
            LogNotifyFailed(logger, ex, change.TaskId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not push the change to task {TaskId} to connected clients")]
    private static partial void LogNotifyFailed(ILogger logger, Exception exception, Guid taskId);
}
