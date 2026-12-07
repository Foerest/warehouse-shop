# WarehouseShop — .NET 10 Clean Architecture & Cosmos DB API

A **.NET 10** Clean Architecture & Domain-Driven Design REST API for managing regional vehicle warehouses and inventory purchases, featuring Azure Cosmos DB continuation-token pagination, `ETag` / `If-Match` optimistic concurrency, post-persistence domain event dispatching, custom `System.Text.Json` `CosmosSerializer`, RFC 7807 `ProblemDetails`, OpenAPI, and deterministic AI-agent guardrails.

> Originally scaffolded in 2021 from a `.NET 5` + Angular 12 Clean Architecture template; modernized in 2026 to `.NET 10` — see [`docs/MODERNIZATION.md`](docs/MODERNIZATION.md).

## Architecture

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

| Method & Path | Description | Headers / Status Codes |
|---|---|---|
| `GET /api/v1/warehouses?pageSize=10&continuationToken=...` | Cursor-paginated warehouse summaries | `200 OK` (`ContinuationPage<WarehouseSummaryDto>`), `400` |
| `GET /api/v1/warehouses/{id}` | Warehouse details & vehicle inventory | Sets `ETag` response header; `200`, `400`, `404` |
| `POST /api/v1/warehouses/{id}/purchases` | Atomic multi-vehicle purchase | Requires `If-Match` (or `expectedETag`); `200`, `400`, `404`, `409`, `422` |
| `GET /openapi/v1.json` | Generated OpenAPI 3 specification | `200 OK` |
| `GET /healthz` | Liveness/readiness health endpoint | `200 OK` |

### Quick `curl` Walkthrough (InMemory Seeded Mode)

```bash
# 1. List warehouses (cursor pagination)
curl -s "http://localhost:8080/api/v1/warehouses?pageSize=2"

# 2. Fetch a warehouse and inspect the ETag response header
curl -i "http://localhost:8080/api/v1/warehouses/wh-krk-01"

# 3. Purchase licensed vehicle 101 using If-Match optimistic concurrency
curl -i -X POST "http://localhost:8080/api/v1/warehouses/wh-krk-01/purchases" \
  -H "Content-Type: application/json" \
  -H 'If-Match: "\"etag-1\""' \
  -d '{"vehicleIds":[101]}'
```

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

## Quick Start

```bash
dotnet restore WarehouseShop.slnx
dotnet build WarehouseShop.slnx --no-restore -c Release
dotnet test --solution WarehouseShop.slnx --no-build -c Release
```

Or run via Docker (no local .NET SDK required):

```bash
docker run --rm -v "${PWD}:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
  sh -c "dotnet build WarehouseShop.slnx -c Release && dotnet test --solution WarehouseShop.slnx --no-build -c Release"
```

Build and run the non-root container image:

```bash
docker build -t warehouse-shop:local .
docker run --rm -p 8080:8080 warehouse-shop:local
```

## AI-Agentic Engineering & Guardrails

- [`AGENTS.md`](AGENTS.md) documents layer boundaries, Cosmos partition-key & pagination invariants, ETag concurrency rules, and verification commands.
- [`ArchitectureAndQualityInvariantTests.cs`](tests/WarehouseShop.UnitTests/ArchitectureAndQualityInvariantTests.cs) asserts zero external dependencies in `Domain`, pure `Application` dependencies, zero sync-over-async calls in `Infrastructure`, zero committed Cosmos keys, and removal of legacy `TodoItems` template namespaces.
- [`.github/workflows/ci.yml`](.github/workflows/ci.yml) enforces `Release` build (`TreatWarningsAsErrors` + `AnalysisLevel 10.0-recommended`), `xunit.v3` tests, NuGet CVE checks, and `docker build` on every PR.

## License

[MIT](LICENSE)
