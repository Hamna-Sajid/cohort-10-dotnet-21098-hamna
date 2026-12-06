namespace TaskManager.Domain.Constants;

/// <summary>
/// The two roles in the system. Admins can see every task and assign tasks to anyone;
/// regular users only work with tasks assigned to them.
/// </summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string User = "User";

    public static readonly IReadOnlyList<string> All = [Admin, User];
}
