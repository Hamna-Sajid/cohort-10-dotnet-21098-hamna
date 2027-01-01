using Microsoft.EntityFrameworkCore;
using TaskManager.Domain.Entities;

namespace TaskManager.Application.Common.Interfaces;

/// <summary>The data access surface the application layer needs, implemented by the EF Core context.</summary>
public interface IApplicationDbContext
{
    DbSet<TaskItem> Tasks { get; }
    DbSet<Category> Categories { get; }
    DbSet<ApplicationUser> Users { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
