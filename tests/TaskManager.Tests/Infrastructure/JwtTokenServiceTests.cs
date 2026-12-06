using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TaskManager.Domain.Constants;
using TaskManager.Domain.Entities;
using TaskManager.Infrastructure.Identity;
using TaskManager.Tests.TestSupport;

namespace TaskManager.Tests.Infrastructure;

public class JwtTokenServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly ApplicationUser User = new()
    {
        Id = Guid.Parse("11111111-2222-3333-4444-555555555555"),
        Email = "sara@example.com",
        FullName = "Sara Khan",
    };

    private static JwtTokenService CreateService() =>
        new(Options.Create(IdentityTestHost.Jwt), new MutableTimeProvider(Now));

    [Fact]
    public void Token_contains_user_identity_and_roles()
    {
        var token = CreateService().CreateAccessToken(User, [Roles.Admin]);

        var jwt = new JsonWebToken(token.Token);
        Assert.Equal(User.Id.ToString(), jwt.Subject);
        Assert.Equal("sara@example.com", jwt.GetClaim(JwtRegisteredClaimNames.Email).Value);
        Assert.Equal("Sara Khan", jwt.GetClaim(JwtTokenService.NameClaim).Value);
        Assert.Equal([Roles.Admin], jwt.Claims.Where(c => c.Type == JwtTokenService.RoleClaim).Select(c => c.Value));
        Assert.Equal(IdentityTestHost.Jwt.Issuer, jwt.Issuer);
        Assert.Contains(IdentityTestHost.Jwt.Audience, jwt.Audiences);
    }

    [Fact]
    public void Token_expires_after_configured_minutes()
    {
        var token = CreateService().CreateAccessToken(User, [Roles.User]);

        var expected = Now.UtcDateTime.AddMinutes(IdentityTestHost.Jwt.AccessTokenMinutes);
        Assert.Equal(expected, token.ExpiresAt);
        Assert.Equal(expected, new JsonWebToken(token.Token).ValidTo);
    }

    [Fact]
    public async Task Token_signature_validates_with_configured_key()
    {
        var token = CreateService().CreateAccessToken(User, [Roles.User]);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token.Token, new TokenValidationParameters
        {
            ValidIssuer = IdentityTestHost.Jwt.Issuer,
            ValidAudience = IdentityTestHost.Jwt.Audience,
            IssuerSigningKey = JwtTokenService.CreateSigningKey(IdentityTestHost.Jwt.SigningKey),
            ValidateLifetime = false,
        });

        Assert.True(result.IsValid, result.Exception?.Message);
    }

    [Fact]
    public async Task Token_signed_with_other_key_is_rejected()
    {
        var token = CreateService().CreateAccessToken(User, [Roles.User]);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token.Token, new TokenValidationParameters
        {
            ValidIssuer = IdentityTestHost.Jwt.Issuer,
            ValidAudience = IdentityTestHost.Jwt.Audience,
            IssuerSigningKey = JwtTokenService.CreateSigningKey("a-completely-different-key-of-32-chars!!"),
            ValidateLifetime = false,
        });

        Assert.False(result.IsValid);
    }
}
