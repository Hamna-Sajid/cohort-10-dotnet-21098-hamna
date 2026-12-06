using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using TaskManager.Api.Infrastructure;
using TaskManager.Application.Common.Exceptions;
using TaskManager.Domain.Constants;

namespace TaskManager.Tests.Api;

public sealed class CurrentUserTests
{
    private static CurrentUser For(params Claim[] claims)
    {
        // An authentication type makes the identity "authenticated", as the JWT handler does.
        var identity = claims.Length == 0
            ? new ClaimsIdentity()
            : new ClaimsIdentity(claims, "Bearer", "name", "role");
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        return new CurrentUser(new HttpContextAccessor { HttpContext = context });
    }

    [Fact]
    public void Reads_the_user_id_and_role_from_token_claims()
    {
        var id = Guid.NewGuid();

        var user = For(new Claim("sub", id.ToString()), new Claim("role", Roles.Admin));

        Assert.True(user.IsAuthenticated);
        Assert.Equal(id, user.UserId);
        Assert.True(user.IsInRole(Roles.Admin));
        Assert.False(user.IsInRole(Roles.User));
    }

    [Fact]
    public void Anonymous_requests_have_no_user()
    {
        var user = For();

        Assert.False(user.IsAuthenticated);
        Assert.Throws<UnauthorizedException>(() => user.UserId);
    }

    [Fact]
    public void A_malformed_subject_is_treated_as_unauthorized()
    {
        var user = For(new Claim("sub", "not-a-guid"));

        Assert.Throws<UnauthorizedException>(() => user.UserId);
    }

    [Fact]
    public void Outside_a_request_nothing_is_authenticated()
    {
        var user = new CurrentUser(new HttpContextAccessor());

        Assert.False(user.IsAuthenticated);
        Assert.False(user.IsInRole(Roles.Admin));
        Assert.Throws<UnauthorizedException>(() => user.UserId);
    }
}
