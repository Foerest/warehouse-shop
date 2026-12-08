using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace WarehouseShop.Bff.Endpoints;

/// <summary>What the Angular app may know about the user. No tokens: those never leave the server.</summary>
public sealed record BffUser(string Subject, string UserName, string? DisplayName, string? Email, string LogoutUrl);

internal static class BffEndpoints
{
    public static void MapBffEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder bff = app.MapGroup("/bff").WithTags("BFF");

        // Top-level navigation from the SPA: starts the OIDC code flow (PKCE, PAR when the IdP offers it).
        bff.MapGet("/login", (string? returnUrl) =>
            Results.Challenge(
                new AuthenticationProperties { RedirectUri = IsLocalUrl(returnUrl) ? returnUrl : "/" },
                [OpenIdConnectDefaults.AuthenticationScheme]));

        bff.MapGet("/user", (ClaimsPrincipal user) =>
        {
            if (user.Identity?.IsAuthenticated != true)
            {
                return Results.Unauthorized();
            }

            string sid = user.FindFirstValue("sid") ?? string.Empty;
            return Results.Ok(new BffUser(
                Subject: user.FindFirstValue("sub") ?? string.Empty,
                UserName: user.Identity.Name ?? string.Empty,
                DisplayName: user.FindFirstValue("name"),
                Email: user.FindFirstValue("email"),
                LogoutUrl: $"/bff/logout?sid={Uri.EscapeDataString(sid)}"));
        });

        // Top-level navigation, so it cannot carry the CSRF header. Requiring the session id instead means a
        // cross-site page cannot log the user out: it does not know the sid.
        bff.MapGet("/logout", async (string? sid, HttpContext context) =>
        {
            AuthenticateResult session = await context.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);
            if (!session.Succeeded)
            {
                return Results.Redirect("/");
            }

            string? expected = session.Principal.FindFirstValue("sid");
            if (string.IsNullOrEmpty(expected) || !string.Equals(sid, expected, StringComparison.Ordinal))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid logout request.");
            }

            // Clears the BFF session and ends the Keycloak session (RP-initiated logout with id_token_hint).
            return Results.SignOut(
                new AuthenticationProperties { RedirectUri = "/" },
                [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]);
        });
    }

    /// <summary>Only same-site paths: prevents using the login endpoint as an open redirect.</summary>
    internal static bool IsLocalUrl(string? url) =>
        !string.IsNullOrEmpty(url)
        && url[0] == '/'
        && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'))
        && !url.Contains("://", StringComparison.Ordinal);
}
