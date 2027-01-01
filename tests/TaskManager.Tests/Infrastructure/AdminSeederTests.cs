using Microsoft.Extensions.DependencyInjection;
using TaskManager.Application.Auth;
using TaskManager.Application.Common.Interfaces;
using TaskManager.Domain.Constants;
using TaskManager.Domain.Entities;
using TaskManager.Infrastructure.Identity;
using TaskManager.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace TaskManager.Tests.Infrastructure;

public class AdminSeederTests
{
    private static readonly DefaultAdminOptions Configured = new()
    {
        Email = "admin@test.local",
        FullName = "Test Admin",
        Password = "Adm1nPassword",
    };

    [Fact]
    public async Task Creates_admin_when_none_exists()
    {
        await using var host = new IdentityTestHost(Configured);

        await host.Get<AdminSeeder>().SeedAsync();

        var admins = await host.UserManager.GetUsersInRoleAsync(Roles.Admin);
        var admin = Assert.Single(admins);
        Assert.Equal("admin@test.local", admin.Email);
        Assert.Equal("Test Admin", admin.FullName);
        Assert.True(await host.UserManager.CheckPasswordAsync(admin, "Adm1nPassword"));
    }

    [Fact]
    public async Task Running_twice_creates_only_one_admin()
    {
        await using var host = new IdentityTestHost(Configured);

        await host.Get<AdminSeeder>().SeedAsync();
        await host.Get<AdminSeeder>().SeedAsync();

        Assert.Single(await host.UserManager.GetUsersInRoleAsync(Roles.Admin));
    }

    [Fact]
    public async Task Skips_when_password_not_configured()
    {
        await using var host = new IdentityTestHost(new DefaultAdminOptions { Email = "admin@test.local" });

        await host.Get<AdminSeeder>().SeedAsync();

        Assert.Empty(await host.UserManager.GetUsersInRoleAsync(Roles.Admin));
    }

    [Fact]
    public async Task Does_not_promote_existing_user_with_admin_email()
    {
        await using var host = new IdentityTestHost(Configured);
        var auth = new AuthService(host.UserManager, host.Get<ITokenService>(), host.Get<IServiceScopeFactory>(), NullLogger<AuthService>.Instance);
        await auth.RegisterAsync(new RegisterRequest("Impostor", "admin@test.local", "Passw0rdOk"));

        await host.Get<AdminSeeder>().SeedAsync();

        Assert.Empty(await host.UserManager.GetUsersInRoleAsync(Roles.Admin));
    }

    [Fact]
    public async Task Admin_can_log_in_with_configured_password()
    {
        await using var host = new IdentityTestHost(Configured);
        await host.Get<AdminSeeder>().SeedAsync();
        var auth = new AuthService(host.UserManager, host.Get<ITokenService>(), host.Get<IServiceScopeFactory>(), NullLogger<AuthService>.Instance);

        var response = await auth.LoginAsync(new LoginRequest("admin@test.local", "Adm1nPassword"));

        Assert.Equal([Roles.Admin], response.User.Roles);
    }

    [Fact]
    public async Task Finishes_a_default_admin_whose_role_was_never_added()
    {
        await using var host = new IdentityTestHost(Configured);
        // What an interrupted earlier start leaves behind: the seeder's confirmed account, no role.
        var halfMade = new ApplicationUser { UserName = "admin@test.local", Email = "admin@test.local", EmailConfirmed = true, FullName = "Admin" };
        await host.UserManager.CreateAsync(halfMade, "Adm1nPassword");

        await host.Get<AdminSeeder>().SeedAsync();

        var admin = Assert.Single(await host.UserManager.GetUsersInRoleAsync(Roles.Admin));
        Assert.Equal(halfMade.Id, admin.Id);
    }

    [Fact]
    public async Task Does_not_promote_an_unconfirmed_account_without_roles()
    {
        await using var host = new IdentityTestHost(Configured);
        await host.UserManager.CreateAsync(new ApplicationUser { UserName = "admin@test.local", Email = "admin@test.local", FullName = "Someone" }, "Passw0rdOk");

        await host.Get<AdminSeeder>().SeedAsync();

        Assert.Empty(await host.UserManager.GetUsersInRoleAsync(Roles.Admin));
    }
}
