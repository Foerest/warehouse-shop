# WarehouseShop: Angular + BFF + .NET 10 API on Cosmos DB

Browse regional vehicle warehouses and buy vehicles. An **Angular 22** app behind a cookie-based
**Backend for Frontend**, signing in with **Keycloak** (OIDC); a **.NET 10** Clean Architecture API on
**Azure Cosmos DB** with continuation-token paging and `ETag` / `If-Match` optimistic concurrency.

> Built in 2021 from the .NET 5 + Angular 12 template, where the SPA held OAuth tokens itself; modernized in 2026.
> **[How authentication changed, and why →](docs/AUTH-EVOLUTION.md)** · [Modernization notes and ADRs](docs/MODERNIZATION.md)

![Warehouse page after a purchase](docs/images/warehouse-bought.png)

## Run it

```bash
docker compose up --build
```

Open **http://app.localhost:5080** and log in as `alice` or `bob` (local demo passwords are in
[`deploy/keycloak/warehouse-shop-realm.json`](deploy/keycloak/warehouse-shop-realm.json)). `*.localhost` names
resolve to your machine in browsers without any setup. The stack: Cosmos DB emulator, Keycloak, the API, and the
BFF serving the Angular app.

## System

```mermaid
flowchart LR
  U["Browser<br/>Angular 22 (no tokens)"] -->|"HttpOnly cookie + X-CSRF"| F["WarehouseShop.Bff<br/>OIDC client · session store · YARP"]
  F -->|"code + PKCE + PAR, refresh"| K["Keycloak"]
  F -->|"Bearer access token"| A["WarehouseShop.Api<br/>resource server"]
  A --> C[("Azure Cosmos DB<br/>partition key /id")]
  U -.->|"login page"| K
```

| | 2021 | 2026 |
|---|---|---|
| Who holds the tokens | Angular (`oidc-client`, browser storage) | The BFF, server-side. The browser only has an `HttpOnly`, `SameSite=Strict` session cookie |
| Identity provider | IdentityServer4 inside the app | Keycloak (any OIDC provider) |
| OAuth client | Public client in the browser | Confidential client: secret + PKCE + PAR |
| Token renewal | Hidden-iframe silent renew | Server-side refresh with rotation |

## API internals

```mermaid
flowchart LR
  C["HTTP Client"] --> API["WarehouseShop.Api<br/>Minimal APIs + GlobalExceptionHandler"]
  API --> APP["WarehouseShop.Application<br/>CQRS Handlers + Static Mappers"]
  APP --> DOM["WarehouseShop.Domain<br/>Warehouse Aggregate + Money/Geo + Events"]
  APP -.->|IWarehouseRepository / IDomainEventDispatcher| INFRA["WarehouseShop.Infrastructure"]
  INFRA -->|"Storage:Provider = InMemory"| MEM["InMemoryWarehouseRepository<br/>(Thread-Safe ETag + Cursor)"]
  INFRA -->|"Storage:Provider = Cosmos"| COS["CosmosWarehouseRepository<br/>(System.Text.Json, partition key /id)"]
```

1. **Load & Validate:** `BuyWarehouseVehiclesHandler` fetches `Warehouse` by `id` (each warehouse is its own logical partition) and calls `Warehouse.BuyVehicles`, validating licensed status and unsold inventory atomically.
2. **Optimistic Concurrency:** `IWarehouseRepository.ReplaceAsync` persists the updated document using `IfMatchEtag` — stale ETags immediately fail with `409 Conflict` (`ConcurrencyConflictException`).
3. **Domain Events After Commit:** `VehiclePurchasedDomainEvent`s are dequeued and dispatched **only after** `ReplaceAsync` succeeds.

## API Endpoints

| Method & Path | Auth | Description | Headers / Status Codes |
|---|---|---|---|
| `GET /api/v1/warehouses?pageSize=10&continuationToken=...` | public | Cursor-paginated warehouse summaries | `200 OK` (`ContinuationPage<WarehouseSummaryDto>`), `400` |
| `GET /api/v1/warehouses/{id}` | public | Warehouse details & vehicle inventory (buyers are never shown) | Sets `ETag` response header; `200`, `400`, `404` |
| `POST /api/v1/warehouses/{id}/purchases` | bearer token | Atomic multi-vehicle purchase; the buyer is the token's `sub` | Requires `If-Match` (or `expectedETag`); `200`, `400`, `401`, `404`, `409`, `422` |
| `GET /api/v1/purchases/me` | bearer token | The caller's purchases across warehouses | `200`, `401` |
| `GET /openapi/v1.json` | public | Generated OpenAPI 3 specification | `200 OK` |
| `GET /healthz` | public | Liveness/readiness health endpoint | `200 OK` |

### Quick `curl` walkthrough (API on its own, in-memory seeded mode)

```bash
# 1. List warehouses (cursor pagination)
curl -s "http://localhost:8080/api/v1/warehouses?pageSize=2"

# 2. Fetch a warehouse and note the ETag response header
curl -i "http://localhost:8080/api/v1/warehouses/wh-krk-01"

# 3. Buying needs an access token for audience "warehouse-api": without one it is 401
curl -i -X POST "http://localhost:8080/api/v1/warehouses/wh-krk-01/purchases" \
  -H "Content-Type: application/json" -H "If-Match: <ETag from step 2>" \
  -d '{"vehicleIds":[101]}'
```

In the full stack the browser never sends tokens: the BFF attaches the signed-in user's access token when it
forwards `/api` calls (see [Run it](#run-it)).

## Configuration: InMemory vs. Azure Cosmos DB

By default (`appsettings.json`), `Storage:Provider` is `"InMemory"` with 5 seeded regional warehouses so the API and test suite run immediately with zero external dependencies.

To switch to Azure Cosmos DB:

```bash
dotnet user-secrets --project src/WarehouseShop.Api set "Storage:Provider" "Cosmos"
dotnet user-secrets --project src/WarehouseShop.Api set "CosmosDb:EndpointUri" "https://<account>.documents.azure.com:443/"
dotnet user-secrets --project src/WarehouseShop.Api set "CosmosDb:AccountKey" "<your-cosmos-key>"
```

On startup the API creates the database and the container (partitioned on `/id`) and, with `Storage:SeedSampleData`, loads the sample warehouses into an empty container.

### Local Cosmos DB emulator

The Linux emulator only supports Gateway mode, so set `ConnectionMode` and `LimitToEndpoint`:

```bash
docker run -d --name cosmos -p 8081:8081 mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:vnext-preview

dotnet user-secrets --project src/WarehouseShop.Api set "Storage:Provider" "Cosmos"
dotnet user-secrets --project src/WarehouseShop.Api set "CosmosDb:EndpointUri" "http://localhost:8081"
dotnet user-secrets --project src/WarehouseShop.Api set "CosmosDb:AccountKey" "<emulator key from the Cosmos DB emulator docs>"
dotnet user-secrets --project src/WarehouseShop.Api set "CosmosDb:ConnectionMode" "Gateway"
dotnet user-secrets --project src/WarehouseShop.Api set "CosmosDb:LimitToEndpoint" "true"
```

`CosmosEmulatorTests` run the real `CosmosWarehouseRepository` and the API wired to Cosmos against the emulator. They run when `COSMOS_EMULATOR_ENDPOINT` and `COSMOS_EMULATOR_KEY` are set (CI always sets them, together with `COSMOS_TESTS_REQUIRED=true` so they can never be skipped there) and are skipped otherwise.

## Tests

```bash
# .NET: domain, API (incl. JWT validation), BFF security, Cosmos emulator tests (skipped without an emulator)
dotnet test --solution WarehouseShop.slnx -c Release

# Angular unit tests (Vitest)
cd src/WarehouseShop.Web && npm ci && npx ng test --watch=false

# End to end in a real browser against the running compose stack
cd e2e && npm ci && npx playwright install chromium && npx playwright test
```

Or run via Docker (no local .NET SDK required):

```bash
docker run --rm -v "${PWD}:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
  sh -c "dotnet build WarehouseShop.slnx -c Release && dotnet test --solution WarehouseShop.slnx --no-build -c Release"
```

Build and run the non-root container image:

```bash
docker build -t warehouse-shop:local .
docker run --rm -p 8080:8080 -e Auth__RequireHttpsMetadata=false warehouse-shop:local
```

## AI-Agentic Engineering & Guardrails

- [`AGENTS.md`](AGENTS.md) documents layer boundaries, Cosmos partition-key & pagination invariants, ETag concurrency rules, and verification commands.
- [`ArchitectureAndQualityInvariantTests.cs`](tests/WarehouseShop.UnitTests/ArchitectureAndQualityInvariantTests.cs) asserts zero external dependencies in `Domain`, pure `Application` dependencies, zero sync-over-async calls in `Infrastructure`, zero committed Cosmos keys, and removal of legacy `TodoItems` template namespaces.
- [`.github/workflows/ci.yml`](.github/workflows/ci.yml) enforces `Release` build (`TreatWarningsAsErrors` + `AnalysisLevel 10.0-recommended`), `xunit.v3` tests, NuGet CVE checks, and `docker build` on every PR.

## License

[MIT](LICENSE)
