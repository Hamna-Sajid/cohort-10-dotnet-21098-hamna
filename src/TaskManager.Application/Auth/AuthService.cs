using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskManager.Application.Common.Exceptions;
using TaskManager.Application.Common.Interfaces;
using TaskManager.Application.Users;
using TaskManager.Domain.Constants;
using TaskManager.Domain.Entities;

namespace TaskManager.Application.Auth;

public sealed partial class AuthService(
    UserManager<ApplicationUser> userManager,
    ITokenService tokenService,
    IServiceScopeFactory scopeFactory,
    ILogger<AuthService> logger) : IAuthService
{
    private const int MaxFailedAttemptSaves = 5;

    // Same message for unknown email and wrong password, so attackers cannot probe for accounts.
    internal const string InvalidCredentialsMessage = "Invalid email or password.";
    internal const string LockedOutMessage = "Too many failed attempts. Please try again in a few minutes.";

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var email = request.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            throw new ConflictException("An account with this email already exists.");
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = request.FullName.Trim(),
        };

        ThrowIfFailed(await userManager.CreateAsync(user, request.Password));
        await AddToUserRoleOrRemoveAsync(user);

        LogRegistered(logger, user.Id);
        return CreateResponse(user, [Roles.User]);
    }

    /// <summary>
    /// The user and its role are saved separately, so if the role cannot be added the new
    /// account is deleted again: registration never leaves an account without a role.
    /// </summary>
    private async Task AddToUserRoleOrRemoveAsync(ApplicationUser user)
    {
        IdentityResult result;
        try
        {
            result = await userManager.AddToRoleAsync(user, Roles.User);
        }
        catch
        {
            await RemoveFailedRegistrationAsync(user);
            throw;
        }

        if (!result.Succeeded)
        {
            await RemoveFailedRegistrationAsync(user);
            ThrowIfFailed(result);
        }
    }

    private async Task RemoveFailedRegistrationAsync(ApplicationUser user)
    {
        try
        {
            // A fresh scope, so changes left over from the failed save are not retried.
            using var scope = scopeFactory.CreateScope();
            var freshManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var stored = await freshManager.FindByIdAsync(user.Id.ToString());
            var deleted = stored is null || (await freshManager.DeleteAsync(stored)).Succeeded;
            if (!deleted)
            {
                LogRegistrationCleanupFailed(logger, user.Id, null);
            }
        }
        catch (Exception ex)
        {
            LogRegistrationCleanupFailed(logger, user.Id, ex);
        }
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            LogLoginUnknownEmail(logger);
            throw new UnauthorizedException(InvalidCredentialsMessage);
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            LogLoginLockedOut(logger, user.Id);
            throw new UnauthorizedException(LockedOutMessage);
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            await RecordFailedAttemptAsync(user);
            LogLoginWrongPassword(logger, user.Id);
            throw new UnauthorizedException(InvalidCredentialsMessage);
        }

        await userManager.ResetAccessFailedCountAsync(user);

        var roles = await userManager.GetRolesAsync(user);
        LogLoggedIn(logger, user.Id);
        return CreateResponse(user, [.. roles]);
    }

    /// <summary>
    /// Counts a wrong password towards lockout. Two wrong passwords at the same moment can
    /// collide on the user's concurrency stamp; the losing one is retried on a freshly loaded
    /// copy of the user, so every attempt counts and lockout still triggers on time.
    /// </summary>
    private async Task RecordFailedAttemptAsync(ApplicationUser user)
    {
        var result = await userManager.AccessFailedAsync(user);
        for (var attempt = 1; IsConcurrencyFailure(result) && attempt < MaxFailedAttemptSaves; attempt++)
        {
            using var scope = scopeFactory.CreateScope();
            var freshManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var fresh = await freshManager.FindByIdAsync(user.Id.ToString());
            if (fresh is null)
            {
                return;
            }

            result = await freshManager.AccessFailedAsync(fresh);
        }

        if (!result.Succeeded)
        {
            LogFailedAttemptNotRecorded(logger, user.Id, string.Join(", ", result.Errors.Select(e => e.Code)));
        }
    }

    private static bool IsConcurrencyFailure(IdentityResult result) =>
        !result.Succeeded && result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure));

    private AuthResponse CreateResponse(ApplicationUser user, IReadOnlyList<string> roles)
    {
        var token = tokenService.CreateAccessToken(user, roles);
        return new AuthResponse(token.Token, token.ExpiresAt, UserService.ToDto(user, roles));
    }

    /// <summary>Converts Identity errors into a 400 response grouped by field.</summary>
    private static void ThrowIfFailed(IdentityResult result)
    {
        if (result.Succeeded)
        {
            return;
        }

        if (result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            throw new ConflictException("An account with this email already exists.");
        }

        var errors = result.Errors
            .GroupBy(e => FieldFor(e.Code))
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());

        throw new ValidationException(errors);
    }

    /// <summary>Which form field an Identity error code belongs to.</summary>
    private static string FieldFor(string code)
    {
        if (code.StartsWith("Password", StringComparison.Ordinal))
        {
            return "Password";
        }

        return code.Contains("Email", StringComparison.Ordinal) || code.Contains("UserName", StringComparison.Ordinal)
            ? "Email"
            : "General";
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} registered")]
    private static partial void LogRegistered(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} logged in")]
    private static partial void LogLoggedIn(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Login failed: no account for the supplied email")]
    private static partial void LogLoginUnknownEmail(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Login failed for user {UserId}: wrong password")]
    private static partial void LogLoginWrongPassword(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Login blocked for user {UserId}: account locked out")]
    private static partial void LogLoginLockedOut(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not record a failed login for user {UserId}: {Errors}")]
    private static partial void LogFailedAttemptNotRecorded(ILogger logger, Guid userId, string errors);

    [LoggerMessage(Level = LogLevel.Error, Message = "Registration of user {UserId} failed and the account could not be removed")]
    private static partial void LogRegistrationCleanupFailed(ILogger logger, Guid userId, Exception? exception);
}
