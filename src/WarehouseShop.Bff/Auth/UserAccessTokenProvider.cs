using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace WarehouseShop.Bff.Auth;

/// <summary>
/// Returns the signed-in user's access token for calls to the API, refreshing it shortly before it expires.
/// Refreshes are serialized per session: Keycloak rotates refresh tokens (each is single-use), so two parallel
/// requests refreshing with the same token would make the second one fail and end the session.
/// </summary>
/// <remarks>
/// Parallel requests each read the session once at the start, and ASP.NET caches that read for the request.
/// Re-reading after waiting for the lock would return the same stale ticket and refresh again, so a refreshed
/// token is also kept briefly in <see cref="IMemoryCache"/> by session id, where waiting requests find it.
/// With several BFF instances, refreshes are only serialized per instance: use sticky sessions or a distributed
/// lock there.
/// </remarks>
internal sealed partial class UserAccessTokenProvider(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<OpenIdConnectOptions> oidcOptions,
    IOptions<BffOptions> bffOptions,
    IMemoryCache refreshedTokens,
    TimeProvider timeProvider,
    ILogger<UserAccessTokenProvider> logger)
{
    // A fixed set of lock stripes (by session key hash): bounded memory however many sessions there are,
    // and two sessions only share a lock by chance, which merely makes one wait a few milliseconds.
    private static readonly SemaphoreSlim[] RefreshLocks = [.. Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1))];

    public async Task<string?> GetAccessTokenAsync(HttpContext httpContext, CancellationToken cancellationToken)
    {
        AuthenticateResult session = await httpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);
        if (!session.Succeeded || session.Properties is null)
        {
            return null;
        }

        if (!NeedsRefresh(session.Properties))
        {
            return session.Properties.GetTokenValue("access_token");
        }

        string sessionKey = session.Principal.FindFirst("sid")?.Value ?? session.Principal.FindFirst("sub")?.Value ?? string.Empty;
        if (TryGetRecentlyRefreshed(sessionKey, out string? recent))
        {
            return recent;
        }

        SemaphoreSlim gate = RefreshLocks[(int)((uint)StringComparer.Ordinal.GetHashCode(sessionKey) % (uint)RefreshLocks.Length)];
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Another request may have refreshed while this one waited.
            if (TryGetRecentlyRefreshed(sessionKey, out recent))
            {
                return recent;
            }

            TokenResponse? refreshed = await RefreshAsync(session.Properties.GetTokenValue("refresh_token"), cancellationToken).ConfigureAwait(false);
            if (refreshed is null)
            {
                // Refresh token expired or revoked (e.g. logged out in Keycloak): end the BFF session too.
                await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);
                return null;
            }

            DateTimeOffset expiresAt = timeProvider.GetUtcNow().AddSeconds(refreshed.ExpiresIn);
            session.Properties.UpdateTokenValue("access_token", refreshed.AccessToken);
            if (refreshed.RefreshToken is not null)
            {
                session.Properties.UpdateTokenValue("refresh_token", refreshed.RefreshToken);
            }

            session.Properties.UpdateTokenValue("expires_at", expiresAt.ToString("o", CultureInfo.InvariantCulture));

            // With a session store this renews the server-side entry; the cookie keeps the same key.
            await httpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, session.Principal, session.Properties).ConfigureAwait(false);
            refreshedTokens.Set(CacheKey(sessionKey), new RecentToken(refreshed.AccessToken, expiresAt), expiresAt);
            return refreshed.AccessToken;
        }
        finally
        {
            gate.Release();
        }
    }

    private bool TryGetRecentlyRefreshed(string sessionKey, out string? accessToken)
    {
        if (refreshedTokens.TryGetValue(CacheKey(sessionKey), out RecentToken? recent)
            && recent is not null
            && !NeedsRefresh(recent.ExpiresAt, timeProvider.GetUtcNow(), bffOptions.Value.RefreshBeforeExpiry))
        {
            accessToken = recent.AccessToken;
            return true;
        }

        accessToken = null;
        return false;
    }

    private static string CacheKey(string sessionKey) => "bff-refreshed-token:" + sessionKey;

    private sealed record RecentToken(string AccessToken, DateTimeOffset ExpiresAt);

    internal static bool NeedsRefresh(DateTimeOffset expiresAt, DateTimeOffset now, TimeSpan window) => expiresAt - now <= window;

    private bool NeedsRefresh(AuthenticationProperties properties)
    {
        string? expiresAt = properties.GetTokenValue("expires_at");
        return expiresAt is null
            || !DateTimeOffset.TryParse(expiresAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset expires)
            || NeedsRefresh(expires, timeProvider.GetUtcNow(), bffOptions.Value.RefreshBeforeExpiry);
    }

    private async Task<TokenResponse?> RefreshAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(refreshToken))
        {
            return null;
        }

        OpenIdConnectOptions oidc = oidcOptions.Get(OpenIdConnectDefaults.AuthenticationScheme);
        OpenIdConnectConfiguration configuration = await oidc.ConfigurationManager!.GetConfigurationAsync(cancellationToken).ConfigureAwait(false);

        using var request = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = oidc.ClientId!,
            ["client_secret"] = oidc.ClientSecret!,
        });

        HttpClient client = httpClientFactory.CreateClient(nameof(UserAccessTokenProvider));
        using HttpResponseMessage response = await client.PostAsync(new Uri(configuration.TokenEndpoint), request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            LogRefreshFailed(logger, (int)response.StatusCode);
            return null;
        }

        await using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using JsonDocument json = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken).ConfigureAwait(false);
        JsonElement root = json.RootElement;
        return new TokenResponse(
            root.GetProperty("access_token").GetString()!,
            root.TryGetProperty("refresh_token", out JsonElement rt) ? rt.GetString() : null,
            root.GetProperty("expires_in").GetInt32());
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Access token refresh failed with HTTP {StatusCode}; signing the user out")]
    private static partial void LogRefreshFailed(ILogger logger, int statusCode);

    private sealed record TokenResponse(string AccessToken, string? RefreshToken, int ExpiresIn);
}
