using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TaskManager.Application.Common.Exceptions;
using TaskManager.Application.Common.Interfaces;
using TaskManager.Domain.Entities;

namespace TaskManager.Application.Categories;

public sealed partial class CategoryService(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    ILogger<CategoryService> logger) : ICategoryService
{
    public async Task<IReadOnlyList<CategoryDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await db.Categories
            .OrderBy(c => c.Name)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Color))
            .ToListAsync(cancellationToken);

    public async Task<CategoryDto> CreateAsync(CategoryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureAdmin();

        var name = request.Name.Trim();
        await EnsureNameIsFreeAsync(name, exceptId: null, cancellationToken);

        var category = new Category { Name = name, Color = request.Color.ToUpperInvariant() };
        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);

        LogCreated(logger, category.Id, currentUser.UserId);
        return ToDto(category);
    }

    public async Task<CategoryDto> UpdateAsync(Guid id, CategoryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureAdmin();

        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new NotFoundException("Category", id);

        var name = request.Name.Trim();
        await EnsureNameIsFreeAsync(name, exceptId: id, cancellationToken);

        category.Name = name;
        category.Color = request.Color.ToUpperInvariant();
        await db.SaveChangesAsync(cancellationToken);

        LogUpdated(logger, category.Id, currentUser.UserId);
        return ToDto(category);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        EnsureAdmin();

        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new NotFoundException("Category", id);

        db.Categories.Remove(category);
        await db.SaveChangesAsync(cancellationToken);

        LogDeleted(logger, id, currentUser.UserId);
    }

    private void EnsureAdmin()
    {
        if (!currentUser.IsAdmin)
        {
            throw new ForbiddenException("Only admins can manage categories.");
        }
    }

    private async Task EnsureNameIsFreeAsync(string name, Guid? exceptId, CancellationToken cancellationToken)
    {
        // Categories are a short list, so compare in memory with one well-defined rule
        // instead of depending on the database collation.
        var existing = await db.Categories
            .Where(c => c.Id != exceptId)
            .Select(c => c.Name)
            .ToListAsync(cancellationToken);
        var taken = existing.Exists(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

        if (taken)
        {
            throw new ConflictException($"A category named '{name}' already exists.");
        }
    }

    private static CategoryDto ToDto(Category c) => new(c.Id, c.Name, c.Color);

    [LoggerMessage(Level = LogLevel.Information, Message = "Category {CategoryId} created by {UserId}")]
    private static partial void LogCreated(ILogger logger, Guid categoryId, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Category {CategoryId} updated by {UserId}")]
    private static partial void LogUpdated(ILogger logger, Guid categoryId, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Category {CategoryId} deleted by {UserId}")]
    private static partial void LogDeleted(ILogger logger, Guid categoryId, Guid userId);
}
