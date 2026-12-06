using Microsoft.AspNetCore.Identity;

namespace TaskManager.Infrastructure.Identity;

public static class IdentitySetup
{
    /// <summary>Password, lockout and user rules. Shared with tests so they exercise the real policy.</summary>
    public static void ConfigureOptions(IdentityOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.User.RequireUniqueEmail = true;

        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = false;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    }
}
