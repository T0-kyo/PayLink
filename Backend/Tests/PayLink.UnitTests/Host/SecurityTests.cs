using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Security;
using PayLink.Host.Configuration;
using PayLink.Host.Security;
using PayLink.UnitTests.Support;

namespace PayLink.UnitTests.Host;

public sealed class SecurityTests
{
    [Fact]
    public void JwtTokenIssuer_EmitsExpectedRawClaimsAndExpiry()
    {
        var now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        var settings = new JwtSettings
        {
            Issuer = "PayLink",
            Audience = "PayLink.Api",
            SigningKey = "unit-test-signing-key-at-least-32-characters-long",
            ExpiryMinutes = 60
        };
        var issuer = new JwtTokenIssuer(Options.Create(settings), new FixedClock(now));
        var accountId = Guid.NewGuid();
        var walletId = Guid.NewGuid();

        var token = issuer.Issue(accountId, PayLinkRoles.Agent, walletId);

        Assert.False(string.IsNullOrWhiteSpace(token.Value));
        Assert.Equal(now.UtcDateTime.AddMinutes(60), token.ExpiresAtUtc);

        var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
        var parsed = handler.ReadJwtToken(token.Value);
        Assert.Equal(settings.Issuer, parsed.Issuer);
        Assert.Contains(settings.Audience, parsed.Audiences);
        Assert.Equal(accountId.ToString("D"), parsed.Claims.Single(c => c.Type == PayLinkClaims.AccountId).Value);
        Assert.Equal(PayLinkRoles.Agent, parsed.Claims.Single(c => c.Type == PayLinkClaims.Role).Value);
        Assert.Equal(walletId.ToString("D"), parsed.Claims.Single(c => c.Type == PayLinkClaims.WalletId).Value);
    }

    [Fact]
    public void HttpCurrentUser_WhenAuthenticated_ReadsClaims()
    {
        var accountId = Guid.NewGuid();
        var walletId = Guid.NewGuid();
        var identity = new ClaimsIdentity(
        [
            new Claim(PayLinkClaims.AccountId, accountId.ToString("D")),
            new Claim(PayLinkClaims.WalletId, walletId.ToString("D")),
            new Claim(PayLinkClaims.Role, PayLinkRoles.Support)
        ], "Bearer");

        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };

        var current = new HttpCurrentUser(accessor);
        Assert.True(current.IsAuthenticated);
        Assert.Equal(accountId, current.AccountId);
        Assert.Equal(walletId, current.WalletId);
        Assert.Equal(PayLinkRoles.Support, current.Role);
        Assert.True(current.IsInRole(PayLinkRoles.Support));
        Assert.False(current.IsInRole(PayLinkRoles.Admin));
    }

    [Fact]
    public void HttpCurrentUser_OutsideHttpRequest_ReportsUnauthenticated()
    {
        var current = new HttpCurrentUser(new HttpContextAccessor());
        Assert.False(current.IsAuthenticated);
        Assert.Null(current.AccountId);
        Assert.Null(current.WalletId);
        Assert.Null(current.Role);
        Assert.False(current.IsInRole(PayLinkRoles.Admin));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
