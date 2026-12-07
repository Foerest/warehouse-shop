namespace WarehouseShop.Bff.Auth;

/// <summary>
/// CSRF protection for cookie-authenticated endpoints: every <c>/api</c> and <c>/bff</c> call must send
/// <c>X-CSRF: 1</c>. A page on another site cannot add a custom header to a request without a CORS preflight,
/// and the BFF never approves one, so it cannot make the browser call these endpoints with the user's cookie.
/// (The <c>SameSite=Strict</c> session cookie is a second, independent layer.)
/// Login and logout are top-level navigations and cannot carry headers; logout is protected by the session id.
/// </summary>
internal sealed class CsrfHeaderMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-CSRF";

    private static readonly PathString[] ExemptPaths = ["/bff/login", "/bff/logout"];

    public async Task InvokeAsync(HttpContext context)
    {
        PathString path = context.Request.Path;
        bool isProtected = path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
            || (path.StartsWithSegments("/bff", StringComparison.OrdinalIgnoreCase)
                && !Array.Exists(ExemptPaths, exempt => path.Equals(exempt, StringComparison.OrdinalIgnoreCase)));

        if (isProtected && !string.Equals(context.Request.Headers[HeaderName], "1", StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Missing anti-forgery header.",
                    detail: $"Requests to {path.Value} must include the '{HeaderName}: 1' header.")
                .ExecuteAsync(context)
                .ConfigureAwait(false);
            return;
        }

        await next(context).ConfigureAwait(false);
    }
}
