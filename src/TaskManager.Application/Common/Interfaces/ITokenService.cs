using TaskManager.Domain.Entities;

namespace TaskManager.Application.Common.Interfaces;

public sealed record AccessToken(string Token, DateTime ExpiresAt);

/// <summary>Issues signed access tokens (JWT) for authenticated users.</summary>
public interface ITokenService
{
    AccessToken CreateAccessToken(ApplicationUser user, IEnumerable<string> roles);
}
