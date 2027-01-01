using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskManager.Domain.Constants;
using TaskManager.Domain.Entities;

namespace TaskManager.Infrastructure.Identity;

/// <summary>Ensures exactly one default admin exists when the application has none.</summary>
public sealed partial class AdminSeeder(
    UserManager<ApplicationUser> userManager,
    IOptions<DefaultAdminOptions> options,
    ILogger<AdminSeeder> logger)
{
    public async Task SeedAsync()
    {
        if ((await userManager.GetUsersInRoleAsync(Roles.Admin)).Count > 0)
        {
            return;
        }

        var config = options.Value;
        if (string.IsNullOrWhiteSpace(config.Email) || string.IsNullOrWhiteSpace(config.Password))
        {
            LogNotConfigured(logger);
            return;
        }

        var existing = await userManager.FindByEmailAsync(config.Email);
        if (existing is not null)
        {
            if (await IsUnfinishedDefaultAdminAsync(existing))
            {
                // An earlier start created the account but failed to add the role: finish it.
                await AddAdminRoleAsync(existing);
                LogRecovered(logger, existing.Id);
                return;
            }

            // Never promote an existing (self-registered) account to admin automatically.
            LogEmailTaken(logger);
            return;
        }

        var admin = new ApplicationUser
        {
            UserName = config.Email,
            Email = config.Email,
            EmailConfirmed = true,
            FullName = config.FullName,
        };

        var created = await userManager.CreateAsync(admin, config.Password);
        if (!created.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not create the default admin: " + string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        await AddAdminRoleAsync(admin);
        LogCreated(logger, admin.Id);
    }

    /// <summary>
    /// Only this seeder marks an email as confirmed; registration never does. A confirmed
    /// account with no roles is therefore the seeder's own half-created admin, never a
    /// self-registered user (those always have the User role and an unconfirmed email).
    /// </summary>
    private async Task<bool> IsUnfinishedDefaultAdminAsync(ApplicationUser user) =>
        user.EmailConfirmed && (await userManager.GetRolesAsync(user)).Count == 0;

    private async Task AddAdminRoleAsync(ApplicationUser admin)
    {
        var addedToRole = await userManager.AddToRoleAsync(admin, Roles.Admin);
        if (!addedToRole.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not assign the Admin role: " + string.Join(" ", addedToRole.Errors.Select(e => e.Description)));
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Default admin {UserId} had no role after an interrupted start; Admin role added")]
    private static partial void LogRecovered(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Default admin {UserId} created")]
    private static partial void LogCreated(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No admin exists and DefaultAdmin:Email/Password are not configured; skipping admin creation")]
    private static partial void LogNotConfigured(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No admin exists but the DefaultAdmin email belongs to an existing account; skipping admin creation")]
    private static partial void LogEmailTaken(ILogger logger);
}
