using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TaskManager.Application.Common.Exceptions;
using TaskManager.Application.Tasks;
using TaskManager.Application.Tasks.Transfer;
using TaskManager.Domain.Enums;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Application.Transfer;

public sealed class TaskTransferServiceTests
{
    private static MemoryStream Text(string content) => new(Encoding.UTF8.GetBytes(content));

    private static string Decode(ExportFile file) => Encoding.UTF8.GetString(file.Content).TrimStart('﻿');

    private static async Task<ValidationException> ImportFailsAsync(TaskTestHost host, string content, TaskFileFormat format = TaskFileFormat.Csv) =>
        await Assert.ThrowsAsync<ValidationException>(() => host.Transfer.ImportAsync(Text(content), format));

    // ---------- Export ----------------------------------------------------------------

    [Fact]
    public async Task Csv_export_has_a_header_and_one_row_per_visible_task()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("Alice's report", TaskPriority.High, dueDate: new DateTime(2026, 6, 1, 17, 0, 0, DateTimeKind.Utc),
            categoryId: TaskTestHost.WorkCategoryId, description: "Line one, with comma");
        host.ActAsBob();
        await host.CreateAsync("Bob's secret");
        host.ActAsAlice();

        var file = await host.Transfer.ExportAsync(new TaskQuery(), TaskFileFormat.Csv);

        Assert.Equal("text/csv; charset=utf-8", file.ContentType);
        Assert.Equal("tasks-2026-05-10.csv", file.FileName);
        Assert.Equal(Encoding.UTF8.GetPreamble(), file.Content[..3]);
        var (header, rows) = Csv.Read(new StringReader(Decode(file)));
        Assert.Equal(TaskTransferService.Columns, header);
        var row = Assert.Single(rows).Cells;
        Assert.Equal(
            ["Alice's report", "Line one, with comma", "Pending", "High", "2026-06-01T17:00:00Z", "Work", "alice@test.local", "alice@test.local", "2026-05-10T09:00:00Z", ""],
            row);
    }

    [Fact]
    public async Task Export_uses_the_list_filters_and_sort_order()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("Low one", TaskPriority.Low);
        await host.CreateAsync("Critical one", TaskPriority.Critical);
        await host.CreateAsync("Done one", TaskPriority.High, TaskItemStatus.Completed);

        var file = await host.Transfer.ExportAsync(
            new TaskQuery { Status = TaskItemStatus.Pending, SortBy = TaskSortField.Priority, SortDescending = true, PageSize = 1 },
            TaskFileFormat.Csv);

        var (_, rows) = Csv.Read(new StringReader(Decode(file)));
        Assert.Equal(["Critical one", "Low one"], rows.Select(r => r.Cells[0]));
    }

    [Fact]
    public async Task Admins_export_everyones_tasks()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("Alice's");
        host.ActAsBob();
        await host.CreateAsync("Bob's");
        host.ActAsAdmin();

        var file = await host.Transfer.ExportAsync(new TaskQuery { SortBy = TaskSortField.Title, SortDescending = false }, TaskFileFormat.Csv);

        var (_, rows) = Csv.Read(new StringReader(Decode(file)));
        Assert.Equal(["Alice's", "Bob's"], rows.Select(r => r.Cells[0]));
    }

    [Fact]
    public async Task Json_export_is_a_list_of_readable_records()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("Ship it", TaskPriority.Critical, TaskItemStatus.InProgress);

        var file = await host.Transfer.ExportAsync(new TaskQuery(), TaskFileFormat.Json);

        Assert.Equal(("application/json", "tasks-2026-05-10.json"), (file.ContentType, file.FileName));
        using var json = JsonDocument.Parse(file.Content);
        var item = Assert.Single(json.RootElement.EnumerateArray().ToList());
        Assert.Equal("Ship it", item.GetProperty("title").GetString());
        Assert.Equal("InProgress", item.GetProperty("status").GetString());
        Assert.Equal("Critical", item.GetProperty("priority").GetString());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("category").ValueKind);
    }

    [Fact]
    public async Task Csv_export_neutralises_formulas_and_import_restores_them()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("=HYPERLINK(\"http://evil\")");

        var csv = Decode(await host.Transfer.ExportAsync(new TaskQuery(), TaskFileFormat.Csv));
        Assert.StartsWith("\"'=HYPERLINK", csv.Split("\r\n")[1], StringComparison.Ordinal);

        await host.Transfer.ImportAsync(Text(csv), TaskFileFormat.Csv);
        Assert.Equal(2, await host.Db.Tasks.CountAsync(t => t.Title == "=HYPERLINK(\"http://evil\")"));
    }

    // ---------- Import ----------------------------------------------------------------

    [Fact]
    public async Task Exported_files_import_back_unchanged()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("Round trip", TaskPriority.High, TaskItemStatus.InProgress,
            new DateTime(2026, 7, 1, 8, 30, 0, DateTimeKind.Utc), TaskTestHost.WorkCategoryId, description: "Multi\nline, \"quoted\"");

        var csv = await host.Transfer.ExportAsync(new TaskQuery(), TaskFileFormat.Csv);
        var json = await host.Transfer.ExportAsync(new TaskQuery(), TaskFileFormat.Json);
        await host.Transfer.ImportAsync(new MemoryStream(csv.Content), TaskFileFormat.Csv);
        await host.Transfer.ImportAsync(new MemoryStream(json.Content), TaskFileFormat.Json);

        var copies = await host.Db.Tasks.Where(t => t.Title == "Round trip").ToListAsync();
        Assert.Equal(3, copies.Count);
        Assert.All(copies, t =>
        {
            Assert.Equal(("Multi\nline, \"quoted\"", TaskPriority.High, TaskItemStatus.InProgress), (t.Description, t.Priority, t.Status));
            Assert.Equal((new DateTime(2026, 7, 1, 8, 30, 0, DateTimeKind.Utc), TaskTestHost.WorkCategoryId, host.Alice.Id), (t.DueDate, t.CategoryId, t.AssignedToId));
        });
    }

    [Fact]
    public async Task Only_title_is_required_and_values_are_read_flexibly()
    {
        await using var host = new TaskTestHost();

        var result = await host.Transfer.ImportAsync(Text(
            "title,STATUS,priority,dueDate,category\n" +
            "Bare minimum,,,,\n" +
            "Loose spelling,in progress,critical,2026-12-31,personal\n"), TaskFileFormat.Csv);

        Assert.Equal(2, result.Imported);
        var bare = await host.Db.Tasks.SingleAsync(t => t.Title == "Bare minimum");
        Assert.Equal((TaskItemStatus.Pending, TaskPriority.Medium, (DateTime?)null, (Guid?)null, host.Alice.Id, host.Alice.Id),
            (bare.Status, bare.Priority, bare.DueDate, bare.CategoryId, bare.AssignedToId, bare.CreatedById));
        var loose = await host.Db.Tasks.Include(t => t.Category).SingleAsync(t => t.Title == "Loose spelling");
        Assert.Equal((TaskItemStatus.InProgress, TaskPriority.Critical, "Personal"), (loose.Status, loose.Priority, loose.Category?.Name));
        Assert.Equal(new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc), loose.DueDate);
    }

    [Fact]
    public async Task Any_bad_row_rejects_the_whole_file_and_each_problem_is_reported_by_row()
    {
        await using var host = new TaskTestHost();

        var error = await ImportFailsAsync(host,
            "Title,Status,Priority,DueDate,Category\n" +
            "Fine,Pending,Low,,\n" +
            ",Started,Urgent,next week,Hobbies\n" +
            "Also fine,,,,\n" +
            "Numbers,1,2,,\n");

        Assert.Equal(["Row 3", "Row 5"], error.Errors.Keys.Order());
        Assert.Equal(
            [
                "Title is required.",
                "Status 'Started' is not one of: Pending, InProgress, Completed.",
                "Priority 'Urgent' is not one of: Low, Medium, High, Critical.",
                "DueDate 'next week' is not a date. Use a format like 2026-12-31 or 2026-12-31T17:00:00Z.",
                "Category 'Hobbies' does not exist.",
            ],
            error.Errors["Row 3"]);
        Assert.Equal(2, error.Errors["Row 5"].Length); // numeric enum values are not accepted
        Assert.Equal(0, await host.Db.Tasks.CountAsync());
        Assert.Empty(host.Notifications.Changes);
    }

    [Fact]
    public async Task Users_import_only_for_themselves()
    {
        await using var host = new TaskTestHost();

        var error = await ImportFailsAsync(host, "Title,AssignedTo\nMine,ALICE@test.local\nTheirs,bob@test.local\n");

        Assert.Equal(["Row 3"], error.Errors.Keys);
        Assert.Contains("Only admins can assign", error.Errors["Row 3"][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admins_assign_imported_tasks_by_email()
    {
        await using var host = new TaskTestHost();
        host.ActAsAdmin();

        await host.Transfer.ImportAsync(Text("Title,AssignedTo\nFor Bob,BOB@test.local\nFor me,\n"), TaskFileFormat.Csv);

        Assert.Equal(host.Bob.Id, (await host.Db.Tasks.SingleAsync(t => t.Title == "For Bob")).AssignedToId);
        Assert.Equal(host.Admin.Id, (await host.Db.Tasks.SingleAsync(t => t.Title == "For me")).AssignedToId);
        var change = host.Notifications.Last;
        Assert.Equal((TaskChangeKind.Imported, 2), (change.Kind, change.Count));
        Assert.Equal([host.Bob.Id, host.Admin.Id], change.AffectedUserIds);
    }

    [Fact]
    public async Task Admins_get_a_clear_error_for_unknown_emails()
    {
        await using var host = new TaskTestHost();
        host.ActAsAdmin();

        var error = await ImportFailsAsync(host, "Title,AssignedTo\nOrphan,nobody@test.local\n");

        Assert.Equal(["No user has the email 'nobody@test.local'."], error.Errors["Row 2"]);
    }

    [Theory]
    [InlineData("", "The file has no tasks in it.")]
    [InlineData("Title\n", "The file has no tasks in it.")]
    [InlineData("Name,Status\nSomething,Pending\n", "The first line must be a header with at least a Title column.")]
    [InlineData("Title\n\"unterminated\n", "This is not a valid CSV file. A quoted value starting on line 2 is never closed.")]
    public async Task Unusable_csv_files_are_rejected_with_a_file_error(string content, string message)
    {
        await using var host = new TaskTestHost();

        var error = await ImportFailsAsync(host, content);

        Assert.Equal([message], error.Errors[TaskTransferService.FileField]);
    }

    [Fact]
    public async Task Files_over_the_row_limit_are_rejected()
    {
        await using var host = new TaskTestHost();
        var csv = "Title\n" + string.Concat(Enumerable.Range(1, TaskTransferLimits.MaxImportRows + 1).Select(i => $"Task {i}\n"));

        var error = await ImportFailsAsync(host, csv);

        Assert.Contains("at most 1000 tasks", error.Errors[TaskTransferService.FileField][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Json_import_accepts_any_property_casing_and_labels_items()
    {
        await using var host = new TaskTestHost();

        var error = await ImportFailsAsync(host, """[ { "Title": "Good" }, { "title": "Bad", "priority": 3 } ]""", TaskFileFormat.Json);

        Assert.Equal(["Item 2"], error.Errors.Keys);
        Assert.Equal(["Priority '3' is not one of: Low, Medium, High, Critical."], error.Errors["Item 2"]);
    }

    [Theory]
    [InlineData("not json", "This is not a valid JSON file.")]
    [InlineData("""{ "title": "x" }""", "The JSON file must contain a list of tasks: [ { \"title\": … }, … ].")]
    [InlineData("[]", "The file has no tasks in it.")]
    public async Task Unusable_json_files_are_rejected(string content, string message)
    {
        await using var host = new TaskTestHost();

        var error = await ImportFailsAsync(host, content, TaskFileFormat.Json);

        Assert.Equal([message], error.Errors[TaskTransferService.FileField]);
    }

    [Fact]
    public async Task Titles_and_descriptions_respect_the_form_limits()
    {
        await using var host = new TaskTestHost();
        var csv = $"Title,Description\n{new string('t', 201)},{new string('d', 4001)}\n";

        var error = await ImportFailsAsync(host, csv);

        Assert.Equal(["Title is longer than 200 characters.", "Description is longer than 4000 characters."], error.Errors["Row 2"]);
    }

    [Fact]
    public async Task A_quoted_empty_csv_row_is_reported_not_skipped()
    {
        await using var host = new TaskTestHost();

        var error = await ImportFailsAsync(host, "Title\n\"\"\nValid\n");

        Assert.Equal(["Title is required."], error.Errors["Row 2"]);
        Assert.Equal(0, await host.Db.Tasks.CountAsync());
    }

    [Fact]
    public async Task Json_values_are_imported_exactly_as_written()
    {
        await using var host = new TaskTestHost();

        await host.Transfer.ImportAsync(Text("""[{ "title": "'=x" }]"""), TaskFileFormat.Json);

        Assert.Equal(1, await host.Db.Tasks.CountAsync(t => t.Title == "'=x"));
    }

    [Fact]
    public async Task Literal_apostrophe_titles_survive_a_csv_round_trip()
    {
        await using var host = new TaskTestHost();
        await host.CreateAsync("'=not a formula");

        var csv = await host.Transfer.ExportAsync(new TaskQuery(), TaskFileFormat.Csv);
        await host.Transfer.ImportAsync(new MemoryStream(csv.Content), TaskFileFormat.Csv);

        Assert.Equal(2, await host.Db.Tasks.CountAsync(t => t.Title == "'=not a formula"));
    }

    [Theory]
    [InlineData("""[{ "title": "A", "status": "_" }]""", "Status '_' is not one of: Pending, InProgress, Completed.")]
    [InlineData("""[{ "title": "A", "priority": "-" }]""", "Priority '-' is not one of: Low, Medium, High, Critical.")]
    public async Task Separator_only_enum_values_are_a_row_error_not_a_crash(string content, string message)
    {
        await using var host = new TaskTestHost();

        var error = await ImportFailsAsync(host, content, TaskFileFormat.Json);

        Assert.Equal([message], error.Errors["Item 1"]);
    }
}
