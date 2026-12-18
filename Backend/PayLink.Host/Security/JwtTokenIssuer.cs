using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using PayLink.Contracts.Security;
using PayLink.Host.Configuration;

namespace PayLink.Host.Security;

internal sealed class JwtTokenIssuer(
    IOptions<JwtSettings> options,
    TimeProvider clock) : ITokenIssuer
{
    private readonly JwtSecurityTokenHandler _handler = new();

    public AccessToken Issue(Guid accountId, string role, Guid walletId)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var expiresAtUtc = now.AddMinutes(settings.ExpiryMinutes);

        var claims = new[]
        {
            new Claim(PayLinkClaims.AccountId, accountId.ToString("D")),
            new Claim(PayLinkClaims.Role, role),
            new Claim(PayLinkClaims.WalletId, walletId.ToString("D")),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7().ToString("D"))
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims: claims,
            notBefore: now,
            expires: expiresAtUtc,
            signingCredentials: credentials);

        return new AccessToken(_handler.WriteToken(token), expiresAtUtc);
    }
}
