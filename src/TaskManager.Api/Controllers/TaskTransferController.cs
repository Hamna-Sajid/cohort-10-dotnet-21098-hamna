using Microsoft.AspNetCore.Mvc;
using TaskManager.Application.Common.Exceptions;
using TaskManager.Application.Tasks;
using TaskManager.Application.Tasks.Transfer;

namespace TaskManager.Api.Controllers;

/// <summary>
/// Export and import of tasks. Shares the <c>api/tasks</c> route with <see cref="TasksController"/>,
/// but lives on its own because file handling is a separate concern from task CRUD.
/// </summary>
[ApiController]
[Route("api/tasks")]
[Tags("Tasks")]
public sealed class TaskTransferController(ITaskTransferService transferService) : ControllerBase
{
    /// <summary>
    /// Download visible tasks as CSV or JSON. Takes the same filters and sort as the list;
    /// paging is ignored.
    /// </summary>
    [HttpGet("export")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<FileContentResult> Export(
        [FromQuery] TaskQuery query,
        CancellationToken cancellationToken,
        [FromQuery] TaskFileFormat format = TaskFileFormat.Csv)
    {
        var file = await transferService.ExportAsync(query, format, cancellationToken);
        return File(file.Content, file.ContentType, file.FileName);
    }

    /// <summary>
    /// Create tasks from a .csv or .json file in the export layout. All or nothing: if any
    /// row is invalid nothing is imported and the errors are listed per row.
    /// </summary>
    [HttpPost("import")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(TaskTransferLimits.MaxImportBytes + 64 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = TaskTransferLimits.MaxImportBytes + 64 * 1024)]
    [ProducesResponseType<ImportResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ImportResult> Import(IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new ValidationException(TaskTransferService.FileField, "Choose a .csv or .json file to import.");
        }

        if (file.Length > TaskTransferLimits.MaxImportBytes)
        {
            throw new ValidationException(TaskTransferService.FileField, "The file is larger than 1 MB.");
        }

        var format = Path.GetExtension(file.FileName).ToUpperInvariant() switch
        {
            ".CSV" => TaskFileFormat.Csv,
            ".JSON" => TaskFileFormat.Json,
            _ => throw new ValidationException(TaskTransferService.FileField, "Only .csv and .json files can be imported."),
        };

        await using var stream = file.OpenReadStream();
        return await transferService.ImportAsync(stream, format, cancellationToken);
    }
}
