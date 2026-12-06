using System.Net;
using System.Text.Json;

namespace TaskManager.Tests.TestSupport;

public static class ProblemAssertions
{
    /// <summary>Asserts the status and that the body is RFC 9457 problem details.</summary>
    public static async Task<JsonElement> AssertProblemAsync(this HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.ReadAsAsync<JsonElement>();
        Assert.Equal((int)expected, problem.GetProperty("status").GetInt32());
        return problem;
    }

    /// <summary>Field names in the "errors" object, lower-cased (MVC and the services differ in casing).</summary>
    public static IReadOnlyList<string> ErrorFields(this JsonElement problem) =>
        problem.TryGetProperty("errors", out var errors)
            ? errors.EnumerateObject().Select(p => p.Name.ToUpperInvariant()).ToList()
            : [];
}
