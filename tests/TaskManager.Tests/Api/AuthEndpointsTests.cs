using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TaskManager.Application.Auth;
using TaskManager.Application.Users;
using TaskManager.Domain.Constants;
using TaskManager.Infrastructure.Identity;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Api;

[Collection(ApiTestGroup.Name)]
public sealed class AuthEndpointsTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateAnonymousClient();

    private static RegisterRequest NewRegistration(string password = ApiFactory.DefaultPassword) =>
        new("Nadia Khan", $"{Guid.NewGuid():N}@api.test", password);

    [Fact]
    public async Task Register_creates_a_user_and_returns_a_working_token()
    {
        var registration = NewRegistration();

        var response = await _client.PostJsonAsync("/api/auth/register", registration);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auth = await response.ReadAsAsync<AuthResponse>();
        Assert.Equal(registration.Email, auth.User.Email);
        Assert.Equal([Roles.User], auth.User.Roles);
        Assert.Equal(DateTimeKind.Utc, auth.ExpiresAt.Kind);

        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var meResponse = await _client.SendAsync(me);

        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        Assert.Equal(auth.User.Id, (await meResponse.ReadAsAsync<UserDto>()).Id);
    }

    [Fact]
    public async Task Register_with_an_existing_email_is_a_conflict()
    {
        var registration = NewRegistration();
        await _client.PostJsonAsync("/api/auth/register", registration);

        var response = await _client.PostJsonAsync("/api/auth/register", registration with { FullName = "Someone Else" });

        await response.AssertProblemAsync(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Register_with_a_weak_password_reports_the_password_field()
    {
        var response = await _client.PostJsonAsync("/api/auth/register", NewRegistration("alllowercase"));

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest);
        Assert.Contains("PASSWORD", problem.ErrorFields());
    }

    [Fact]
    public async Task Register_rejects_a_malformed_body_before_reaching_the_service()
    {
        var response = await _client.PostJsonAsync("/api/auth/register", new { fullName = "N", email = "not-an-email" });

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest);
        Assert.Contains("FULLNAME", problem.ErrorFields());
        Assert.Contains("EMAIL", problem.ErrorFields());
        Assert.Contains("PASSWORD", problem.ErrorFields());
    }

    [Fact]
    public async Task Login_succeeds_with_the_right_password()
    {
        var registration = NewRegistration();
        await _client.PostJsonAsync("/api/auth/register", registration);

        var response = await _client.PostJsonAsync("/api/auth/login", new LoginRequest(registration.Email, registration.Password));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(string.IsNullOrEmpty((await response.ReadAsAsync<AuthResponse>()).AccessToken));
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_get_the_same_401()
    {
        var registration = NewRegistration();
        await _client.PostJsonAsync("/api/auth/register", registration);

        var wrongPassword = await _client.PostJsonAsync("/api/auth/login", new LoginRequest(registration.Email, "Wr0ngPassword"));
        var unknownEmail = await _client.PostJsonAsync("/api/auth/login", new LoginRequest("nobody@api.test", "Wr0ngPassword"));

        var first = await wrongPassword.AssertProblemAsync(HttpStatusCode.Unauthorized);
        var second = await unknownEmail.AssertProblemAsync(HttpStatusCode.Unauthorized);
        Assert.Equal(first.GetProperty("detail").GetString(), second.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task The_default_admin_from_configuration_can_sign_in_as_admin()
    {
        var response = await _client.PostJsonAsync("/api/auth/login", new LoginRequest(ApiFactory.AdminEmail, ApiFactory.AdminPassword));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([Roles.Admin], (await response.ReadAsAsync<AuthResponse>()).User.Roles);
    }

    [Fact]
    public async Task Me_requires_a_token()
    {
        var response = await _client.GetAsync(new Uri("/api/auth/me", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<HttpStatusCode> MeStatusAsync(string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (await _client.SendAsync(request)).StatusCode;
    }

    [Fact]
    public async Task Me_rejects_a_token_that_is_not_a_jwt()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync("not-a-jwt"));
    }

    [Fact]
    public async Task Me_rejects_an_otherwise_valid_token_signed_with_another_key()
    {
        var (_, user) = await factory.CreateUserClientAsync();
        var jwt = factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var otherKey = new JwtOptions
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            SigningKey = "a-different-signing-key-of-at-least-32-chars",
            AccessTokenMinutes = jwt.AccessTokenMinutes,
        };
        var forged = new JwtTokenService(Options.Create(otherKey), TimeProvider.System).CreateAccessToken(user, [Roles.User]).Token;

        // Same user, claims and lifetime: only the signature differs, so that is what gets rejected.
        Assert.Equal(HttpStatusCode.OK, await MeStatusAsync(factory.CreateToken(user, Roles.User)));
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(forged));
    }

    [Fact]
    public async Task Health_check_is_public()
    {
        var response = await _client.GetAsync(new Uri("/health", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Errors_carry_a_trace_id_for_support()
    {
        var response = await _client.PostJsonAsync("/api/auth/login", new LoginRequest("nobody@api.test", "Wr0ngPassword"));

        var problem = await response.AssertProblemAsync(HttpStatusCode.Unauthorized);
        Assert.Equal(JsonValueKind.String, problem.GetProperty("traceId").ValueKind);
    }
}

/// <summary>Own host with a tiny limit, so the shared host's limiter is not affected.</summary>
public sealed class ThrottledApiFactory : ApiFactory
{
    protected override int AuthPermitLimit => 2;
}

[Collection(ApiTestGroup.Name)]
public sealed class AuthRateLimitTests : IDisposable
{
    private readonly ThrottledApiFactory _factory = new();

    [Fact]
    public async Task Login_is_throttled_after_the_configured_number_of_attempts()
    {
        var client = _factory.CreateAnonymousClient();
        var attempt = new LoginRequest("nobody@api.test", "Wr0ngPassword");

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            statuses.Add((await client.PostJsonAsync("/api/auth/login", attempt)).StatusCode);
        }

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests], statuses);
    }

    [Fact]
    public async Task Other_endpoints_are_not_throttled()
    {
        var client = _factory.CreateAnonymousClient();

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/health", UriKind.Relative))).StatusCode);
        }
    }

    public void Dispose() => _factory.Dispose();
}
