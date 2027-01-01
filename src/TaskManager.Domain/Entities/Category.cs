namespace TaskManager.Domain.Entities;

public class Category
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Hex colour (e.g. "#E4572E") used by the UI to tag tasks.</summary>
    public string Color { get; set; } = "#888888";

    public ICollection<TaskItem> Tasks { get; set; } = [];
}
