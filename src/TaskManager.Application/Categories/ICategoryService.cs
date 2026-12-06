namespace TaskManager.Application.Categories;

public interface ICategoryService
{
    Task<IReadOnlyList<CategoryDto>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Admin only.</summary>
    Task<CategoryDto> CreateAsync(CategoryRequest request, CancellationToken cancellationToken = default);

    /// <summary>Admin only.</summary>
    Task<CategoryDto> UpdateAsync(Guid id, CategoryRequest request, CancellationToken cancellationToken = default);

    /// <summary>Admin only. Tasks in the category become uncategorized.</summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
