using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;

namespace WarehouseShop.Bff.Auth;

/// <summary>
/// Server-side session store: the auth cookie carries only a random key, while the identity and the
/// access/refresh tokens stay on the server. Keeps the cookie small and lets the server revoke a session.
/// Backed by <see cref="IDistributedCache"/>: in-memory for one instance, Redis (or similar) when scaled out.
/// Entries are encrypted with Data Protection, so tokens are not readable by anyone with access to the cache.
/// </summary>
internal sealed class DistributedCacheTicketStore(IDistributedCache cache, IDataProtectionProvider dataProtection) : ITicketStore
{
    private const string KeyPrefix = "bff-session:";

    private readonly IDataProtector _protector = dataProtection.CreateProtector("WarehouseShop.Bff.SessionStore.v1");

    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        string key = Guid.NewGuid().ToString("N");
        await RenewAsync(key, ticket).ConfigureAwait(false);
        return key;
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        var options = new DistributedCacheEntryOptions();
        if (ticket.Properties.ExpiresUtc is { } expires)
        {
            options.AbsoluteExpiration = expires;
        }

        return cache.SetAsync(KeyPrefix + key, _protector.Protect(TicketSerializer.Default.Serialize(ticket)), options);
    }

    public async Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        byte[]? bytes = await cache.GetAsync(KeyPrefix + key).ConfigureAwait(false);
        return bytes is null ? null : TicketSerializer.Default.Deserialize(_protector.Unprotect(bytes));
    }

    public Task RemoveAsync(string key) => cache.RemoveAsync(KeyPrefix + key);
}

internal sealed class ConfigureCookieSessionStore(ITicketStore store) : Microsoft.Extensions.Options.IPostConfigureOptions<CookieAuthenticationOptions>
{
    public void PostConfigure(string? name, CookieAuthenticationOptions options) => options.SessionStore = store;
}
