using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace TaskManager.Api.Infrastructure;

public static class RateLimitPolicies
{
    /// <summary>Applied to login/register to slow down credential stuffing.</summary>
    public const string Auth = "auth";

    public static IServiceCollection AddAppRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(Auth, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });
}
