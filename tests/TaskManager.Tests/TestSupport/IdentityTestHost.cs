using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TaskManager.Application.Common.Interfaces;
using TaskManager.Domain.Entities;
using TaskManager.Infrastructure.Identity;
using TaskManager.Infrastructure.Persistence;

namespace TaskManager.Tests.TestSupport;

/// <summary>
/// Real ASP.NET Identity (same password/lockout rules as production) on an in-memory
/// database, so services are tested against genuine UserManager behaviour.
/// </summary>
public sealed class IdentityTestHost : IAsyncDisposable
{
    public static readonly JwtOptions Jwt = new()
    {
        Issuer = "test-issuer",
        Audience = "test-audience",
        SigningKey = "test-signing-key-that-is-at-least-32-chars-long",
        AccessTokenMinutes = 60,
    };

    private readonly ServiceProvider _root;
    private readonly AsyncServiceScope _scope;

    public IdentityTestHost(DefaultAdminOptions? defaultAdmin = null)
    {
        Clock = new MutableTimeProvider(new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero));
        var databaseName = Guid.NewGuid().ToString();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(databaseName));
        services.AddIdentityCore<ApplicationUser>(IdentitySetup.ConfigureOptions)
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>();
        services.AddSingleton(Options.Create(Jwt));
        services.AddSingleton(Options.Create(defaultAdmin ?? new DefaultAdminOptions()));
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddScoped<AdminSeeder>();

        _root = services.BuildServiceProvider();
        _scope = _root.CreateAsyncScope();

        // Applies HasData seed (roles, categories).
        Services.GetRequiredService<AppDbContext>().Database.EnsureCreated();
    }

    public MutableTimeProvider Clock { get; }

    public IServiceProvider Services => _scope.ServiceProvider;

    public UserManager<ApplicationUser> UserManager => Services.GetRequiredService<UserManager<ApplicationUser>>();

    public T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _root.DisposeAsync();
    }
}
