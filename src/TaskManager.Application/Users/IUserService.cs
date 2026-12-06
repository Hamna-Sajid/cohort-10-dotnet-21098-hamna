namespace TaskManager.Application.Users;

public interface IUserService
{
    Task<UserDto> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>All users with their roles, ordered by name. Used by admins when assigning tasks.</summary>
    Task<IReadOnlyList<UserDto>> GetAllAsync(CancellationToken cancellationToken = default);
}
