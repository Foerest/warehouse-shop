# Authentication, Then and Now: from Tokens in the Browser to a BFF

The same app, signed in two ways five years apart. The 2021 code is still in the git history (`master`, first
commit); the 2026 design is what runs today. This document explains what changed, why, and what it costs.

## 2021: the SPA holds the tokens

The original app came from the ASP.NET Core 5 + Angular 12 template with "Individual Accounts":

- **IdentityServer4 embedded in the app** (`Microsoft.AspNetCore.ApiAuthorization.IdentityServer`, client profile
  `IdentityServerSPA`), with users in SQL Server through ASP.NET Core Identity.
- **The Angular app was the OAuth client.** `oidc-client`'s `UserManager` loaded its settings from the server's
  `/_configuration/{clientId}` endpoint, signed in with a redirect or popup, and kept the tokens in browser storage.
- **JavaScript attached the token.** `authorize.interceptor.ts` read the access token and added
  `Authorization: Bearer …` to same-origin requests.
- **Renewal ran in a hidden iframe.** `automaticSilentRenew` called `signinSilent`, which loads the identity
  provider in an invisible iframe and relies on its session cookie.

```mermaid
sequenceDiagram
    autonumber
    participant B as Browser (Angular + oidc-client)
    participant S as ASP.NET Core app (+ IdentityServer4)
    B->>S: GET /_configuration/WarehouseShop.WebUI
    B->>S: /connect/authorize (redirect or popup), user signs in
    S-->>B: authorization code
    B->>S: /connect/token (public client, no secret)
    S-->>B: access token + id token, stored in the browser
    B->>S: GET /api/... with Authorization: Bearer <token from JS>
    Note over B,S: Renewal: hidden iframe to /connect/authorize?prompt=none
```

## What changed between 2021 and 2026

- **Silent renew stopped being reliable.** It needs the identity provider's cookie inside a cross-site iframe.
  Safari blocks third-party cookies by default (since 2020), and Firefox partitions them (Total Cookie
  Protection), so the iframe sees no session and renewal falls back to a redirect or fails.
- **IdentityServer4 reached end of support** in December 2022. Its successor, Duende IdentityServer, needs a
  commercial license for most companies, and .NET 8 removed the IdentityServer-based SPA templates.
- **Browsers are treated as hostile places to keep tokens.** The OAuth 2.0 Security Best Current Practice
  (RFC 9700, 2025) deprecates the implicit flow and requires PKCE. The IETF's "OAuth 2.0 for Browser-Based
  Applications" guidance describes the **Backend for Frontend** as the pattern that keeps tokens out of the
  browser altogether: an XSS bug can then misuse the session while the page is open, but cannot steal a token
  to replay from elsewhere.
- **Identity moved to dedicated providers** (Keycloak, Entra ID, Auth0, …) instead of an identity server
  embedded in each app.

## 2026: a Backend for Frontend

The Angular app talks to one server only: the BFF, on the same origin. The BFF is a confidential OIDC client of
Keycloak, keeps the tokens server-side, gives the browser an HttpOnly cookie, and forwards API calls with the
access token.

```mermaid
sequenceDiagram
    autonumber
    participant B as Browser (Angular)
    participant F as BFF (ASP.NET Core + YARP)
    participant K as Keycloak
    participant A as Warehouse API
    B->>F: GET /bff/login?returnUrl=/warehouses/wh-krk-01 (top-level navigation)
    F->>K: PAR: push the authorization request (client secret, PKCE challenge)
    F-->>B: 302 to Keycloak with only client_id + request_uri
    B->>K: user signs in
    K-->>B: 302 /signin-oidc?code=...
    B->>F: /signin-oidc?code=...
    F->>K: code + PKCE verifier + client secret
    K-->>F: access, refresh and id tokens (kept in the server-side session)
    F-->>B: Set-Cookie: __Host-wh-session (HttpOnly, Secure, SameSite=Strict), 302 back to the page
    B->>F: POST /api/v1/warehouses/{id}/purchases (cookie + X-CSRF: 1 + If-Match)
    F->>A: same request with Authorization: Bearer <access token>, without the cookie
    A-->>F: 200 receipt (buyer = token's sub)
    F-->>B: 200 receipt
    Note over F,K: Before expiry the BFF refreshes server-side (refresh tokens rotate: one refresh per session)
```

| Concern | 2021 | 2026 |
|---|---|---|
| Where tokens live | Browser storage, readable by any script on the page | Server-side session store, encrypted with Data Protection. The cookie only holds a key |
| What an XSS bug can take | The access token, usable from anywhere until it expires | Nothing reusable. It can only act through the BFF while the victim's page is open |
| OAuth client | Public client in the browser (no secret) | Confidential client on the server: secret + PKCE + PAR |
| Authorization request | Parameters in the browser URL | Pushed server-to-server (PAR). The browser only carries `client_id` and `request_uri` |
| Token renewal | Hidden iframe (needs third-party cookies) | `refresh_token` grant from the server, rotation on, serialized per session |
| CSRF | Not an issue (bearer header) | Needed now that a cookie authenticates: `SameSite=Strict` plus a required `X-CSRF: 1` header; logout bound to the session id |
| Logout | Clear browser state, end IdentityServer session | Clear the BFF session and end the Keycloak session (`id_token_hint`), sid-bound so cross-site links can't log users out |
| Identity provider | IdentityServer4 inside the app | Keycloak, standards-based OIDC, so it can be swapped for Entra ID or Auth0 by configuration |
| API | Trusted tokens from the in-app IdentityServer | Plain resource server: validates issuer, audience `warehouse-api`, lifetime, signature; buyer taken from `sub` |

## Where the code is

| Piece | Location |
|---|---|
| OIDC client, cookie, session store, CSP and other security headers | [`src/WarehouseShop.Bff/Program.cs`](../src/WarehouseShop.Bff/Program.cs), [`Auth/DistributedCacheTicketStore.cs`](../src/WarehouseShop.Bff/Auth/DistributedCacheTicketStore.cs) |
| Token refresh, once per session | [`Auth/UserAccessTokenProvider.cs`](../src/WarehouseShop.Bff/Auth/UserAccessTokenProvider.cs) |
| CSRF header check | [`Auth/CsrfHeaderMiddleware.cs`](../src/WarehouseShop.Bff/Auth/CsrfHeaderMiddleware.cs) |
| `/bff/login`, `/bff/user`, `/bff/logout` | [`Endpoints/BffEndpoints.cs`](../src/WarehouseShop.Bff/Endpoints/BffEndpoints.cs) |
| Angular side (no tokens) | [`core/auth.service.ts`](../src/WarehouseShop.Web/src/app/core/auth.service.ts), [`core/bff.interceptor.ts`](../src/WarehouseShop.Web/src/app/core/bff.interceptor.ts) |
| API as resource server | [`src/WarehouseShop.Api/Auth/AuthenticationSetup.cs`](../src/WarehouseShop.Api/Auth/AuthenticationSetup.cs) |
| Keycloak realm (clients, rotation, demo users) | [`deploy/keycloak/warehouse-shop-realm.json`](../deploy/keycloak/warehouse-shop-realm.json) |

The BFF is under 400 lines of ASP.NET Core and YARP code rather than a BFF library. Duende.BFF provides the same
pattern (plus back-channel logout and session management) but needs a commercial license for production use.

## How it is verified

- **BFF (21 tests)** run the real BFF against a real HTTP server standing in for the API and Keycloak's token
  endpoint: cookie attributes and size, CSRF rejection before anything reaches the API, PKCE in the login
  redirect, no secret or token in any browser-facing response, browser `Cookie`/`Authorization` headers stripped
  before the API, logout bound to the session id, a single refresh for five parallel requests, and a rejected
  refresh ending the session.
- **API** tests issue real signed JWTs: 401 without a token, for another audience or when expired; the buyer is
  the token's subject; purchases are visible only to their buyer; the public catalog doesn't reveal buyers.
- **End to end (Playwright, 6 tests)** against Docker Compose with real Keycloak: login and return to the same
  page; **no token in `document.cookie`, local or session storage, or any response the app receives**; the
  session cookie is `HttpOnly`, `Secure`, `SameSite=Strict`; a same-origin `fetch` without `X-CSRF` is refused;
  two users and an ETag conflict; logout ends both sessions; no CSP violations.

Two bugs were found this way during development: parallel requests each refreshed the token (ASP.NET caches the
session read per request, so waiting requests saw a stale ticket), and the CSP blocked the inline `onload` handler
Angular uses for critical-CSS inlining, which left the production build unstyled.

## Trade-offs

- **XSS is still serious.** A BFF removes token theft, not XSS: injected script can still call the API through
  the BFF while the page is open. The CSP (`script-src 'self'`) and Angular's template escaping remain the
  defence against that.
- **The BFF is stateful.** Sessions live in a cache: more than one instance needs a shared store (Redis),
  shared Data Protection keys, and sticky sessions or a distributed lock for refresh.
- **One more hop and one more service** to deploy, monitor and scale.
- **Same-site deployment.** The Angular app and the BFF must share an origin (here the BFF serves the built app),
  and cookie-based auth makes CSRF protection mandatory.

## Before production

HTTPS on a real domain (and `RequireHttpsMetadata` on), the client secret from a vault (or `private_key_jwt`),
Redis for sessions and Data Protection keys, back-channel logout from Keycloak, Keycloak in production mode with
its own database, and `AllowedHosts` set to the public host name.
