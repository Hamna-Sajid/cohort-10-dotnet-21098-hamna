using Microsoft.AspNetCore.Identity;
using TaskManager.Domain.Constants;
using TaskManager.Domain.Entities;

namespace TaskManager.Infrastructure.Persistence;

/// <summary>
/// Static reference data inserted by migrations. Ids and concurrency stamps are fixed so
/// EF does not see a model change (and emit a new migration) on every build.
/// The default admin user is NOT seeded here: its password comes from configuration
/// and it is created at startup.
/// </summary>
public static class SeedData
{
    public static readonly Guid AdminRoleId = Guid.Parse("8d04dce2-969a-435d-bba4-df3f325983dc");
    public static readonly Guid UserRoleId = Guid.Parse("2c5e174e-3b0e-446f-86af-483d56fd7210");

    public static IReadOnlyList<IdentityRole<Guid>> Roles { get; } =
    [
        new() { Id = AdminRoleId, Name = Domain.Constants.Roles.Admin, NormalizedName = "ADMIN", ConcurrencyStamp = "a1f6c0b2-0f43-4c9e-9a51-6f1d3c1e7a01" },
        new() { Id = UserRoleId, Name = Domain.Constants.Roles.User, NormalizedName = "USER", ConcurrencyStamp = "b7e2d4c3-5a8f-4b1e-8c62-2e9f4d0b8b02" },
    ];

    public static IReadOnlyList<Category> Categories { get; } =
    [
        new() { Id = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e"), Name = "Work", Color = "#E4572E" },
        new() { Id = Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7"), Name = "Personal", Color = "#29335C" },
        new() { Id = Guid.Parse("3f2504e0-4f89-41d3-9a0c-0305e82c3301"), Name = "Learning", Color = "#F3A712" },
        new() { Id = Guid.Parse("9b2d8f1a-6c3e-4e5b-a7d9-1f0c2b3a4d5e"), Name = "Health", Color = "#669BBC" },
    ];
}
