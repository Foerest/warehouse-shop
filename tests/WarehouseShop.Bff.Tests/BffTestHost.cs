using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace WarehouseShop.Bff.Tests;

/// <summary>
/// A real HTTP server standing in for both the Warehouse API (records every request YARP forwards) and
/// Keycloak's token endpoint (counts refreshes, can be told to reject them).
/// </summary>
internal sealed class FakeBackend : IAsyncDisposable
{
    private readonly WebApplication _app;
    private int _refreshCount;

    private FakeBackend(WebApplication app) => _app = app;

    public ConcurrentQueue<IReadOnlyDictionary<string, string>> ApiRequests { get; } = new();

    public ConcurrentQueue<string> RefreshTokensReceived { get; } = new();

    public int RefreshCount => Volatile.Read(ref _refreshCount);

    public bool RejectRefresh { get; set; }

    public Uri BaseAddress { get; private set; } = null!;

    public static async Task<FakeBackend> StartAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        WebApplication app = builder.Build();
        var backend = new FakeBackend(app);

        app.Map("/api/{**rest}", (HttpContext context) =>
        {
            backend.ApiRequests.Enqueue(context.Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase));
            return Results.Ok(new { path = context.Request.Path.Value });
        });

        app.MapPost("/token", async (HttpContext context) =>
        {
            IFormCollection form = await context.Request.ReadFormAsync();
            backend.RefreshTokensReceived.Enqueue(form["refresh_token"].ToString());
            int n = Interlocked.Increment(ref backend._refreshCount);
            await Task.Delay(150); // widen the window in which parallel requests would race
            return backend.RejectRefresh
                ? Results.BadRequest(new { error = "invalid_grant" })
                : Results.Json(new { access_token = $"access-refreshed-{n}", refresh_token = $"refresh-rotated-{n}", expires_in = 300 });
        });

        await app.StartAsync();
        backend.BaseAddress = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First());
        return backend;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}

/// <summary>
/// The real BFF (same Program, middleware and YARP config) with: the API cluster pointed at <see cref="FakeBackend"/>,
/// a static OIDC configuration (no network), and a test-only sign-in endpoint that creates a session with chosen tokens.
/// </summary>
internal sealed class BffFactory(FakeBackend backend) : WebApplicationFactory<Program>
{
    public const string IdpAuthorize = "https://idp.test/realms/warehouse-shop/protocol/openid-connect/auth";
    public const string IdpLogout = "https://idp.test/realms/warehouse-shop/protocol/openid-connect/logout";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing"); // no Angular dev-server route, production security headers
        builder.UseSetting("Bff:Authority", "https://idp.test/realms/warehouse-shop");
        builder.UseSetting("Bff:ClientId", "warehouse-bff");
        builder.UseSetting("Bff:ClientSecret", "test-client-secret");
        builder.UseSetting("ReverseProxy:Clusters:api:Destinations:warehouse-api:Address", backend.BaseAddress.ToString());

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, options =>
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(new OpenIdConnectConfiguration
                {
                    Issuer = "https://idp.test/realms/warehouse-shop",
                    AuthorizationEndpoint = IdpAuthorize,
                    TokenEndpoint = new Uri(backend.BaseAddress, "token").ToString(),
                    EndSessionEndpoint = IdpLogout,
                }));

            services.AddSingleton<IStartupFilter>(new TestSignInStartupFilter());
        });
    }

    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        // https so the browser-like client stores and sends the Secure __Host- cookie.
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = true,
    });

    /// <summary>Test-only: <c>GET /test/signin?expiresInSeconds=N</c> creates a session as the OIDC handler would.</summary>
    private sealed class TestSignInStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Map("/test/signin", branch => branch.Run(async context =>
            {
                int expiresIn = int.Parse(context.Request.Query["expiresInSeconds"].ToString() is { Length: > 0 } s ? s : "300", System.Globalization.CultureInfo.InvariantCulture);
                var identity = new ClaimsIdentity(
                    [new Claim("sub", "user-alice"), new Claim("sid", "session-123"), new Claim("preferred_username", "alice"), new Claim("name", "Alice Demo"), new Claim("email", "alice@warehouse-shop.test")],
                    "test",
                    "preferred_username",
                    "role");
                var properties = new AuthenticationProperties();
                properties.StoreTokens(
                [
                    new AuthenticationToken { Name = "access_token", Value = "access-original" },
                    new AuthenticationToken { Name = "refresh_token", Value = "refresh-original" },
                    new AuthenticationToken { Name = "id_token", Value = "id-token-original" },
                    new AuthenticationToken { Name = "expires_at", Value = DateTimeOffset.UtcNow.AddSeconds(expiresIn).ToString("o", System.Globalization.CultureInfo.InvariantCulture) },
                ]);
                await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), properties);
                context.Response.StatusCode = StatusCodes.Status204NoContent;
            }));
            next(app);
        };
    }
}
