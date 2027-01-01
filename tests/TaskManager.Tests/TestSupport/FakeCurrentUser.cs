using TaskManager.Application.Common.Exceptions;
using TaskManager.Application.Common.Interfaces;
using TaskManager.Domain.Constants;

namespace TaskManager.Tests.TestSupport;

public sealed class FakeCurrentUser : ICurrentUser
{
    private Guid? _userId;
    private string? _role;

    public bool IsAuthenticated => _userId is not null;

    public Guid UserId => _userId ?? throw new UnauthorizedException();

    public bool IsInRole(string role) => _role == role;

    public bool IsAdmin => IsInRole(Roles.Admin);

    public void SignInAs(Guid userId, string role)
    {
        _userId = userId;
        _role = role;
    }
}
