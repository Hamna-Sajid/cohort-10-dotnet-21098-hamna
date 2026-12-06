using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace TaskManager.Api.Infrastructure;

public static class RateLimitPolicies
{
    /// <summary>Applied to login/register to slow down credential stuffing.</summary>
    public const string Auth = "auth";

    /// <summary>Requests per minute per client IP on the auth endpoints (default 10).</summary>
    public const string AuthPermitLimitKey = "RateLimiting:AuthPermitLimit";

    public static IServiceCollection AddAppRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(Auth, context =>
            {
                // Read per partition so the limit follows the host's final configuration.
                var permitLimit = context.RequestServices.GetRequiredService<IConfiguration>()
                    .GetValue(AuthPermitLimitKey, 10);

                return RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = permitLimit,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    });
            });
        });
}
