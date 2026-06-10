# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

```powershell
# Build / restore (whole solution)
dotnet restore Logistics.sln
dotnet build Logistics.sln

# Run the API (Swagger UI at http://localhost:5078/swagger in Development)
dotnet run --project src/Logistics.Api --launch-profile http

# Start the PostgreSQL dependency (reads DB_USERNAME / DB_PASSWORD from a root .env)
docker compose up -d postgres
```

Tests: `dotnet test Logistics.sln` is the convention, but **there are no test projects in the repo yet** — the command currently runs nothing. Add an xUnit project under `src/` (or a `tests/` dir) and reference it from the solution before relying on it.

### Database / EF Core migrations

The API expects a connection string at `ConnectionStrings:Database`. Set it via env var or user-secrets before running migrations or the app:

```powershell
$env:ConnectionStrings__Database="Host=localhost;Port=5432;Database=logistics_db;Username=logistics;Password=logistics"
```

Migrations live **inside each module**, but EF must be driven through the API as startup project (it owns the DI/config). Always pass all three flags:

```powershell
dotnet ef database update `
  --project src/Logistics.Modules.Ordering `   # where the DbContext + Migrations live
  --startup-project src/Logistics.Api `        # provides config + connection string
  --context OrderingDbContext                  # required: there are multiple DbContexts
```

Use the same `--project` / `--startup-project` / `--context` triple for `migrations add`.

## Architecture

Modular monolith (.NET 8) using **vertical slices**. One process, but business domains are isolated into separate projects under `src/`:

- `Logistics.Api` — the only runnable host. Composes modules and owns cross-cutting infra (Swagger, `GlobalExceptionHandler`).
- `Logistics.Modules.Ordering` — the one fully-wired domain (Order/OrderItem/Customer, `POST /api/orders`).
- `Logistics.Modules.Shipping` — domain + `DbContext` skeleton only (see "Incomplete scaffolding").
- `Logistics.Shared` — cross-module abstractions (currently just the `IScopedService` marker).

Dependencies flow one way: `Api` → modules → `Shared`. Modules do **not** reference each other.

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

- `Program.cs` has **no `app.Run()`** — the host is configured but never started, so the API does not currently serve requests. Add `app.Run();` as the last line to actually run it.
- **Shipping is not wired**: `Logistics.Api` references the project, but there is no `AddShippingModule` / `MapShippingEndpoints`, no endpoints, and no migration. `ShippingDbContext` also has a copy-paste bug — its `DbSet<Shipment>` is named `Orders`.
- `IScopedService` (in `Logistics.Shared`) + the `Scrutor` package references suggest a convention-based DI scan was intended, but **no `services.Scan(...)` call exists**. Handlers are currently discovered by MediatR, not Scrutor; implementing `IScopedService` has no effect yet.
- `Logistics.Api.http` contains a stale `weatherforecast` request that doesn't match any real endpoint.
