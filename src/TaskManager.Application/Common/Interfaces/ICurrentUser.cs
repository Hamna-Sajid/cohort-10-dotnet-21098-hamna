using TaskManager.Domain.Constants;

namespace TaskManager.Application.Common.Interfaces;

/// <summary>The user making the current request, resolved from the access token.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>The user's id. Throws <see cref="Exceptions.UnauthorizedException"/> when not authenticated.</summary>
    Guid UserId { get; }

    bool IsInRole(string role);

    bool IsAdmin => IsInRole(Roles.Admin);
}
