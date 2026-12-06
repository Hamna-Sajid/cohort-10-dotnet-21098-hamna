using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskManager.Application.Common.Exceptions;
using TaskManager.Domain.Constants;
using TaskManager.Domain.Entities;

namespace TaskManager.Application.Users;

public sealed class UserService(UserManager<ApplicationUser> userManager) : IUserService
{
    public async Task<UserDto> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
            ?? throw new NotFoundException("User", userId);

        var roles = await userManager.GetRolesAsync(user);
        return ToDto(user, [.. roles]);
    }

    public async Task<IReadOnlyList<UserDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        // Two roles only, so two queries for role membership beat one query per user.
        var adminIds = (await userManager.GetUsersInRoleAsync(Roles.Admin)).Select(u => u.Id).ToHashSet();
        var users = await userManager.Users.OrderBy(u => u.FullName).ToListAsync(cancellationToken);

        return [.. users.Select(u => ToDto(u, adminIds.Contains(u.Id) ? [Roles.Admin] : [Roles.User]))];
    }

    internal static UserDto ToDto(ApplicationUser user, IReadOnlyList<string> roles) =>
        new(user.Id, user.FullName, user.Email ?? string.Empty, roles, user.CreatedAt);
}
