# AI Agent Instructions (`AGENTS.md`)

> **The repository teaches the agent.** Clean Architecture boundaries, Cosmos DB correctness rules, concurrency invariants, and verification commands live next to the code.

## Dependency Direction

```text
WarehouseShop.Domain          (zero NuGet deps: aggregates, value objects, domain events, exceptions)
WarehouseShop.Application     (ports, DTOs, handlers -> depends ONLY on Domain)
WarehouseShop.Infrastructure  (Cosmos DB + InMemory repositories, event dispatcher -> depends on Application)
WarehouseShop.Api             (Minimal APIs, OpenAPI, GlobalExceptionHandler -> composition root)
```

## Non-Negotiable Architecture & Data Invariants

1. **Cosmos document `id` and `partitionKey` must match container definition `"/partitionKey"` on every point read, upsert, and replace.**
   *Why:* Mismatched partition keys (like the 2021 `"/name"` vs `item.Id` bug) fail at runtime on Azure Cosmos DB. See `WarehouseDocument` and `CosmosWarehouseRepository`.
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

## Verification Contract

Every change must pass all checks with zero warnings (`TreatWarningsAsErrors` is enabled in `Directory.Build.props`):

```bash
dotnet restore WarehouseShop.slnx
dotnet build WarehouseShop.slnx --no-restore -c Release
dotnet test --solution WarehouseShop.slnx --no-build -c Release
dotnet list WarehouseShop.slnx package --vulnerable --include-transitive
docker build -t warehouse-shop:local .
```

On hosts without a local .NET 10 SDK, run inside the official SDK container:

```bash
docker run --rm -v "${PWD}:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
  sh -c "dotnet build WarehouseShop.slnx -c Release && dotnet test --solution WarehouseShop.slnx --no-build -c Release"
```
