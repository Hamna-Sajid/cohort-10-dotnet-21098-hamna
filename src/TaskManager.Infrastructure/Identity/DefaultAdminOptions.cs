namespace TaskManager.Infrastructure.Identity;

/// <summary>
/// The admin account created on first start. Password must come from user-secrets or an
/// environment variable (DefaultAdmin__Password); without it no admin is created.
/// </summary>
public sealed class DefaultAdminOptions
{
    public const string SectionName = "DefaultAdmin";

    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = "Administrator";
    public string? Password { get; set; }
}
