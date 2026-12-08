using System.ComponentModel.DataAnnotations;

namespace WarehouseShop.Api.Auth;

/// <summary>
/// The API is a plain OAuth 2.0 resource server: it never sees cookies or passwords, only access tokens
/// issued by the identity provider (Keycloak) and forwarded by the BFF.
/// </summary>
public sealed class ApiAuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>Issuer of the access tokens, exactly as it appears in their <c>iss</c> claim.</summary>
    [Required]
    public string Authority { get; init; } = string.Empty;

    /// <summary>
    /// Where to fetch the OIDC discovery document and signing keys, when that differs from the public issuer
    /// URL (e.g. <c>http://keycloak:8180/...</c> inside Docker while tokens say <c>http://auth.localhost:8180/...</c>).
    /// </summary>
    public string? MetadataAddress { get; init; }

    /// <summary>Required <c>aud</c> value: tokens minted for other APIs are rejected.</summary>
    [Required]
    public string Audience { get; init; } = "warehouse-api";

    public bool RequireHttpsMetadata { get; init; } = true;
}
