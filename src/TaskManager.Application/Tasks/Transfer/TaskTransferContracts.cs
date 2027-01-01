namespace TaskManager.Application.Tasks.Transfer;

public enum TaskFileFormat
{
    Csv,
    Json,
}

/// <summary>A task as it appears in an export file. Import reads the same columns.</summary>
public sealed record TaskRecord(
    string Title,
    string? Description,
    string Status,
    string Priority,
    DateTime? DueDate,
    string? Category,
    string AssignedTo,
    string CreatedBy,
    DateTime CreatedAt,
    DateTime? CompletedAt);

public sealed record ExportFile(byte[] Content, string ContentType, string FileName);

public sealed record ImportResult(int Imported);

public static class TaskTransferLimits
{
    public const int MaxImportRows = 1000;
    public const int MaxImportBytes = 1024 * 1024;
    public const int MaxExportRows = 10_000;
}

public interface ITaskTransferService
{
    /// <summary>Visible tasks matching the list filters and sort order (paging is ignored).</summary>
    Task<ExportFile> ExportAsync(TaskQuery query, TaskFileFormat format, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a task for every row, or none: any invalid row rejects the whole file with a
    /// <see cref="Common.Exceptions.ValidationException"/> listing each problem by row.
    /// </summary>
    Task<ImportResult> ImportAsync(Stream content, TaskFileFormat format, CancellationToken cancellationToken = default);
}
