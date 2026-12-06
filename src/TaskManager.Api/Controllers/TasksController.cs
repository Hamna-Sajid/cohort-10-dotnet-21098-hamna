using Microsoft.AspNetCore.Mvc;
using TaskManager.Application.Common.Models;
using TaskManager.Application.Common.Exceptions;
using TaskManager.Application.Tasks;
using TaskManager.Application.Tasks.Transfer;

namespace TaskManager.Api.Controllers;

/// <summary>
/// Tasks for the signed-in user. Admins see and manage all tasks and can assign them to
/// anyone; regular users only see tasks assigned to them, and their new tasks are assigned
/// to themselves.
/// </summary>
[ApiController]
[Route("api/tasks")]
public sealed class TasksController(ITaskService taskService, ITaskTransferService transferService) : ControllerBase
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

    /// <summary>Search, filter, sort and page through visible tasks.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<TaskDto>>(StatusCodes.Status200OK)]
    public Task<PagedResult<TaskDto>> GetTasks([FromQuery] TaskQuery query, CancellationToken cancellationToken) =>
        taskService.GetTasksAsync(query, cancellationToken);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<TaskDto> GetTask(Guid id, CancellationToken cancellationToken) =>
        taskService.GetTaskAsync(id, cancellationToken);

    [HttpPost]
    [ProducesResponseType<TaskDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<TaskDto>> CreateTask(CreateTaskRequest request, CancellationToken cancellationToken)
    {
        var task = await taskService.CreateTaskAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetTask), new { id = task.Id }, task);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<TaskDto> UpdateTask(Guid id, UpdateTaskRequest request, CancellationToken cancellationToken) =>
        taskService.UpdateTaskAsync(id, request, cancellationToken);

    /// <summary>Change only the status (e.g. from a board or a quick toggle).</summary>
    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<TaskDto> UpdateStatus(Guid id, UpdateTaskStatusRequest request, CancellationToken cancellationToken) =>
        taskService.UpdateStatusAsync(id, request, cancellationToken);

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteTask(Guid id, CancellationToken cancellationToken)
    {
        await taskService.DeleteTaskAsync(id, cancellationToken);
        return NoContent();
    }
}
