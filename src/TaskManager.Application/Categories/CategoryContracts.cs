using System.ComponentModel.DataAnnotations;

namespace TaskManager.Application.Categories;

public sealed record CategoryDto(Guid Id, string Name, string Color);

public sealed record CategoryRequest(
    [Required, StringLength(50, MinimumLength = 1)] string Name,
    [Required, RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "Color must be a hex value like #E4572E.")] string Color);
