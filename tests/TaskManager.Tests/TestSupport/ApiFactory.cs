using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskManager.Api.Infrastructure;
using TaskManager.Application.Common.Interfaces;
using TaskManager.Domain.Constants;
using TaskManager.Domain.Entities;
using TaskManager.Infrastructure.Persistence;

namespace TaskManager.Tests.TestSupport;

/// <summary>
/// Hosts the real API (routing, JWT auth, authorization, validation, exception handling,
/// JSON options) in memory. SQL Server is swapped for a private in-memory database.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@api.test";
    public const string AdminPassword = "Adm1nPassword";
    public const string DefaultPassword = "Passw0rdOk";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly InMemoryDatabaseRoot _databaseRoot = new();
    private readonly string _databaseName = Guid.NewGuid().ToString();

    public ApiFactory()
    {
        // HasData seeds (roles, categories) are applied by EnsureCreated. It must run before
        // the host starts, because Program seeds the default admin during startup.
        using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(_databaseName, _databaseRoot).Options,
            TimeProvider.System);
        db.Database.EnsureCreated();
    }

    /// <summary>Requests per minute allowed on login/register; high so tests are not throttled.</summary>
    protected virtual int AuthPermitLimit => 1000;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // UseSetting (not ConfigureAppConfiguration) so values are visible while Program
        // registers services, before the host is built.
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=unused;Database=unused");
        builder.UseSetting("Jwt:SigningKey", "integration-test-signing-key-at-least-32-chars");
        builder.UseSetting("DefaultAdmin:Email", AdminEmail);
        builder.UseSetting("DefaultAdmin:Password", AdminPassword);
        builder.UseSetting(RateLimitPolicies.AuthPermitLimitKey, AuthPermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName, _databaseRoot));
        });
    }

    /// <summary>A client with no credentials.</summary>
    public HttpClient CreateAnonymousClient() => CreateClient();

    /// <summary>Creates a fresh regular user and returns a client signed in as them.</summary>
    public async Task<(HttpClient Client, ApplicationUser User)> CreateUserClientAsync(string? name = null)
    {
        var user = await CreateUserAsync(name ?? "User " + Guid.NewGuid().ToString("N")[..6], Roles.User);
        return (ClientFor(user, Roles.User), user);
    }

    /// <summary>A client signed in as the default admin created at startup.</summary>
    public async Task<(HttpClient Client, ApplicationUser User)> CreateAdminClientAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await users.FindByEmailAsync(AdminEmail)
            ?? throw new InvalidOperationException("The default admin was not seeded.");
        return (ClientFor(admin, Roles.Admin), admin);
    }

    public async Task<ApplicationUser> CreateUserAsync(string fullName, string role)
    {
        await using var scope = Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var email = $"{Guid.NewGuid():N}@api.test";
        var user = new ApplicationUser { UserName = email, Email = email, FullName = fullName };
        Ensure(await users.CreateAsync(user, DefaultPassword));
        Ensure(await users.AddToRoleAsync(user, role));
        return user;
    }

    /// <summary>A signed access token, exactly as the login endpoint would issue it.</summary>
    public string CreateToken(ApplicationUser user, string role) =>
        Services.GetRequiredService<ITokenService>().CreateAccessToken(user, [role]).Token;

    private HttpClient ClientFor(ApplicationUser user, string role)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(user, role));
        return client;
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }
}

/// <summary>All API tests share one host; running them in one collection keeps startup serial.</summary>
[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<ApiFactory>
{
    public const string Name = "Api";
}

public static class HttpContentExtensions
{
    public static async Task<T> ReadAsAsync<T>(this HttpResponseMessage response)
    {
        var value = await response.Content.ReadFromJsonAsync<T>(ApiFactory.Json);
        return value ?? throw new InvalidOperationException($"Response body was empty ({response.StatusCode}).");
    }

    public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PostAsJsonAsync(url, body, ApiFactory.Json);

    public static Task<HttpResponseMessage> PutJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PutAsJsonAsync(url, body, ApiFactory.Json);

    public static Task<HttpResponseMessage> PatchJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PatchAsJsonAsync(url, body, ApiFactory.Json);
}
