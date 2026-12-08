# Modernization Audit & Architecture Decisions (2021 `.NET 5` → 2026 `.NET 10`)

This document captures the defects discovered in the original 2021 `warehouse-shop` template repository and the Architecture Decision Records (ADRs) behind the 2026 `.NET 10` rewrite.

---

## 1. Audit of the 2021 Codebase

| Area | Original 2021 Code | Bug / Architectural Issue | 2026 Resolution |
|---|---|---|---|
| **Cosmos partition key mismatch** | `Infrastructure/DependencyInjection.cs` created the container with partition key `"/name"`, while `CosmosDbService.cs` used `new PartitionKey(item.Id)` and `DBCollection` used `int Id` without `[JsonProperty("id")]` | Runtime partition-key and ID mismatches on Azure Cosmos DB point reads/writes | Standardized `WarehouseDocument` with lowercase `[JsonPropertyName("id")]` and `[JsonPropertyName("_etag")]`, and container path `"/id"` (see ADR-004) |
| **Broken Cosmos pagination** | `GetWarehousesWithPaginationQueryHandler` called EF Core's `PaginatedListAsync` (`CountAsync`/`Skip`/`Take`) on `container.GetItemLinqQueryable<T>()` | EF Core async LINQ extensions fail against the Cosmos LINQ provider | Replaced with native `FeedIterator<WarehouseDocument>` continuation-token cursor pagination (`ContinuationPage<T>`) |
| **Unfired domain events** | `Vehicle.Buy` queued `VehicleBoughtEvent`, but `DispatchEvents()` lived only inside EF Core `ApplicationDbContext.SaveChangesAsync()` | `BuyWarehouseVehiclesCommandHandler` wrote via `ICosmosDbService<Warehouse>` directly, so `BuyWarehouseVehiclesEventHandler` never executed | `Warehouse.BuyVehicles` enforces domain rules atomically and `BuyWarehouseVehiclesHandler` dispatches `VehiclePurchasedDomainEvent` strictly **after** `ReplaceAsync` succeeds |
| **Missing concurrency & domain guards** | `BuyWarehouseVehiclesCommandHandler` performed blind `GetItemAsync` → `UpdateItemAsync`; `Vehicle.Licensed` was never checked | Concurrent requests lost updates; unlicensed or already-sold vehicles could be bought repeatedly | Enforced `IfMatchEtag` optimistic concurrency (`409 Conflict`), atomic all-or-nothing aggregate checks (`422` unlicensed / `409` sold), and `Thread`-safe InMemory ETag parity |
| **Sync-over-async startup block** | `AddInfrastructure` called `InitializeCosmosClientInstanceAsync(...).GetAwaiter().GetResult()` inside DI registration | Thread-pool starvation / deadlock risk and failed startup without live Cosmos Emulator | Replaced with async `CosmosSchemaInitializerHostedService` (`IHostedService`) + zero-setup `InMemory` default |
| **Template leftovers & dead stack** | Untouched `"Hello, world!"` Angular 12 SPA, IdentityServer4/EF Core scaffolding, `TodoItems` namespaces, EOL `.NET 5`, zero tests, missing `README.md` | Unused frontend/auth boilerplate obscured the backend architecture and provided no verification | Removed unused SPA/IdentityServer template code; focused on a clean, tested `.NET 10` backend API with `AGENTS.md` and CI |

---

## 2. Architecture Decision Records (ADRs)

### ADR-001: Focus on Backend API and Retire the Unused Angular 12 & IdentityServer4 Template
- **Context:** The 2021 repository shipped the default template `"Hello, world!"` Angular 12 SPA, IdentityServer4 (now EOL), and SQL Server EF Core migrations that did not store warehouse inventory at all.
- **Decision:** Remove the unused Angular 12 SPA and IdentityServer4/EF Core boilerplate so the repository represents a focused, runnable `.NET 10` backend microservice.
- **Consequences:** Faster builds, zero dead client dependencies or EOL auth libraries, clean OpenAPI + `/healthz` surface, and zero-dependency `InMemory` local execution.

### ADR-002: Explicit CQRS Handlers & Compile-Time Mappers over MediatR and AutoMapper
- **Context:** The original template used MediatR, AutoMapper, and FluentValidation behaviors largely copied from boilerplate (`TodoItems` namespaces remained everywhere). Both MediatR and AutoMapper also adopted commercial licensing models for newer versions.
- **Decision:** Use explicit `ICommandHandler<TCommand, TResult>`, `IQueryHandler<TQuery, TResult>`, static `WarehouseMapper` conversions, and domain validation inside `Warehouse` / `Vehicle` / `GeoLocation` mapped by `IExceptionHandler` (`GlobalExceptionHandler`) to RFC 7807 `ProblemDetails`.
- **Consequences:** Zero reflection scanning, transparent call graphs for humans and AI coding agents, no commercial license ambiguity, and straightforward unit testing.

### ADR-003: Continuation-Token Pagination, ETag Concurrency & Custom `System.Text.Json` `CosmosSerializer`
- **Context:** `Microsoft.Azure.Cosmos` defaults to `Newtonsoft.Json` and requires explicit `PartitionKey` + `IfMatchEtag` discipline to prevent silent data corruption and RU waste.
- **Decision:** Implement `CosmosSystemTextJsonSerializer` (eliminating `Newtonsoft.Json` serialization mismatch), expose opaque `ContinuationToken` cursor pages (`ContinuationPage<T>`), and propagate `ETag` / `If-Match` through the HTTP API and both repository implementations (`CosmosWarehouseRepository` and `InMemoryWarehouseRepository`).
- **Consequences:** Consistent serialization and concurrency semantics across unit tests, HTTP integration tests, and real Azure Cosmos DB deployments.

### ADR-004: Partition on `/id` and Verify Cosmos Code Against the Emulator
- **Context:** A review of the first version found that the Cosmos repository had never run against Cosmos: the app defaults to the in-memory repository, every test used it, and the client was hard-coded to Direct mode, which the Linux emulator rejects. The container was partitioned on the warehouse name, so clients had to send `warehouseName` with every read and purchase, and renaming a warehouse would have meant moving the document. Sample data was only loaded in in-memory mode, and the cross-partition `ORDER BY` in paging was not supported by the emulator.
- **Decision:** Partition on `/id`; read, replace and upsert by id only; make `ConnectionMode` and `LimitToEndpoint` configurable; seed an empty container on startup; page without `ORDER BY` (continuation tokens are stable, and a cross-partition sort costs RUs on every page); add `CosmosEmulatorTests` and run the emulator in CI.
- **Consequences:** The public API needs only the warehouse id. The real repository, the startup initializer and the API's Cosmos wiring are covered by 7 emulator tests (31 tests in total). Warehouse list order is storage order rather than alphabetical.

### ADR-005: Bring the Angular App Back, Behind a Backend for Frontend (supersedes the auth part of ADR-001)
- **Context:** ADR-001 removed the template Angular app and IdentityServer4, leaving an API with no authentication: purchases were anonymous and recorded no buyer. The 2021 app's auth (SPA as an OAuth public client holding tokens in browser storage, iframe silent renew, IdentityServer4 embedded in the app) is exactly what browser-security guidance has since moved away from, which makes the change worth showing rather than deleting.
- **Decision:** A new Angular 22 app that holds no tokens; `WarehouseShop.Bff` as a confidential OIDC client of Keycloak (code + PKCE + PAR) with an HttpOnly session cookie, a server-side session store, CSRF header checks and YARP forwarding to the API with the access token; the API becomes a resource server and records the buyer from `sub`. Built on ASP.NET Core and YARP instead of a commercial BFF library.
- **Consequences:** No token theft through XSS, standards-based login against any OIDC provider, and a full local stack via `docker compose`. Costs: a stateful BFF (shared session store and Data Protection keys when scaled out), one more hop, and mandatory CSRF protection. Details, diagrams and tests: [`AUTH-EVOLUTION.md`](AUTH-EVOLUTION.md).
