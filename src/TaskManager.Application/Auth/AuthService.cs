using Microsoft.AspNetCore.Identity;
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
    ILogger<AuthService> logger) : IAuthService
{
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
        ThrowIfFailed(await userManager.AddToRoleAsync(user, Roles.User));

        LogRegistered(logger, user.Id);
        return CreateResponse(user, [Roles.User]);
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
            await userManager.AccessFailedAsync(user);
            LogLoginWrongPassword(logger, user.Id);
            throw new UnauthorizedException(InvalidCredentialsMessage);
        }

        await userManager.ResetAccessFailedCountAsync(user);

        var roles = await userManager.GetRolesAsync(user);
        LogLoggedIn(logger, user.Id);
        return CreateResponse(user, [.. roles]);
    }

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
}
