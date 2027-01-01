namespace TaskManager.Application.Users;

public sealed record UserDto(
    Guid Id,
    string FullName,
    string Email,
    IReadOnlyList<string> Roles,
    DateTime CreatedAt);
