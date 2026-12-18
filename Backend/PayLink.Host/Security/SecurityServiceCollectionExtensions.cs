using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using PayLink.Contracts.Security;
using PayLink.Host.Configuration;

namespace PayLink.Host.Security;

public static class SecurityServiceCollectionExtensions
{
    public static IServiceCollection AddPayLinkSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtSettings>()
            .Bind(configuration.GetSection(JwtSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddSingleton<ITokenIssuer, JwtTokenIssuer>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtSettings>>((options, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;

                // Preserve raw JWT claim names ("sub", "role", "wallet_id") as expected by PayLinkClaims.
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = PayLinkClaims.AccountId,
                    RoleClaimType = PayLinkClaims.Role
                };
            });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build())
            .AddPolicy(PayLinkPolicies.Authenticated, policy =>
                policy.RequireAuthenticatedUser())
            .AddPolicy(PayLinkPolicies.Staff, policy =>
                policy.RequireAuthenticatedUser()
                    .RequireRole(PayLinkRoles.Support, PayLinkRoles.Admin))
            .AddPolicy(PayLinkPolicies.AdminOnly, policy =>
                policy.RequireAuthenticatedUser()
                    .RequireRole(PayLinkRoles.Admin))
            .AddPolicy(PayLinkPolicies.AgentOnly, policy =>
                policy.RequireAuthenticatedUser()
                    .RequireRole(PayLinkRoles.Agent));

        return services;
    }
}
