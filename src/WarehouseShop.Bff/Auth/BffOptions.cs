using System.ComponentModel.DataAnnotations;

namespace WarehouseShop.Bff.Auth;

/// <summary>The BFF is a confidential OIDC client of the identity provider (Keycloak).</summary>
public sealed class BffOptions
{
    public const string SectionName = "Bff";

    /// <summary>Public issuer URL, as browsers reach it and as it appears in tokens.</summary>
    [Required]
    public string Authority { get; init; } = string.Empty;

    /// <summary>
    /// Discovery document URL for server-to-server calls when it differs from <see cref="Authority"/>
    /// (inside Docker: <c>http://keycloak:8180/...</c>).
    /// </summary>
    public string? MetadataAddress { get; init; }

    [Required]
    public string ClientId { get; init; } = string.Empty;

    /// <summary>Client secret. Supply via environment variable or user-secrets, never appsettings.</summary>
    [Required]
    public string ClientSecret { get; init; } = string.Empty;

    public bool RequireHttpsMetadata { get; init; } = true;

    /// <summary>Refresh the access token when it expires within this window.</summary>
    public TimeSpan RefreshBeforeExpiry { get; init; } = TimeSpan.FromSeconds(60);
}
