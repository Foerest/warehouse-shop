using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using WarehouseShop.Bff.Auth;
using WarehouseShop.Bff.Endpoints;
using Yarp.ReverseProxy.Transforms;

// Backend for Frontend: the only server the Angular app talks to. It owns the login (OIDC code flow as a
// confidential client), keeps tokens server-side, gives the browser an HttpOnly cookie, and forwards /api
// calls to the Warehouse API with the user's access token.
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<BffOptions>()
    .Bind(builder.Configuration.GetSection(BffOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

// Server-side sessions. Swap AddDistributedMemoryCache for Redis when running more than one instance
// (and share Data Protection keys between instances).
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSingleton<ITicketStore, DistributedCacheTicketStore>();
builder.Services.AddSingleton<IPostConfigureOptions<CookieAuthenticationOptions>, ConfigureCookieSessionStore>();

builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient(nameof(UserAccessTokenProvider));
builder.Services.AddSingleton<UserAccessTokenProvider>();

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    .AddCookie(options =>
    {
        // __Host- prefix: browser enforces Secure, Path=/ and no Domain, so subdomains can't set or read it.
        options.Cookie.Name = "__Host-wh-session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Path = "/";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;

        // The SPA calls the BFF with fetch: answer with status codes, never redirects to a login page.
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    })
    .AddOpenIdConnect();

builder.Services.AddOptions<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme)
    .Configure<IOptions<BffOptions>>((oidc, bffOptions) =>
    {
        BffOptions bff = bffOptions.Value;
        oidc.Authority = bff.Authority;
        if (!string.IsNullOrWhiteSpace(bff.MetadataAddress))
        {
            oidc.MetadataAddress = bff.MetadataAddress;
        }

        oidc.RequireHttpsMetadata = bff.RequireHttpsMetadata;
        oidc.ClientId = bff.ClientId;
        oidc.ClientSecret = bff.ClientSecret;

        // Authorization code flow + PKCE as a confidential client. PAR (pushed authorization requests) is used
        // automatically when the IdP advertises it, so the authorization parameters never appear in the URL.
        oidc.ResponseType = "code";
        oidc.UsePkce = true;
        oidc.ResponseMode = "query";
        oidc.Scope.Clear();
        oidc.Scope.Add("openid");
        oidc.Scope.Add("profile");
        oidc.Scope.Add("email");

        // Tokens are kept in the server-side session (never sent to the browser) for API calls and logout.
        oidc.SaveTokens = true;
        oidc.MapInboundClaims = false;
        oidc.TokenValidationParameters.NameClaimType = "preferred_username";
        oidc.CorrelationCookie.SameSite = SameSiteMode.Lax;
        oidc.NonceCookie.SameSite = SameSiteMode.Lax;
    });

builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddTransforms(context =>
    {
        if (!string.Equals(context.Route.RouteId, "api", StringComparison.Ordinal))
        {
            return;
        }

        // The API gets a bearer token, never the browser's cookie or headers it should not trust.
        context.AddRequestHeaderRemove("Cookie");
        context.AddRequestHeaderRemove("Authorization");
        context.AddRequestHeaderRemove(CsrfHeaderMiddleware.HeaderName);
        context.AddRequestTransform(async transform =>
        {
            UserAccessTokenProvider tokens = transform.HttpContext.RequestServices.GetRequiredService<UserAccessTokenProvider>();
            string? accessToken = await tokens.GetAccessTokenAsync(transform.HttpContext, transform.HttpContext.RequestAborted).ConfigureAwait(false);
            if (accessToken is not null)
            {
                transform.ProxyRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            }
        });
    });

WebApplication app = builder.Build();

app.Use(async (context, next) =>
{
    IHeaderDictionary headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    if (!app.Environment.IsDevelopment())
    {
        // The Angular dev server needs inline scripts and a websocket, so CSP is only enforced for the built app.
        headers.ContentSecurityPolicy =
            "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
            "connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    }

    await next(context).ConfigureAwait(false);
});

app.UseMiddleware<CsrfHeaderMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapBffEndpoints();
app.MapHealthChecks("/healthz");
app.MapReverseProxy();

if (!app.Environment.IsDevelopment())
{
    // The built Angular app (copied into wwwroot by the Dockerfile), with client-side routing fallback.
    app.UseDefaultFiles();
    app.UseStaticFiles();
    app.MapFallbackToFile("index.html");
}

app.Run();

public partial class Program;
