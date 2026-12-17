# AGENTS.md: ONIONARCH

This service was created from the Software Factory's **onion** template. These are the rules for anyone, person or
coding agent, who changes it.

<!--#if (DataAccess == "Both") -->
It reaches the database with **EF Core and Dapper** side by side, on
<!--#elseif (HasEfCore) -->
It reaches the database with **EF Core**, on
<!--#else -->
It reaches the database with **Dapper**, on
<!--#endif -->
<!--#if (Database == "All") -->
**SQL Server, PostgreSQL or MySQL**, chosen per command and query side in `appsettings.json`.
<!--#elseif (HasSqlServer) -->
**SQL Server**.
<!--#elseif (HasPostgreSql) -->
**PostgreSQL**.
<!--#else -->
**MySQL**.
<!--#endif -->

## Build, test, run

```
dotnet build              # 0 warnings: warnings are errors
<!--#if (IncludeTests) -->
dotnet test               # application, persistence, presentation and architecture tests
<!--#endif -->
<!--#if (IncludeAspire) -->
dotnet run --project ONIONARCH.AppHost        # the hosts, the database and the Aspire dashboard (needs Docker)
<!--#elseif (HasApi) -->
dotnet run --project ONIONARCH.Presentation.API
<!--#elseif (HasWeb) -->
dotnet run --project ONIONARCH.Presentation.Web
<!--#else -->
dotnet run --project ONIONARCH.Presentation.Console
<!--#endif -->
```
<!--#if (IncludeTests) -->

The tests use SQLite, so they need no database server.
<!--#endif -->

## Layout and layers

| Project | Holds | May use |
| --- | --- | --- |
| `ONIONARCH.Domain` | Entities (`Entities/`) | nothing else in the solution |
| `ONIONARCH.Infrastructure` | Cross-cutting concerns: correlation, exception handling, health checks, versioning | nothing else in the solution |
| `ONIONARCH.Application` | Use cases (`Actions/`), ports (`Abstractions/`), DTOs (`Contracts/Dtos`), pipeline behaviors (`Behaviors/`), `DependencyInjection.cs` | Domain, Infrastructure; no EF Core or Dapper |
| `ONIONARCH.Persistence` | The data access behind the Application's ports, connection settings, the database health check, `DependencyInjection.cs` | Domain, Infrastructure, Application |
<!--#if (HasSqlServer) -->
| `ONIONARCH.Persistence.SqlServer` | The SQL Server provider | Persistence |
<!--#endif -->
<!--#if (HasPostgreSql) -->
| `ONIONARCH.Persistence.PostgreSql` | The PostgreSQL provider | Persistence |
<!--#endif -->
<!--#if (HasMySql) -->
| `ONIONARCH.Persistence.MySql` | The MySQL provider | Persistence |
<!--#endif -->
<!--#if (HasApi) -->
| `ONIONARCH.Presentation.API` | Controllers (`Controllers/`), `Extensions/ResultExtensions.cs`, `Program.cs` | everything above; controllers never use Dapper or Persistence types |
<!--#endif -->
<!--#if (HasWeb) -->
| `ONIONARCH.Presentation.Web` | The Blazor Server host (`Components/`), `Program.cs` | everything above; components reach the Application through `ISender` |
<!--#endif -->
<!--#if (HasConsole) -->
| `ONIONARCH.Presentation.Console` | The generic-host worker (`Worker.cs`), `Program.cs` | everything above; the worker reaches the Application through `ISender` |
<!--#endif -->
<!--#if (IncludeAspire) -->
| `ONIONARCH.AppHost` | The Aspire app model: the hosts and their database container | the hosts |
| `ONIONARCH.ServiceDefaults` | OpenTelemetry, service discovery, HTTP resilience, health endpoints | nothing else in the solution |
<!--#endif -->
<!--#if (IncludeTests) -->
| `ONIONARCH.Tests` | `ApplicationTests/`, `ArchitectureTests/`, `InfrastructureTests/`, `PersistenceTests/`, `PresentationTests/`, `TestSupport/` | everything |
<!--#endif -->

Dependencies point inwards only: **Domain | Infrastructure > Application > Persistence > Presentation**.
<!--#if (SourceGenerators && IncludeTests) -->
The architecture tests (`ONIONARCH.Tests/ArchitectureTests/`) and the VBB analyzers (configured in
`.editorconfig`) enforce this at build time.
<!--#elseif (SourceGenerators) -->
The VBB analyzers (configured in `.editorconfig`) enforce this at build time.
<!--#elseif (IncludeTests) -->
The architecture tests in `ONIONARCH.Tests/ArchitectureTests/` enforce this.
<!--#endif -->
<!--#if (SharedPackages) -->

Correlation IDs, versioning, the health check response, the database provider registry, the database connections
and the `Entity` base class come from the `Vercuski.BuildingBlocks.*` packages (see `Directory.Packages.props`),
not from code in this solution. Use them; do not copy their code in.
<!--#endif -->

## Where a change goes

- **A new use case** is one file, `ONIONARCH.Application/Actions/<Entity>/Commands/<Verb><Entity>.cs` (or
  `Queries/`), holding:
  - `public sealed record <Verb><Entity>Request(...) : ICommandRequest<Result<T>>` (or `IQueryRequest<Result<T>>`).
  - `internal sealed class <Verb><Entity>Handler(<port>) : ICommandHandler<<Verb><Entity>Request, Result<T>>` (or
    `IQueryHandler<...>`). A command handler takes a command port, a query handler a query port:
<!--#if (HasEfCore) -->
    - EF Core: `ICommandDbContext` or `IBulkCommandDbContext` for commands, `IQueryDbContext` for queries.
<!--#endif -->
<!--#if (HasDapper) -->
    - Dapper: an `I<Entity>DapperCommandRepository` for commands, an `I<Entity>DapperQueryRepository` for queries.
<!--#endif -->

    It returns `Result<T>.Success(...)` or a failure, and never throws for expected outcomes.
<!--#if (IncludeSamples && HasEfCore) -->

  The reference use cases are in `ONIONARCH.Application/Actions/SampleEntityEFCore/`.
<!--#elseif (IncludeSamples) -->

  The reference use cases are in `ONIONARCH.Application/Actions/SampleEntityDapper/`.
<!--#endif -->
<!--#if (SourceGenerators) -->
  The source generator writes the handler registrations and the request dispatch at compile time: nothing to
  register by hand.
<!--#else -->
  `AddApplicationRegistration` registers every handler in the assembly: nothing to register by hand.
<!--#endif -->
<!--#if (HasDapper) -->
- **A new Dapper query or command** is a method on a repository port in `ONIONARCH.Application/Abstractions/Repositories/`,
  implemented in `ONIONARCH.Persistence/Repositories/` and registered in `ONIONARCH.Persistence/DependencyInjection.cs`.
<!--#endif -->
<!--#if (HasEfCore) -->
- **A new entity** goes in `ONIONARCH.Domain/Entities/` as a `sealed` class with a `[Key]`; Persistence's DbContexts
  apply every `IEntityTypeConfiguration<T>` in the Persistence assembly, so any fluent mapping goes there.
<!--#else -->
- **A new entity** goes in `ONIONARCH.Domain/Entities/` as a `sealed` class with a `[Key]`; its table is created by
  SQL you keep with the service, and the repositories' SQL must match it.
<!--#endif -->
- **Request and response bodies** are DTO records in `ONIONARCH.Application/Contracts/Dtos/`; a request DTO
  implements `IDomainMapper<TEntity>` with `MapToDomain()`.
<!--#if (HasApi) -->
- **A new endpoint** is an action on a controller in `ONIONARCH.Presentation.API/Controllers/`:
  `[Route("api/[controller]")]`, `[ApiController]`, a primary constructor taking `ISender`, and
  `result.ToActionResult(this, ...)` to turn a `Result<T>` into the HTTP response.
<!--#endif -->
<!--#if (HasEfCore && agents == "claude") -->
- **A schema change** needs a migration: see the `add-ef-migration` skill.
<!--#elseif (HasEfCore) -->
- **A schema change** needs an EF Core migration of `CommandDbContext`, in the Persistence project.
<!--#endif -->

## Naming

- Requests end in `Request`, handlers in `Handler`, DTOs in `Dto` or `RequestDto`, controllers in `Controller`.
- Use cases are `<Verb><Entity>` (`CreateInvoice`, `GetSingleInvoice`, `GetMultipleInvoice`).
- Namespaces follow folders: `ONIONARCH.Application.Actions.<Entity>.Commands`.
<!--#if (SourceGenerators) -->

## Architecture rules (VBB)

The `Vercuski.BuildingBlocks.Analyzers` and `Vercuski.BuildingBlocks.Generators` packages report these at build
time, and warnings are errors. **Fix the code, never suppress a rule** or change the `vbb_*` settings in
`.editorconfig` to make a finding go away. The `factory` MCP server's `explain_rule` tool explains any of them.

| Rule | What it checks |
| --- | --- |
| VBB0001 | A `[RegisterImplementations]` method has the wrong shape |
| VBB0101 | A `[GenerateDispatch]` method has the wrong shape |
| VBB0102 | A request has no handler |
| VBB0103 | A request has more than one handler |
| VBB1001 | A layer depends on an outer layer (`vbb_layers`) |
| VBB1002 | A layer uses a forbidden namespace, such as Dapper or EF Core in Application (`vbb_forbidden_namespaces`) |
| VBB1003 | A slice uses another slice's types (`vbb_slices_namespace`); this style has no slices, so it rarely applies |
| VBB1004 | A handler, entity or options class is not sealed (`vbb_sealed_types`) |
| VBB1005 | An endpoint or slice handler is outside `Features` (`vbb_required_namespaces`); vertical-slice types only |
| VBB1006 | A handler or validator lacks its suffix (`vbb_required_suffixes`) |
| VBB1007 | A command or query handler does not take its port (`vbb_handler_ports`) |
<!--#endif -->
<!--#if (IncludeTests) -->

## Testing expectations

- Every new use case gets a handler test in `ONIONARCH.Tests/ApplicationTests/` (success and each failure).
<!--#if (HasDapper) -->
- A new repository method gets a test in `ONIONARCH.Tests/PersistenceTests/`.
<!--#endif -->
<!--#if (HasApi) -->
- A new controller action gets a test in `ONIONARCH.Tests/PresentationTests/Api/`.
<!--#endif -->
- Keep the architecture tests passing; do not weaken, skip or delete a test to make a change pass.
- Name tests `<Unit>_Should_<Outcome>[_When<Condition>]`.
<!--#endif -->
<!--#if (ci == "github") -->

## Build and deployment

`.github/workflows/pipeline.yml` builds, tests, scans and packages every pull request and push, and deploys `main`
to staging and `v*` tags to production with Docker Compose (`deploy/docker-compose.yml`). `deploy/README.md`
explains the environments and secrets. The pipeline runs the same build and tests as above with warnings as
errors, so a change that passes locally passes there. Do not edit the pinned factory release in the pipeline's
`uses:` lines as part of a feature.
<!--#endif -->

## Definition of done

<!--#if (SourceGenerators) -->
1. `dotnet build` succeeds with 0 warnings and no VBB findings.
<!--#else -->
1. `dotnet build` succeeds with 0 warnings.
<!--#endif -->
<!--#if (IncludeTests) -->
2. `dotnet test` passes, including the new tests.
<!--#else -->
2. The change is tested; this solution has no test project, so say how it was checked.
<!--#endif -->
3. The change follows the layout above: use cases in `Actions/`, ports in constructors, sealed types.
4. Public types and members have XML documentation comments, like the code around them.
<!--#if (HasEfCore) -->
5. A schema change has a migration.
<!--#endif -->

## MCP server

`.mcp.json` starts the Software Factory's MCP server (`dotnet tool exec Vercuski.Factory.Mcp`) on this folder.
Its `verify_service` tool runs the build and tests above and returns the compiler findings and failed tests in
structured form.
<!--#if (SourceGenerators) -->
Its `explain_rule` tool explains a VBB rule.
<!--#endif -->
If the server is not available, run `dotnet build` and `dotnet test`.

## Spec-driven development (optional)

To plan larger features with [GitHub Spec Kit](https://github.com/github/spec-kit), install the
[`specify` CLI](https://github.github.io/spec-kit/installation.html) (Python 3.11+) and add the Software Factory's
preset for this style:

```
<!--#if (agents == "claude") -->
specify init --here --force --script py --integration claude
<!--#else -->
specify init --here --force --script py --integration <agent>    # copilot, codex, cursor-agent, claude, ... or none
<!--#endif -->
specify preset add --from https://github.com/Vercuski/SoftwareFactory/releases/download/v1.2.0/factory-onion.zip
```

Then run `/speckit-constitution`: the preset's constitution adopts this file as the service's rules, so
`AGENTS.md` stays the single source of truth. Spec Kit's scripts need a real `python3` with PyYAML on the PATH
(`python3 -m pip install pyyaml`): the `/speckit-*` commands run them with `python3`. On Windows, `python3` is often
the Microsoft Store alias, which fails with "Python was not found" (exit code 9009).
