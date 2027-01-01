using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TaskManager.Application.Tasks;
using TaskManager.Application.Tasks.Transfer;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Api;

[Collection(ApiTestGroup.Name)]
public sealed class TransferEndpointsTests(ApiFactory factory)
{
    private static Uri Url(string path) => new(path, UriKind.Relative);

    private static MultipartFormDataContent FileForm(string fileName, string content)
    {
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        return new MultipartFormDataContent { { file, "file", fileName } };
    }

    [Fact]
    public async Task Csv_export_downloads_only_the_callers_tasks()
    {
        var (client, _) = await factory.CreateUserClientAsync();
        var (other, _) = await factory.CreateUserClientAsync();
        await client.PostJsonAsync("/api/tasks", new CreateTaskRequest("Exported task", null));
        await other.PostJsonAsync("/api/tasks", new CreateTaskRequest("Someone else's", null));

        var response = await client.GetAsync(Url("/api/tasks/export"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Matches(@"^tasks-\d{4}-\d{2}-\d{2}\.csv$", response.Content.Headers.ContentDisposition?.FileName);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Exported task", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Someone else's", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Json_export_takes_the_list_filters()
    {
        var (client, _) = await factory.CreateUserClientAsync();
        await client.PostJsonAsync("/api/tasks", new CreateTaskRequest("Keep", null));
        await client.PostJsonAsync("/api/tasks", new CreateTaskRequest("Skip", null));

        var response = await client.GetAsync(Url("/api/tasks/export?format=json&search=Keep"));

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(["Keep"], json.RootElement.EnumerateArray().Select(e => e.GetProperty("title").GetString()));
    }

    [Fact]
    public async Task Unknown_export_formats_are_rejected()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var response = await client.GetAsync(Url("/api/tasks/export?format=xlsx"));

        await response.AssertProblemAsync(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Importing_a_csv_creates_the_tasks()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var response = await client.PostAsync(Url("/api/tasks/import"), FileForm("tasks.csv", "Title,Priority\nFrom file,High\nAnother,Low\n"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new ImportResult(2), await response.ReadAsAsync<ImportResult>());
        var list = await (await client.GetAsync(Url("/api/tasks?search=From file"))).ReadAsAsync<JsonElement>();
        Assert.Equal(1, list.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task Import_errors_come_back_per_row_as_problem_details()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var response = await client.PostAsync(Url("/api/tasks/import"), FileForm("tasks.csv", "Title,Status\nOk,Pending\n,Nope\n"));

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest);
        var row = problem.GetProperty("errors").GetProperty("Row 3");
        Assert.Equal(2, row.GetArrayLength());
    }

    [Theory]
    [InlineData("tasks.xlsx", "Only .csv and .json files can be imported.")]
    [InlineData("tasks.csv", "Choose a .csv or .json file to import.")]
    public async Task Import_checks_the_file_itself(string fileName, string message)
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var response = await client.PostAsync(Url("/api/tasks/import"), FileForm(fileName, fileName.EndsWith(".csv", StringComparison.Ordinal) ? "" : "Title\nx\n"));

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal(message, problem.GetProperty("errors").GetProperty("file")[0].GetString());
    }

    [Fact]
    public async Task Import_without_a_file_is_a_validation_problem()
    {
        var (client, _) = await factory.CreateUserClientAsync();

        var response = await client.PostAsync(Url("/api/tasks/import"), new MultipartFormDataContent { { new StringContent("x"), "other" } });

        await response.AssertProblemAsync(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Export_and_import_require_sign_in()
    {
        var anonymous = factory.CreateAnonymousClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Url("/api/tasks/export"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(Url("/api/tasks/import"), FileForm("t.csv", "Title\nx\n"))).StatusCode);
    }
}
