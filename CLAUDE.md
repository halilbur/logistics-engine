# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

```powershell
# Build / restore (whole solution)
dotnet restore Logistics.sln
dotnet build Logistics.sln

# Run the API (Swagger UI at http://localhost:5078/swagger in Development)
dotnet run --project src/Logistics.Api --launch-profile http

# Run the Shipping worker (consumes orders.events from Kafka, creates Shipments)
dotnet run --project src/Logistics.Worker.Shipping

# Start infrastructure dependencies (reads DB_USERNAME / DB_PASSWORD from a root .env)
docker compose up -d postgres kafka
```

Tests: `dotnet test Logistics.sln` runs `tests/Logistics.UnitTests` (domain/outbox unit tests) and `tests/Logistics.IntegrationTests` (Testcontainers integration tests). **The integration tests require Docker running** — they start a real Postgres container. For unit tests only (no Docker): `dotnet test tests/Logistics.UnitTests/Logistics.UnitTests.csproj`.

### Database / EF Core migrations

The API expects a connection string at `ConnectionStrings:Database`. Set it via env var or user-secrets before running migrations or the app:

```powershell
$env:ConnectionStrings__Database="Host=localhost;Port=5432;Database=logistics_db;Username=logistics;Password=logistics"
```

Migrations live **inside each module**. EF must be driven through the appropriate host as startup project (it owns DI/config). Always pass all three flags:

**Ordering** (startup project: `Logistics.Api`):

```powershell
dotnet ef database update `
  --project src/Logistics.Modules.Ordering `   # where the DbContext + Migrations live
  --startup-project src/Logistics.Api `        # provides config + connection string
  --context OrderingDbContext                  # required: there are multiple DbContexts
```

**Shipping** (startup project: `Logistics.Worker.Shipping`):

```powershell
dotnet ef database update `
  --project src/Logistics.Modules.Shipping `
  --startup-project src/Logistics.Worker.Shipping `
  --context ShippingDbContext
```

Use the same `--project` / `--startup-project` / `--context` triple for `migrations add`.

Kafka bootstrap servers are read from config key `Kafka:BootstrapServers`. The Ordering outbox dispatcher only registers when that key is present in config — this keeps the Kafka-free `PlaceOrderTests` green (no key set, no dispatcher registered).

## Architecture

Modular monolith (.NET 8) using **vertical slices**. One process, but business domains are isolated into separate projects under `src/`:

- `Logistics.Api` — the HTTP host (Swagger, `GlobalExceptionHandler`); composes the Ordering module and runs its outbox dispatcher.
- `Logistics.Worker.Shipping` — background-only host (no HTTP) that runs the Shipping `orders.events` consumer.
- `Logistics.Modules.Ordering` — Order/OrderItem/Customer, `POST /api/orders`, transactional outbox + dispatcher.
- `Logistics.Modules.Shipping` — Shipment domain + `ProcessedMessages` inbox + idempotent `orders.events` consumer (see "Incomplete scaffolding").
- `Logistics.Contracts` — cross-service event records (e.g. `OrderCreated`).
- `Logistics.Shared` — cross-module abstractions (currently just the `IScopedService` marker).

Dependencies flow one way: hosts (`Api`, `Worker.Shipping`) → modules → `Shared`/`Contracts`. Modules do **not** reference each other.

### Module registration pattern

Each module exposes a single static `{Module}Module` class (e.g. `OrderingModule.cs`) with two extension methods that `Program.cs` calls:

- `Add{Module}Module(IServiceCollection, IConfiguration)` — registers the module's `DbContext` and calls `AddMediatR(...RegisterServicesFromAssembly(typeof(XModule).Assembly))`. MediatR scanning is **per-assembly**, so every module must register its own assembly or its handlers won't be found.
- `Map{Module}Endpoints(IEndpointRouteBuilder)` — calls each feature's `MapEndpoint(app)`.

To wire a new module: add both calls to `Program.cs` (`builder.Services.Add{Module}Module(...)` and `app.Map{Module}Endpoints()`).

### Feature (vertical slice) pattern

Features live in `Features/{FeatureName}/` and are split into two files:

- `{Feature}Endpoint.cs` — a static class with `MapEndpoint(IEndpointRouteBuilder)` defining a minimal-API route that injects `ISender` and does `sender.Send(command)`. Register it in the module's `Map{Module}Endpoints`.
- `{Feature}Handler.cs` — the MediatR `record {Feature}Command(...) : IRequest<T>`, any DTO records, and the `{Feature}Handler` class together in one file. Handlers take the module's `DbContext` via primary-constructor injection.

Follow `Features/PlaceOrder/` as the reference implementation when adding `CancelOrder`, `GetOrderDetails`, etc. (those folders exist but are empty).

### Domain model conventions

Entities are rich/encapsulated, not anemic (see `Domain/Order.cs`): private setters, a `private` parameterless ctor for EF Core, a static `Create(...)` factory instead of public constructors, and collections exposed as `IReadOnlyCollection` backed by a private `List` mutated only through methods (e.g. `AddItem`). Invariants are guarded inside those methods (`ArgumentException`), which `GlobalExceptionHandler` maps to HTTP 400.

### Persistence

Every module owns its own `DbContext` with `HasDefaultSchema("{module}")` and a migrations history table scoped to that schema (`__EFMigrationsHistory` in `ordering`). Modules never share tables — cross-module data goes through application code, not the database.

### Packages

Central Package Management: **all versions live in `Directory.Packages.props`**. In a `.csproj`, add `<PackageReference Include="X" />` with no `Version` attribute; add/bump the version in `Directory.Packages.props`.

## Incomplete scaffolding (don't assume these work)

- **Shipping worker is live (but HTTP endpoints are not)**: `Logistics.Worker.Shipping` is a standalone worker host. `ShippingDbContext` is fixed (`DbSet<Shipment>` was misnamed `Orders` — now correct). The `InitialShipping` migration creates the `shipping` schema with `Shipments` and `ProcessedMessages` (inbox) tables. An idempotent `orders.events` consumer creates a `Shipment` for each `OrderCreated` event. Still deferred: Shipping's own outbox + dispatcher, the `shipments.events` topic, the Ordering shipments-consumer + saga compensation, retry/DLQ, health checks, and observability.
- `IScopedService` (in `Logistics.Shared`) + the `Scrutor` package references suggest a convention-based DI scan was intended, but **no `services.Scan(...)` call exists**. Handlers are currently discovered by MediatR, not Scrutor; implementing `IScopedService` has no effect yet.
- `Logistics.Api.http` contains a stale `weatherforecast` request that doesn't match any real endpoint.
