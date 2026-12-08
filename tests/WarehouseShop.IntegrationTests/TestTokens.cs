using System.Net.Http.Headers;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace WarehouseShop.IntegrationTests;

/// <summary>
/// Stands in for Keycloak in API tests: the API validates real signed JWTs (issuer, audience, lifetime,
/// signature), but the signing key and the OIDC configuration are local, so no network is needed.
/// </summary>
internal static class TestTokens
{
    public const string Issuer = "https://idp.tests.local/realms/warehouse-shop";
    public const string Audience = "warehouse-api";

    // A fresh key per test run: nothing to keep secret, nothing committed.
    private static readonly SymmetricSecurityKey Key = new(RandomNumberGenerator.GetBytes(32)) { KeyId = "test-key" };

    public static string Create(string subject, string audience = Audience, TimeSpan? lifetime = null)
    {
        DateTime now = DateTime.UtcNow;
        TimeSpan validFor = lifetime ?? TimeSpan.FromMinutes(5);
        DateTime notBefore = validFor < TimeSpan.Zero ? now + validFor - TimeSpan.FromMinutes(5) : now.AddSeconds(-5);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            IssuedAt = notBefore,
            NotBefore = notBefore,
            Expires = now + validFor,
            Claims = new Dictionary<string, object>
            {
                ["sub"] = subject,
                ["preferred_username"] = subject,
            },
            SigningCredentials = new SigningCredentials(Key, SecurityAlgorithms.HmacSha256),
        });
    }

    /// <summary>Points the API's JWT validation at the local test issuer and key.</summary>
    public static void UseTestTokens(this IWebHostBuilder builder)
    {
        builder.UseSetting("Auth:Authority", Issuer);
        builder.ConfigureServices(services =>
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
                configuration.SigningKeys.Add(Key);
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                // No clock skew so the expired-token test is exact.
                options.TokenValidationParameters.ClockSkew = TimeSpan.Zero;
            }));
    }

    public static HttpClient CreateClientAs<TEntryPoint>(this WebApplicationFactory<TEntryPoint> factory, string subject)
        where TEntryPoint : class
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Create(subject));
        return client;
    }
}
