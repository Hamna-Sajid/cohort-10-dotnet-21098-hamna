using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using TaskManager.Api.Infrastructure;
using TaskManager.Application.Common.Exceptions;

namespace TaskManager.Tests.Api;

public class GlobalExceptionHandlerTests
{
    private static async Task<(int Status, JsonElement Body)> HandleAsync(Exception exception, string environmentName = "Production")
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddProblemDetails()
            .BuildServiceProvider();

        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Method = "GET";
        context.Request.Path = "/api/tasks/42";
        context.Response.Body = new MemoryStream();

        var handler = new GlobalExceptionHandler(
            services.GetRequiredService<IProblemDetailsService>(),
            new FakeHostEnvironment(environmentName),
            NullLogger<GlobalExceptionHandler>.Instance);

        var handled = await handler.TryHandleAsync(context, exception, CancellationToken.None);
        Assert.True(handled);

        context.Response.Body.Position = 0;
        var body = await JsonSerializer.DeserializeAsync<JsonElement>(context.Response.Body);
        return (context.Response.StatusCode, body);
    }

    public static TheoryData<Exception, int> StatusCases => new()
    {
        { new NotFoundException("Task", 42), StatusCodes.Status404NotFound },
        { new UnauthorizedException(), StatusCodes.Status401Unauthorized },
        { new ForbiddenException(), StatusCodes.Status403Forbidden },
        { new ConflictException("Duplicate"), StatusCodes.Status409Conflict },
        { new ValidationException("Title", "Required"), StatusCodes.Status400BadRequest },
        { new UnauthorizedAccessException(), StatusCodes.Status401Unauthorized },
        { new OperationCanceledException(), StatusCodes.Status499ClientClosedRequest },
        { new InvalidOperationException(), StatusCodes.Status500InternalServerError },
    };

    [Theory]
    // Exceptions are not serializable, so let the runner show these as one test.
    [MemberData(nameof(StatusCases), DisableDiscoveryEnumeration = true)]
    public async Task Maps_exception_type_to_status_code(Exception exception, int expectedStatus)
    {
        var (status, body) = await HandleAsync(exception);

        Assert.Equal(expectedStatus, status);
        Assert.Equal(expectedStatus, body.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task App_exception_message_is_returned_to_client()
    {
        var (_, body) = await HandleAsync(new NotFoundException("Task", 42));

        Assert.Equal("Task '42' was not found.", body.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Unexpected_exception_details_are_hidden_outside_development()
    {
        var (_, body) = await HandleAsync(new InvalidOperationException("connection string leaked here"));

        var detail = body.GetProperty("detail").GetString();
        Assert.DoesNotContain("leaked", detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unexpected_exception_details_are_shown_in_development()
    {
        var (_, body) = await HandleAsync(new InvalidOperationException("boom"), Environments.Development);

        Assert.Equal("boom", body.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Validation_errors_are_included_in_response()
    {
        var (status, body) = await HandleAsync(new ValidationException("Title", "Title is required."));

        Assert.Equal(StatusCodes.Status400BadRequest, status);
        var titleErrors = body.GetProperty("errors").GetProperty("Title");
        Assert.Equal("Title is required.", titleErrors[0].GetString());
    }

    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "TaskManager.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
