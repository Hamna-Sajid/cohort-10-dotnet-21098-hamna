namespace TaskManager.Application.Auth;

public interface IAuthService
{
    /// <summary>Creates a regular (User role) account and signs it in.</summary>
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
}
