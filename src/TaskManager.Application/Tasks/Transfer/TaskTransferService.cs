using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TaskManager.Application.Common.Exceptions;
using TaskManager.Application.Common.Interfaces;
using TaskManager.Domain.Entities;
using TaskManager.Domain.Enums;

namespace TaskManager.Application.Tasks.Transfer;

public sealed partial class TaskTransferService(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ITaskNotifier notifier,
    ILogger<TaskTransferService> logger) : ITaskTransferService
{
    public const string FileField = "file";

    public static readonly IReadOnlyList<string> Columns =
        ["Title", "Description", "Status", "Priority", "DueDate", "Category", "AssignedTo", "CreatedBy", "CreatedAt", "CompletedAt"];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private const int TitleMax = 200;
    private const int DescriptionMax = 4000;

    // ---------- Export ----------------------------------------------------------------

    public async Task<ExportFile> ExportAsync(TaskQuery query, TaskFileFormat format, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var tasks = TaskService.Filter(db.Tasks.VisibleTo(currentUser), query, now);
        if (await tasks.CountAsync(cancellationToken) > TaskTransferLimits.MaxExportRows)
        {
            throw new ValidationException("export",
                $"More than {TaskTransferLimits.MaxExportRows} tasks match. Narrow the filters and export again.");
        }

        var records = await TaskService.Sort(tasks, query.SortBy, query.SortDescending)
            .Select(t => new TaskRecord(
                t.Title,
                t.Description,
                t.Status.ToString(),
                t.Priority.ToString(),
                t.DueDate,
                t.Category == null ? null : t.Category.Name,
                t.AssignedTo!.Email ?? string.Empty,
                t.CreatedBy!.Email ?? string.Empty,
                t.CreatedAt,
                t.CompletedAt))
            .ToListAsync(cancellationToken);

        LogExported(logger, records.Count, format, currentUser.UserId);

        var stamp = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return format == TaskFileFormat.Json
            ? new ExportFile(JsonSerializer.SerializeToUtf8Bytes(records, JsonOptions), "application/json", $"tasks-{stamp}.json")
            : new ExportFile(ToCsvBytes(records), "text/csv; charset=utf-8", $"tasks-{stamp}.csv");
    }

    private static byte[] ToCsvBytes(IEnumerable<TaskRecord> records)
    {
        var csv = Csv.Write(Columns, records.Select(r => new[]
        {
            Csv.Protect(r.Title),
            r.Description is null ? null : Csv.Protect(r.Description),
            r.Status,
            r.Priority,
            FormatDate(r.DueDate),
            r.Category is null ? null : Csv.Protect(r.Category),
            r.AssignedTo,
            r.CreatedBy,
            FormatDate(r.CreatedAt),
            FormatDate(r.CompletedAt),
        }));

        // The byte-order mark makes Excel read the file as UTF-8 (names with accents, emoji).
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv)];
    }

    private static string? FormatDate(DateTime? value) =>
        value?.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    // ---------- Import ----------------------------------------------------------------

    /// <summary>One incoming row, still as text; <see cref="Label"/> is how errors refer to it.</summary>
    private sealed record ImportRow(string Label, Func<string, string?> Get);

    public async Task<ImportResult> ImportAsync(Stream content, TaskFileFormat format, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var rows = format == TaskFileFormat.Json ? await ReadJsonAsync(content, cancellationToken) : ReadCsv(content);
        if (rows.Count == 0)
        {
            throw new ValidationException(FileField, "The file has no tasks in it.");
        }

        if (rows.Count > TaskTransferLimits.MaxImportRows)
        {
            throw new ValidationException(FileField, $"A file can hold at most {TaskTransferLimits.MaxImportRows} tasks; this one has {rows.Count}.");
        }

        var categories = await db.Categories.AsNoTracking().ToListAsync(cancellationToken);
        var categoryByName = categories.ToDictionary(c => c.Name, c => c.Id, StringComparer.OrdinalIgnoreCase);
        var userByEmail = await LoadAssignableUsersAsync(rows, cancellationToken);

        var errors = new Dictionary<string, string[]>();
        var tasks = new List<TaskItem>(rows.Count);
        foreach (var row in rows)
        {
            var problems = new List<string>();
            var task = Parse(row, categoryByName, userByEmail, problems);
            if (problems.Count > 0)
            {
                errors[row.Label] = [.. problems];
            }
            else
            {
                tasks.Add(task);
            }
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        db.Tasks.AddRange(tasks);
        await db.SaveChangesAsync(cancellationToken);
        LogImported(logger, tasks.Count, format, currentUser.UserId);

        var assignees = tasks.Select(t => t.AssignedToId).Distinct().ToArray();
        await notifier.NotifyAsync(
            new TaskChange(TaskChangeKind.Imported, Guid.Empty, string.Empty, TaskItemStatus.Pending, assignees, tasks.Count),
            CancellationToken.None);

        return new ImportResult(tasks.Count);
    }

    private TaskItem Parse(
        ImportRow row,
        Dictionary<string, Guid> categoryByName,
        Dictionary<string, Guid> userByEmail,
        List<string> problems)
    {
        var title = Clean(row.Get("Title"));
        if (string.IsNullOrWhiteSpace(title))
        {
            problems.Add("Title is required.");
        }
        else if (title.Length > TitleMax)
        {
            problems.Add($"Title is longer than {TitleMax} characters.");
        }

        var description = Clean(row.Get("Description"));
        if (description?.Length > DescriptionMax)
        {
            problems.Add($"Description is longer than {DescriptionMax} characters.");
        }

        var status = ParseEnum(row.Get("Status"), TaskItemStatus.Pending, "Status", problems);
        var priority = ParseEnum(row.Get("Priority"), TaskPriority.Medium, "Priority", problems);
        var dueDate = ParseDate(row.Get("DueDate"), problems);

        Guid? categoryId = null;
        var category = Clean(row.Get("Category"));
        if (!string.IsNullOrEmpty(category))
        {
            if (categoryByName.TryGetValue(category, out var id))
            {
                categoryId = id;
            }
            else
            {
                problems.Add($"Category '{category}' does not exist.");
            }
        }

        var assigneeId = ResolveAssignee(Clean(row.Get("AssignedTo")), userByEmail, problems);

        return new TaskItem
        {
            Title = title ?? string.Empty,
            Description = string.IsNullOrEmpty(description) ? null : description,
            Status = status,
            Priority = priority,
            DueDate = dueDate,
            CategoryId = categoryId,
            AssignedToId = assigneeId,
            CreatedById = currentUser.UserId,
        };
    }

    /// <summary>Same rules as the API: users import only for themselves, admins for anyone.</summary>
    private Guid ResolveAssignee(string? email, Dictionary<string, Guid> userByEmail, List<string> problems)
    {
        if (string.IsNullOrEmpty(email))
        {
            return currentUser.UserId;
        }

        if (!userByEmail.TryGetValue(email, out var userId))
        {
            problems.Add(currentUser.IsAdmin
                ? $"No user has the email '{email}'."
                : "Only admins can assign tasks to other users. Leave AssignedTo empty or use your own email.");
            return currentUser.UserId;
        }

        return userId;
    }

    /// <summary>Admins may assign to anyone named in the file; users only to themselves.</summary>
    private async Task<Dictionary<string, Guid>> LoadAssignableUsersAsync(IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken)
    {
        var users = db.Users.AsNoTracking();
        if (!currentUser.IsAdmin)
        {
            var me = currentUser.UserId;
            users = users.Where(u => u.Id == me);
        }
        else
        {
            var emails = rows.Select(r => Clean(r.Get("AssignedTo"))).OfType<string>().Where(e => e.Length > 0)
                .Select(e => e.ToUpperInvariant()).Distinct().ToList();
            users = users.Where(u => u.NormalizedEmail != null && emails.Contains(u.NormalizedEmail));
        }

        var found = await users.Select(u => new { u.Id, u.Email }).ToListAsync(cancellationToken);
        return found.Where(u => u.Email != null)
            .ToDictionary(u => u.Email!, u => u.Id, StringComparer.OrdinalIgnoreCase);
    }

    private static string? Clean(string? value) => value?.Trim();

    /// <summary>Accepts the enum name in any case and with spaces, e.g. "InProgress" or "in progress".</summary>
    private static T ParseEnum<T>(string? value, T fallback, string field, List<string> problems)
        where T : struct, Enum
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return fallback;
        }

        var compact = text.Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);
        if (compact.Length > 0 && !char.IsDigit(compact[0]) && Enum.TryParse<T>(compact, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
        {
            return parsed;
        }

        problems.Add($"{field} '{text}' is not one of: {string.Join(", ", Enum.GetNames<T>())}.");
        return fallback;
    }

    /// <summary>ISO 8601 dates; values without an offset are read as UTC.</summary>
    private static DateTime? ParseDate(string? value, List<string> problems)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
        {
            return parsed;
        }

        problems.Add($"DueDate '{text}' is not a date. Use a format like 2026-12-31 or 2026-12-31T17:00:00Z.");
        return null;
    }

    private static List<ImportRow> ReadCsv(Stream content)
    {
        using var reader = new StreamReader(content, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);

        IReadOnlyList<string> header;
        IReadOnlyList<CsvRow> records;
        try
        {
            (header, records) = Csv.Read(reader);
        }
        catch (FormatException ex)
        {
            throw new ValidationException(FileField, "This is not a valid CSV file. " + ex.Message);
        }

        var index = header
            .Select((name, i) => (Name: name.Trim(), Index: i))
            .Where(c => c.Name.Length > 0)
            .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Index, StringComparer.OrdinalIgnoreCase);

        if (header.Count > 0 && !index.ContainsKey("Title"))
        {
            throw new ValidationException(FileField, "The first line must be a header with at least a Title column.");
        }

        return records
            .Select(r => new ImportRow(
                $"Row {r.Line}",
                // The formula-protection apostrophe is a CSV-only encoding, so it is undone here, not for JSON.
                column => index.TryGetValue(column, out var i) && i < r.Cells.Count ? Csv.Unprotect(r.Cells[i].Trim()) : null))
            .ToList();
    }

    private static async Task<List<ImportRow>> ReadJsonAsync(Stream content, CancellationToken cancellationToken)
    {
        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            throw new ValidationException(FileField, "This is not a valid JSON file.");
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new ValidationException(FileField, "The JSON file must contain a list of tasks: [ { \"title\": … }, … ].");
            }

            var rows = new List<ImportRow>();
            var number = 0;
            foreach (var item in document.RootElement.EnumerateArray())
            {
                number++;
                if (item.ValueKind != JsonValueKind.Object)
                {
                    throw new ValidationException($"Item {number}", "Each task must be a JSON object.");
                }

                var values = item.EnumerateObject()
                    .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => ToText(g.First().Value), StringComparer.OrdinalIgnoreCase);
                rows.Add(new ImportRow($"Item {number}", column => values.GetValueOrDefault(column)));
            }

            return rows;
        }
    }

    private static string? ToText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => value.GetRawText(),
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "Exported {Count} tasks as {Format} for {UserId}")]
    private static partial void LogExported(ILogger logger, int count, TaskFileFormat format, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Imported {Count} tasks from {Format} for {UserId}")]
    private static partial void LogImported(ILogger logger, int count, TaskFileFormat format, Guid userId);
}
