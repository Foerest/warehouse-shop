using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

namespace WarehouseShop.Api.Auth;

public static class AuthenticationSetup
{
    /// <summary>OIDC subject claim: a stable, opaque user id issued by the identity provider.</summary>
    public const string SubjectClaim = "sub";

    public static IServiceCollection AddApiAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ApiAuthOptions>()
            .Bind(configuration.GetSection(ApiAuthOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<ApiAuthOptions>>((jwt, authOptions) =>
            {
                ApiAuthOptions auth = authOptions.Value;
                jwt.Authority = auth.Authority;
                jwt.Audience = auth.Audience;
                jwt.RequireHttpsMetadata = auth.RequireHttpsMetadata;
                if (!string.IsNullOrWhiteSpace(auth.MetadataAddress))
                {
                    jwt.MetadataAddress = auth.MetadataAddress;
                }

                // Keep claim names as issued ("sub", "preferred_username") instead of legacy WS-* URIs.
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters.NameClaimType = "preferred_username";
                jwt.TokenValidationParameters.ValidIssuer = auth.Authority;
            });

        services.AddAuthorization();
        return services;
    }

    public static string GetSubject(this ClaimsPrincipal user) =>
        user.FindFirstValue(SubjectClaim)
        ?? throw new InvalidOperationException("Authenticated user has no 'sub' claim.");
}
