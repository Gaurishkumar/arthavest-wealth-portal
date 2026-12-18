using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using WealthPortal.Domain.Common;
using WealthPortal.Infrastructure.Identity;

namespace WealthPortal.Api.Configuration;

public static class Policies
{
    public const string Customer = "CustomerOnly";
    public const string Officer = "OfficerOnly";
    public const string Agent = "AgentOnly";
    public const string Admin = "AdminOnly";
}

public static class AuthenticationSetup
{
    public static IServiceCollection AddPortalAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Configured through options so the same validated JwtOptions signs and verifies tokens.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
            {
                bearer.MapInboundClaims = false; // keep "sub" and "role" as they are in the token
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Value.Issuer,
                    ValidAudience = jwt.Value.Audience,
                    IssuerSigningKey = jwt.Value.CreateSecurityKey(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256], // refuses "none" and algorithm swaps
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "sub",
                    RoleClaimType = "role",
                };
                bearer.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var check = context.HttpContext.RequestServices.GetRequiredService<ActiveUserCheck>();
                        if (!Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var id) ||
                            !await check.IsActiveAsync(id, context.HttpContext.RequestAborted))
                            context.Fail("Account is not active.");
                    },
                };
            });

        services.AddAuthorizationBuilder()
            // Secure by default: an endpoint without any attribute still needs a signed-in user.
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(Policies.Customer, p => p.RequireRole(Roles.Customer))
            .AddPolicy(Policies.Officer, p => p.RequireRole(Roles.KycOfficer))
            .AddPolicy(Policies.Agent, p => p.RequireRole(Roles.SupportAgent))
            .AddPolicy(Policies.Admin, p => p.RequireRole(Roles.Admin));
        return services;
    }
}
