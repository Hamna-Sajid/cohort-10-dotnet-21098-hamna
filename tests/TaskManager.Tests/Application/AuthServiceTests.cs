using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TaskManager.Application.Auth;
using TaskManager.Application.Common.Exceptions;
using TaskManager.Application.Common.Interfaces;
using TaskManager.Domain.Constants;
using TaskManager.Domain.Entities;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Application;

public class AuthServiceTests
{
    private const string ValidPassword = "Passw0rdOk";

    private static AuthService CreateService(IdentityTestHost host) =>
        new(host.UserManager, host.Get<ITokenService>(), host.Get<IServiceScopeFactory>(), NullLogger<AuthService>.Instance);

    private static RegisterRequest Registration(string email = "sara@example.com", string password = ValidPassword) =>
        new("Sara Khan", email, password);

    [Fact]
    public async Task Register_creates_user_in_User_role_and_returns_token()
    {
        await using var host = new IdentityTestHost();
        var service = CreateService(host);

        var response = await service.RegisterAsync(Registration());

        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));
        Assert.Equal("sara@example.com", response.User.Email);
        Assert.Equal("Sara Khan", response.User.FullName);
        Assert.Equal([Roles.User], response.User.Roles);

        var stored = await host.UserManager.FindByEmailAsync("sara@example.com");
        Assert.NotNull(stored);
        Assert.True(await host.UserManager.IsInRoleAsync(stored, Roles.User));
        Assert.False(await host.UserManager.IsInRoleAsync(stored, Roles.Admin));
    }

    [Fact]
    public async Task Register_trims_email_and_name()
    {
        await using var host = new IdentityTestHost();

        var response = await CreateService(host).RegisterAsync(new RegisterRequest("  Ali  ", "  ali@example.com ", ValidPassword));

        Assert.Equal("ali@example.com", response.User.Email);
        Assert.Equal("Ali", response.User.FullName);
    }

    [Fact]
    public async Task Register_with_existing_email_throws_conflict()
    {
        await using var host = new IdentityTestHost();
        var service = CreateService(host);
        await service.RegisterAsync(Registration());

        await Assert.ThrowsAsync<ConflictException>(() => service.RegisterAsync(Registration()));
    }

    [Fact]
    public async Task Register_with_existing_email_in_different_case_throws_conflict()
    {
        await using var host = new IdentityTestHost();
        var service = CreateService(host);
        await service.RegisterAsync(Registration());

        await Assert.ThrowsAsync<ConflictException>(() => service.RegisterAsync(Registration("SARA@Example.com")));
    }

    [Fact]
    public async Task Register_with_weak_password_returns_password_validation_errors()
    {
        await using var host = new IdentityTestHost();

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => CreateService(host).RegisterAsync(Registration(password: "alllowercase")));

        Assert.True(error.Errors.ContainsKey("Password"));
        Assert.Null(await host.UserManager.FindByEmailAsync("sara@example.com"));
    }

    [Fact]
    public async Task Login_with_correct_credentials_returns_token_and_roles()
    {
        await using var host = new IdentityTestHost();
        var service = CreateService(host);
        await service.RegisterAsync(Registration());

        var response = await service.LoginAsync(new LoginRequest("sara@example.com", ValidPassword));

        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));
        Assert.Equal([Roles.User], response.User.Roles);
    }

    [Fact]
    public async Task Login_with_unknown_email_and_wrong_password_give_same_message()
    {
        await using var host = new IdentityTestHost();
        var service = CreateService(host);
        await service.RegisterAsync(Registration());

        var unknown = await Assert.ThrowsAsync<UnauthorizedException>(
            () => service.LoginAsync(new LoginRequest("nobody@example.com", ValidPassword)));
        var wrong = await Assert.ThrowsAsync<UnauthorizedException>(
            () => service.LoginAsync(new LoginRequest("sara@example.com", "Wr0ngPassword")));

        Assert.Equal(unknown.Message, wrong.Message);
    }

    [Fact]
    public async Task Login_locks_account_after_five_failed_attempts()
    {
        await using var host = new IdentityTestHost();
        var service = CreateService(host);
        await service.RegisterAsync(Registration());

        for (var i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<UnauthorizedException>(
                () => service.LoginAsync(new LoginRequest("sara@example.com", "Wr0ngPassword")));
        }

        // Even the right password is refused while locked out.
        var locked = await Assert.ThrowsAsync<UnauthorizedException>(
            () => service.LoginAsync(new LoginRequest("sara@example.com", ValidPassword)));
        Assert.Equal(AuthService.LockedOutMessage, locked.Message);
    }

    [Fact]
    public async Task Successful_login_resets_failed_attempt_count()
    {
        await using var host = new IdentityTestHost();
        var service = CreateService(host);
        await service.RegisterAsync(Registration());

        for (var i = 0; i < 4; i++)
        {
            await Assert.ThrowsAsync<UnauthorizedException>(
                () => service.LoginAsync(new LoginRequest("sara@example.com", "Wr0ngPassword")));
        }
        await service.LoginAsync(new LoginRequest("sara@example.com", ValidPassword));

        var user = await host.UserManager.FindByEmailAsync("sara@example.com");
        Assert.Equal(0, await host.UserManager.GetAccessFailedCountAsync(user!));
    }

    [Fact]
    public async Task Registration_that_cannot_add_the_role_leaves_no_account_behind()
    {
        await using var host = new IdentityTestHost();
        var roles = host.Get<RoleManager<IdentityRole<Guid>>>();
        await roles.DeleteAsync((await roles.FindByNameAsync(Roles.User))!);

        await Assert.ThrowsAnyAsync<Exception>(() => CreateService(host).RegisterAsync(Registration()));

        await using var check = host.Get<IServiceScopeFactory>().CreateAsyncScope();
        var users = check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByEmailAsync("sara@example.com"));
    }

    [Fact]
    public async Task Wrong_passwords_at_the_same_moment_are_all_counted()
    {
        await using var host = new IdentityTestHost();
        await CreateService(host).RegisterAsync(Registration());
        var scopes = host.Get<IServiceScopeFactory>();

        // Request B loads the user before request A records its failure, so B holds a stale
        // concurrency stamp when it records its own: the collision two parallel requests hit.
        await using var scopeA = scopes.CreateAsyncScope();
        await using var scopeB = scopes.CreateAsyncScope();
        var managerB = scopeB.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await managerB.FindByEmailAsync("sara@example.com");

        foreach (var scope in new[] { scopeA, scopeB })
        {
            var service = new AuthService(
                scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
                host.Get<ITokenService>(), scopes, NullLogger<AuthService>.Instance);
            await Assert.ThrowsAsync<UnauthorizedException>(
                () => service.LoginAsync(new LoginRequest("sara@example.com", "Wr0ngPassword")));
        }

        await using var check = scopes.CreateAsyncScope();
        var users = check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var stored = await users.FindByEmailAsync("sara@example.com");
        Assert.Equal(2, await users.GetAccessFailedCountAsync(stored!));
    }
}
