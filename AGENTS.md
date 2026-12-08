# AI Agent Instructions (`AGENTS.md`)

> **The repository teaches the agent.** Clean Architecture boundaries, Cosmos DB correctness rules, concurrency invariants, and verification commands live next to the code.

## Dependency Direction

```text
WarehouseShop.Domain          (zero NuGet deps: aggregates, value objects, domain events, exceptions)
WarehouseShop.Application     (ports, DTOs, handlers -> depends ONLY on Domain)
WarehouseShop.Infrastructure  (Cosmos DB + InMemory repositories, event dispatcher -> depends on Application)
WarehouseShop.Api             (Minimal APIs, OpenAPI, GlobalExceptionHandler, JWT validation -> composition root)
WarehouseShop.Bff             (OIDC client of Keycloak, cookie session, CSRF, YARP proxy to the Api; serves the Angular build)
WarehouseShop.Web             (Angular 22 app; talks only to the Bff on the same origin)
```

## Non-Negotiable Architecture & Data Invariants

1. **The container is partitioned on `/id` (`CosmosWarehouseRepository.PartitionKeyPath`); every point read, upsert and replace uses `new PartitionKey(id)`, and the API never exposes partition keys.**
   *Why:* The 2021 code partitioned on `"/name"` but read with the id, so every lookup missed. A warehouse is one small aggregate always accessed by id. If the existing container has another partition key, startup fails (the SDK throws) instead of running with broken reads.
8. **Cosmos code must be tested against the real emulator, not only the in-memory fake.**
   *Why:* The in-memory repository cannot reproduce partition keys, serializer output, ETags or query paging. `CosmosEmulatorTests` covers them; CI runs the emulator as a service with `COSMOS_TESTS_REQUIRED=true`, so the tests fail instead of skipping when it is missing.
2. **Use continuation-token cursor pagination — never EF Core `CountAsync`/`Skip`/`Take` on Cosmos `IQueryable`.**
   *Why:* Cosmos DB does not support EF Core async LINQ operators and deep `OFFSET/LIMIT` scans waste RUs. See `ContinuationPage<T>` and `CosmosWarehouseRepository.GetPageAsync`.
3. **Enforce ETag optimistic concurrency (`IfMatchEtag`) on every warehouse mutation.**
   *Why:* Blind read-modify-write overwrites concurrent vehicle purchases. `IWarehouseRepository.ReplaceAsync` must map stale ETags to `ConcurrencyConflictException` (HTTP `409 Conflict`).
4. **Dispatch domain events only after persistence succeeds.**
   *Why:* Publishing `VehiclePurchasedDomainEvent` before `ReplaceAsync` succeeds triggers side effects for rolled-back or conflicted mutations. See `BuyWarehouseVehiclesHandler`.
5. **No sync-over-async (`.GetAwaiter().GetResult()` / `.Result`) in DI or startup.**
   *Why:* Blocking async Cosmos initialization in `AddInfrastructure` risks thread-pool starvation and deadlocks. Use `CosmosSchemaInitializerHostedService`. Enforced by `ArchitectureAndQualityInvariantTests`.
6. **No `MediatR` or `AutoMapper`.**
   *Why:* Explicit `ICommandHandler<,>` / `IQueryHandler<,>` and static `WarehouseMapper` methods avoid reflection overhead and commercial licensing ambiguity. See `docs/MODERNIZATION.md`.
7. **Keep `Domain` and `Application` pure, keep `appsettings*.json` free of Cosmos account keys, and never reintroduce legacy `TodoItems` namespaces.**
   *Why:* Transport/persistence independence and secret safety. Enforced by `ArchitectureAndQualityInvariantTests`.

## Authentication Invariants (see docs/AUTH-EVOLUTION.md)

9. **No token ever reaches the browser.** The Angular app must not read, store or send access, refresh or id tokens, and must not set `Authorization` headers. The Bff keeps tokens in its server-side session and attaches them when proxying `/api`. `/bff/user` returns profile data only.
   *Why:* Tokens in browser storage can be stolen by any XSS and replayed elsewhere; that is the 2021 design this repo moved away from. Checked end to end by the Playwright test "tokens never reach the browser".
10. **Every cookie-authenticated `/api` and `/bff` call carries `X-CSRF: 1`; the session cookie stays `__Host-`, `HttpOnly`, `Secure`, `SameSite=Strict`.** Login and logout are top-level navigations; logout requires the session id.
    *Why:* With cookie auth, CSRF protection is mandatory. See `CsrfHeaderMiddleware` and `BffSecurityTests`.
11. **The API is a resource server only.** It validates issuer, audience `warehouse-api`, lifetime and signature, and takes the buyer from the token's `sub`, never from the request. The public catalog must not expose buyers.
12. **Token refresh happens at most once per session at a time.** Keycloak rotates refresh tokens. See `UserAccessTokenProvider` and its parallel-requests test.
13. **Keep the CSP strict** (`script-src 'self'`): fix the code, not the policy (e.g. Angular's `inlineCritical` is off because its inline `onload` handler is blocked). An E2E test fails on any CSP violation.

## Verification Contract

Every change must pass all checks with zero warnings (`TreatWarningsAsErrors` is enabled in `Directory.Build.props`):

```bash
dotnet restore WarehouseShop.slnx
dotnet build WarehouseShop.slnx --no-restore -c Release
dotnet test --solution WarehouseShop.slnx --no-build -c Release
dotnet list WarehouseShop.slnx package --vulnerable --include-transitive
docker build -t warehouse-shop:local .

# Angular (src/WarehouseShop.Web)
npm ci && npx ng test --watch=false && npx ng build --configuration production

# Full stack end to end (needs Docker); E2E_DOCKER=1 runs Playwright in a container on the compose network
docker compose up --build --detach --wait
docker run --rm --network warehouse-shop_default -e E2E_DOCKER=1 -v "${PWD}:/w" -w /w/e2e \
  mcr.microsoft.com/playwright:v1.65.2-noble sh -c "npm ci && npx playwright test"
```

On hosts without a local .NET 10 SDK, run inside the official SDK container:

```bash
docker run --rm -v "${PWD}:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
  sh -c "dotnet build WarehouseShop.slnx -c Release && dotnet test --solution WarehouseShop.slnx --no-build -c Release"
```
