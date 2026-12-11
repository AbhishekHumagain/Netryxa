# Netryxa architecture

The diagrams separate compile-time dependencies from runtime calls. A dependency arrow means the source project on the left references the project on the right. Runtime calls can travel outward through an interface whose contract is owned inward.

## Project dependencies

```mermaid
flowchart TB
    API["Static.API<br/>HTTP controllers, middleware, composition root"]
    APP["Static.Application<br/>CQRS handlers, validation, identity ports, IUserStore, IStaticDbContext"]
    DOMAIN["Static.Domain<br/>Entities, events, enums, entity and audit contracts"]
    INFRA["Static.Infrastructure<br/>EF DbContext, UserStore, external adapters, DI wiring"]
    IDENTITY["Static.Identity<br/>Keycloak HTTP clients, JWT authentication, options"]
    EF["Static.EntityFrameworkCore<br/>Repositories, auditing, EF query execution"]
    QUERY["Static.QueryUtils<br/>Pagination DTOs and provider-independent query contracts"]
    MEDIATOR["Static.MediatR<br/>CQRS contracts and reusable pipeline behaviors"]
    HELPER["Static.Helper<br/>Legacy shared utilities"]
    RESULTS["Static.Results<br/>Result and Error values"]
    API --> APP
    API --> INFRA
    INFRA --> APP
    INFRA --> IDENTITY
    INFRA --> EF
    IDENTITY --> APP
    EF --> DOMAIN
    EF --> QUERY
    APP --> DOMAIN
    APP --> QUERY
    APP --> MEDIATOR
    APP --> HELPER
    QUERY --> MEDIATOR
    MEDIATOR --> HELPER
    HELPER --> DOMAIN
    DOMAIN --> RESULTS
```

This view emphasizes the boundaries changed here; supporting projects such as time, current-user context, cryptography, protobuf contracts, and telemetry are omitted for readability. Domain has no reference to EF Core, ASP.NET, Keycloak clients, or shared infrastructure helpers. Application has no direct or transitive project reference to Identity, Infrastructure, or EntityFrameworkCore. `Static.Identity` is an outward adapter despite its project name; it is not part of Domain.

`Program.cs` is the composition root: it configures routing/middleware and calls the Application and Infrastructure registration extensions. It does not handle a user's request itself. Infrastructure registers the implementations of `IUserStore`, `IStaticDbContext`, and the application-owned identity ports. The CQRS unit-of-work behavior commits through `IStaticDbContext.SaveChangesAsync`; EF implements that operation.

## Request flow

```mermaid
flowchart TB
    CLIENT["End user / backoffice client"] --> HTTP["HTTP request to an API route"]
    HTTP --> ERR["Exception handling wraps downstream middleware"]
    ERR --> AUTH["Authentication and authorization for protected routes"]
    AUTH --> CTRL["Auth / Users / Backoffice controllers"]
    CTRL --> SEND["Mediator.Send(command or query)"]
    SEND --> TRACE["Tracing → logging → exception logging → validation → performance"]
    TRACE --> CACHE["Cacheable queries: explicit scoped key<br/>IDistributedCache defaults to memory"]
    CACHE --> UOW["Unit of work for transactional commands<br/>Queries and marked remote commands bypass it"]
    UOW --> HANDLER["Application handler"]
    HANDLER --> IP["Application identity ports"]
    IP --> KC["Keycloak client adapter"]
    KC --> PROVIDER["External Keycloak server"]
    HANDLER --> DBP["IUserStore / IStaticDbContext"]
    DBP --> DB["Infrastructure UserStore / EF DbContext"]
    DB --> PG["PostgreSQL"]
    HANDLER --> RESULT["Result / Error value"]
    RESULT --> RESPONSE["Controller maps to HTTP status and body"]
    ERR -. "unexpected exceptions" .-> DIAG["API exception handlers<br/>HTTP error with trace ID"]
```

The arrows in this diagram show runtime calls, not assembly references. Keycloak registration of clients/options happens at startup; calls to the Keycloak server happen at request time. Database writes and Keycloak operations do not share an atomic transaction; registration workflows need a compensation/reconciliation design before production use. Redis is optional: the current default DI registration is `AddDistributedMemoryCache`, and registering an unused Redis helper does not make pipeline caching distributed across instances. Telemetry observes API/handler activity and is configured by the host.

`/health/live` reports process liveness. `/health/ready` checks database connectivity. Neither endpoint creates the application schema, and there are no inherited migrations or seed records.

## Source download flow

```mermaid
flowchart LR
    PORTAL["Portal visitor enters a project name"] --> DOWNLOAD["Standalone Python download HTTP service"]
    DOWNLOAD --> VALIDATE["Validate project name"]
    VALIDATE --> GENERATE["generate_project.py"]
    SOURCE["Reviewed source checkout"] --> GENERATE
    GENERATE --> ZIP["Renamed source ZIP"]
    ZIP --> PORTAL
    CLI["Local generator CLI"] --> GENERATE
```

The source generator is development/distribution tooling. It runs independently of the .NET API, PostgreSQL, and Keycloak. `Program.cs` does not call it. The portal deployment remains a separate integration described in [PORTAL.md](PORTAL.md).

## Boundary validation and migration notes

`tools/tests/test_architecture.py` rejects project cycles, outward Domain dependencies, and persistence/identity adapter dependencies reachable from Application. Regression checks also inspect the compiled Domain/Application references and exercise the existing EF model with the relocated contracts.

For existing consumers, these are source-level API changes:

- Entity/audit primitives move from `Static.EntityFrameworkCore.Contracts` to `Static.Domain.Contracts`.
- `StaticRole` moves from `Static.Helper.Constants.EnumCollections` to `Static.Domain.Enums`; entity property enums are domain-owned and preserve their existing numeric values.
- `IKeycloakService`, `IKeycloakAdminService`, and `TokenResponse` move to `Static.Application.Common.Identity`; implementation classes and options stay in the Identity adapter.
- Application handlers use `IUserStore`; EF repository helpers remain available to infrastructure code.
- EF pagination uses `Static.EntityFrameworkCore.Extensions.ToPaginatedListAsync`. `PaginatedList<T>` remains a provider-independent DTO; its former EF-specific `CreateAsync` factory is removed.
- The S3 SDK client factory is private to the Infrastructure layer rather than an Application port.
- `AddApplicationServices` registers cache behavior, while the host/infrastructure supplies `IDistributedCache` (memory by default). Tests or alternate hosts must supply their own cache registration.

These changes do not create or apply database migrations. Shared helpers and optional AWS/gRPC/HTTP-shaped contracts still warrant modularization; this repository does not claim that every legacy integration is provider-independent. See [ARCHITECTURE-AUDIT.md](ARCHITECTURE-AUDIT.md) for remaining work.
