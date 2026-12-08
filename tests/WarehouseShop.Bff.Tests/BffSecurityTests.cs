using System.Net;
using System.Net.Http.Json;
using WarehouseShop.Bff.Auth;
using WarehouseShop.Bff.Endpoints;

namespace WarehouseShop.Bff.Tests;

public sealed class BffSecurityTests : IAsyncLifetime
{
    private FakeBackend _backend = null!;
    private BffFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        _backend = await FakeBackend.StartAsync();
        _factory = new BffFactory(_backend);
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _backend.DisposeAsync();
    }

    // ---- CSRF --------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("/api/v1/warehouses")]
    [InlineData("/bff/user")]
    public async Task Calls_without_the_CSRF_header_are_rejected_and_never_reach_the_API(string path)
    {
        using HttpClient browser = _factory.CreateBrowser();
        await SignInAsync(browser);

        using HttpResponseMessage response = await browser.GetAsync(new Uri(path, UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_backend.ApiRequests);
    }

    // ---- Session cookie ----------------------------------------------------------------------------------

    [Fact]
    public async Task Session_cookie_is_host_only_HttpOnly_Secure_SameSite_Strict_and_holds_no_tokens()
    {
        using HttpClient browser = _factory.CreateBrowser();

        using HttpResponseMessage signIn = await browser.GetAsync(new Uri("/test/signin", UriKind.Relative), Ct);

        string cookie = Assert.Single(signIn.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-wh-session=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
        // Server-side session: the cookie is a small encrypted key, not an encrypted bag of tokens.
        Assert.True(cookie.Length < 600, $"Session cookie is {cookie.Length} chars; tokens should live server-side.");
    }

    // ---- /bff/user ---------------------------------------------------------------------------------------

    [Fact]
    public async Task User_endpoint_is_401_when_not_signed_in()
    {
        using HttpClient browser = _factory.CreateBrowser();

        using HttpResponseMessage response = await SendAsync(browser, "/bff/user");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task User_endpoint_returns_profile_and_logout_url_but_no_tokens()
    {
        using HttpClient browser = _factory.CreateBrowser();
        await SignInAsync(browser);

        using HttpResponseMessage response = await SendAsync(browser, "/bff/user");
        string json = await response.Content.ReadAsStringAsync(Ct);
        BffUser? user = await response.Content.ReadFromJsonAsync<BffUser>(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(("user-alice", "alice", "Alice Demo"), (user!.Subject, user.UserName, user.DisplayName));
        Assert.Equal("/bff/logout?sid=session-123", user.LogoutUrl);
        Assert.DoesNotContain("access-original", json, StringComparison.Ordinal);
        Assert.DoesNotContain("refresh-original", json, StringComparison.Ordinal);
        Assert.DoesNotContain("id-token-original", json, StringComparison.Ordinal);
    }

    // ---- Login -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Login_starts_the_authorization_code_flow_with_PKCE_and_no_secret_in_the_URL()
    {
        using HttpClient browser = _factory.CreateBrowser();

        using HttpResponseMessage response = await browser.GetAsync(new Uri("/bff/login?returnUrl=/warehouses/wh-krk-01", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        string location = response.Headers.Location!.ToString();
        Assert.StartsWith(BffFactory.IdpAuthorize, location, StringComparison.Ordinal);
        Assert.Contains("response_type=code", location, StringComparison.Ordinal);
        Assert.Contains("code_challenge_method=S256", location, StringComparison.Ordinal);
        Assert.Contains("client_id=warehouse-bff", location, StringComparison.Ordinal);
        Assert.DoesNotContain("test-client-secret", location, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/warehouses", true)]
    [InlineData("/", true)]
    [InlineData("//evil.example", false)]
    [InlineData("/\\evil.example", false)]
    [InlineData("https://evil.example", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Login_return_url_must_be_local(string? returnUrl, bool allowed) =>
        Assert.Equal(allowed, BffEndpoints.IsLocalUrl(returnUrl));

    // ---- Logout ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Logout_with_a_wrong_session_id_is_rejected_and_keeps_the_session()
    {
        using HttpClient browser = _factory.CreateBrowser();
        await SignInAsync(browser);

        using HttpResponseMessage logout = await browser.GetAsync(new Uri("/bff/logout?sid=guessed", UriKind.Relative), Ct);
        using HttpResponseMessage user = await SendAsync(browser, "/bff/user");

        Assert.Equal(HttpStatusCode.BadRequest, logout.StatusCode);
        Assert.Equal(HttpStatusCode.OK, user.StatusCode);
    }

    [Fact]
    public async Task Logout_with_the_session_id_ends_the_session_and_the_identity_provider_session()
    {
        using HttpClient browser = _factory.CreateBrowser();
        await SignInAsync(browser);

        using HttpResponseMessage logout = await browser.GetAsync(new Uri("/bff/logout?sid=session-123", UriKind.Relative), Ct);
        using HttpResponseMessage user = await SendAsync(browser, "/bff/user");

        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.StartsWith(BffFactory.IdpLogout, logout.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.Contains("id_token_hint=id-token-original", logout.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Unauthorized, user.StatusCode);
    }

    // ---- Proxy to the API --------------------------------------------------------------------------------

    [Fact]
    public async Task Anonymous_API_calls_are_forwarded_without_credentials_even_if_the_browser_sends_some()
    {
        using HttpClient browser = _factory.CreateBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/warehouses", UriKind.Relative));
        request.Headers.Add(CsrfHeaderMiddleware.HeaderName, "1");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer forged-by-the-browser");
        request.Headers.TryAddWithoutValidation("Cookie", "tracking=1");

        using HttpResponseMessage response = await browser.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        IReadOnlyDictionary<string, string> forwarded = Assert.Single(_backend.ApiRequests);
        Assert.False(forwarded.ContainsKey("Authorization"));
        Assert.False(forwarded.ContainsKey("Cookie"));
        Assert.False(forwarded.ContainsKey(CsrfHeaderMiddleware.HeaderName));
    }

    [Fact]
    public async Task Signed_in_API_calls_carry_the_access_token_and_never_the_session_cookie()
    {
        using HttpClient browser = _factory.CreateBrowser();
        await SignInAsync(browser);

        using HttpResponseMessage response = await SendAsync(browser, "/api/v1/purchases/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        IReadOnlyDictionary<string, string> forwarded = Assert.Single(_backend.ApiRequests);
        Assert.Equal("Bearer access-original", forwarded["Authorization"]);
        Assert.False(forwarded.ContainsKey("Cookie"));
        Assert.Equal(0, _backend.RefreshCount);
    }

    [Fact]
    public async Task An_expiring_token_is_refreshed_once_even_for_parallel_requests()
    {
        using HttpClient browser = _factory.CreateBrowser();
        await SignInAsync(browser, expiresInSeconds: 30); // inside the 60 s refresh window

        HttpResponseMessage[] responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => SendAsync(browser, "/api/v1/purchases/me")));
        using HttpResponseMessage later = await SendAsync(browser, "/api/v1/purchases/me");

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, _backend.RefreshCount);
        Assert.Equal("refresh-original", Assert.Single(_backend.RefreshTokensReceived));
        Assert.All(_backend.ApiRequests, r => Assert.Equal("Bearer access-refreshed-1", r["Authorization"]));
        foreach (HttpResponseMessage r in responses)
        {
            r.Dispose();
        }
    }

    [Fact]
    public async Task A_rejected_refresh_ends_the_session_instead_of_sending_an_expired_token()
    {
        _backend.RejectRefresh = true;
        using HttpClient browser = _factory.CreateBrowser();
        await SignInAsync(browser, expiresInSeconds: -10);

        using HttpResponseMessage apiCall = await SendAsync(browser, "/api/v1/purchases/me");
        using HttpResponseMessage user = await SendAsync(browser, "/bff/user");

        IReadOnlyDictionary<string, string> forwarded = Assert.Single(_backend.ApiRequests);
        Assert.False(forwarded.ContainsKey("Authorization"));
        Assert.Equal(HttpStatusCode.Unauthorized, user.StatusCode);
    }

    // ---- Security headers --------------------------------------------------------------------------------

    [Fact]
    public async Task Responses_carry_security_headers_including_CSP()
    {
        using HttpClient browser = _factory.CreateBrowser();

        using HttpResponseMessage response = await SendAsync(browser, "/bff/user");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
    }

    [Fact]
    public void Refresh_happens_within_the_window_before_expiry()
    {
        DateTimeOffset now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        TimeSpan window = TimeSpan.FromSeconds(60);

        Assert.False(UserAccessTokenProvider.NeedsRefresh(now.AddMinutes(5), now, window));
        Assert.True(UserAccessTokenProvider.NeedsRefresh(now.AddSeconds(59), now, window));
        Assert.True(UserAccessTokenProvider.NeedsRefresh(now.AddSeconds(-1), now, window));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task SignInAsync(HttpClient browser, int expiresInSeconds = 300)
    {
        using HttpResponseMessage response = await browser.GetAsync(new Uri($"/test/signin?expiresInSeconds={expiresInSeconds}", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient browser, string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Add(CsrfHeaderMiddleware.HeaderName, "1");
        return browser.SendAsync(request, Ct);
    }
}
