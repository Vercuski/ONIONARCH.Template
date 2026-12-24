Check out [https://scott.vercuski.com](https://scott.vercuski.com) for more projects and solution/software architecture knowledge.

<img src="./Documentation/Images/icon.svg" alt="Onion Architecture Template icon" width="96" align="right" />

# Onion Architecture Template

![Onion Softare Architecture](./Documentation/Images/OnionArchitecture.png)

# Template Structure

## Domain Layer
- Third Party Libraries
  - None

## Application Layer
- Third Party Libraries
  - Microsoft.EntityFrameworkCore
  - Microsoft.Extensions.Hosting

  CQRS dispatch (`ISender`, request/handler contracts, pipeline behaviors) is a small in-house
  implementation in `Application/Sender.cs` and `Application/Abstractions/`, rather than a
  third-party mediator library — see `IRequestHandler<,>`, `IQueryHandler<,>`,
  `ICommandHandler<,>`, and `IPipelineBehavior<,>`.

## Presentation Layer
### Presentation.API
- Third Party Libraries
  - Microsoft.AspNetCore.OpenApi
  - Microsoft.OpenApi
  - Microsoft.VisualStudio.Azure.Containers.Tools.Targets
  - Scalar.AspNetCore
  
### Presentation.Console
- Third Party Libraries
  - Microsoft.Extensions.Hosting
  - Spectre.Console
  - Spectre.Console.Cli

### Presentation.Web
- Third Party Libraries
  - Microsoft.VisualStudio.Azure.Containers.Tools.Targets
  - MudBlazor
  
## Persistence Layer
Persistence is split into a provider-agnostic core and one project per database platform.
The core never references a concrete provider; each host opts providers in at its
composition root.

### Persistence (core)
- Third Party Libraries
  - Dapper
  - EFCore.BulkExtensions.Core (dual licensed, see [Bulk operations](#bulk-operations-ef-core))
  - Microsoft.EntityFrameworkCore.Relational
  - Microsoft.EntityFrameworkCore.Design

  Owns the DbContexts, Dapper repositories, connection factories, the `IDatabaseProvider`
  port and the `DatabaseProviderRegistry`. The active provider is selected per
  query/command side via `DatabasePlatformOptions` in each Presentation project's
  `appsettings.json` and resolved from the registry at startup; an unregistered
  platform fails fast with the list of registered ones.

### Persistence.SqlServer / Persistence.PostgreSql / Persistence.MySql
| Project | Platform key | Third Party Libraries |
|---|---|---|
| `Persistence.SqlServer` | `MSSQL` | Microsoft.EntityFrameworkCore.SqlServer, Microsoft.Data.SqlClient, EFCore.BulkExtensions.SqlServer |
| `Persistence.PostgreSql` | `PostgreSQL` | Npgsql.EntityFrameworkCore.PostgreSQL, Npgsql, EFCore.BulkExtensions.PostgreSql |
| `Persistence.MySql` | `MySQL` | Microting.EntityFrameworkCore.MySql, MySqlConnector |

  Each project exposes a single public registration extension; its `IDatabaseProvider`
  implementation is internal. Hosts register every platform either side may be configured for:

```csharp
builder.AddPersistenceRegistrations(providers =>
{
    providers.AddSqlServer();
    providers.AddPostgreSql();
    providers.AddMySql(builder.Configuration);
});
```

  MySQL (and MariaDB) uses `Microting.EntityFrameworkCore.MySql`, a community fork of
  Pomelo.EntityFrameworkCore.MySql that tracks EF Core 10; Pomelo itself has no EF Core 10 release
  yet. It is built on MySqlConnector, so the EF Core and Dapper paths share one ADO.NET driver.
  EF Core targets the server version in `DatabasePlatform:MySqlServerVersion` (e.g. `8.4.0-mysql`
  or `11.4.2-mariadb`) rather than auto-detecting it, which would open a connection just to
  configure a DbContext. The value is validated at startup whenever `AddMySql` is registered.

  To drop a platform, remove its `Add…()` call and its project reference from each host.
  `PersistenceArchitectureTests` enforce that the core stays provider-agnostic and that
  provider projects don't reference each other.

### Bulk operations (EF Core)
`IBulkCommandDbContext` (Application) is the write-side port for bulk work that should skip the
change tracker. `Persistence/Bulk/EfCoreBulkCommandDbContext` implements it over the same scoped
`CommandDbContext`, so every call uses the command connection and joins a transaction started with
`IUnitOfWork.BeginTransactionAsync`.

| Method | Implementation | SQL Server | PostgreSQL | MySQL |
|---|---|:-:|:-:|:-:|
| `BulkInsertAsync(entities, retrieveGeneratedKeys)` | [EFCore.BulkExtensions](https://github.com/borisdj/EFCore.BulkExtensions) `BulkInsert` | ✓ | ✓ | ✗ |
| `BulkUpdateAsync(entities)` (match by key) | EFCore.BulkExtensions `BulkUpdate` | ✓ | ✓ | ✗ |
| `BulkDeleteAsync(entities)` (match by key) | EFCore.BulkExtensions `BulkDelete` | ✓ | ✓ | ✗ |
| `BulkUpsertAsync(entities, retrieveGeneratedKeys)` | EFCore.BulkExtensions `BulkInsertOrUpdate` | ✓ | ✓ | ✗ |
| `UpdateWhereAsync(predicate, set => set.Set(...))` | EF Core `ExecuteUpdateAsync` | ✓ | ✓ | ✓ |
| `DeleteWhereAsync(predicate)` | EF Core `ExecuteDeleteAsync` | ✓ | ✓ | ✓ |

```csharp
await bulk.UpdateWhereAsync<Order>(
    o => o.Status == OrderStatus.Pending && o.CreatedUtc < cutoff,
    set => set
        .Set(o => o.Status, OrderStatus.Expired)
        .Set(o => o.RetryCount, o => o.RetryCount + 1),
    cancellationToken);
```

  The core project uses only the provider-agnostic `EFCore.BulkExtensions.Core`. Each provider project
  references its own platform adapter, which the library finds at runtime, and reports support through
  `IDatabaseProvider.SupportsBulkOperations`. `PersistenceArchitectureTests` keep the adapters out of
  the core. Things to know:
  - **Licensing.** EFCore.BulkExtensions is dual licensed. It is free for open source software,
    non-profits, and companies with under USD 1M annual gross revenue. Anyone else needs a
    [commercial license](https://codis.tech/efcorebulk). A solution generated from this template
    carries that dependency, so check the terms for your organization.
  - **MySQL.** EFCore.BulkExtensions has no EF Core 10 adapter for MySQL. `EFCore.BulkExtensions.MySql`
    stops at 9.x, is built on Pomelo/EF Core 9, and conflicts with the Microting EF Core 10 provider.
    When the command database is MySQL, the entity-list methods throw `NotSupportedException`
    (so do the sample `POST`/`PUT api/Sample/EFCore/Bulk` endpoints, which return 500).
    `UpdateWhereAsync` and `DeleteWhereAsync` still work. Revisit when an EF Core 10 adapter ships.
  - **Change tracker.** Bulk calls run immediately. Tracked entities are not refreshed, and
    concurrency tokens are not checked. Don't mix tracked and bulk writes to the same rows.
  - **Upsert with generated keys.** If an entity's store-generated key is still unset (e.g. `0`),
    `BulkUpsertAsync` inserts it with `BulkInsert`. The rest go through `BulkInsertOrUpdate`, and both
    steps run in one transaction. Sending unsaved entities straight to `BulkInsertOrUpdate` isn't
    portable: PostgreSQL's adapter writes the `0` literally.
  - **Generated keys.** Returning them (`retrieveGeneratedKeys: true`) adds a staging step. On SQL
    Server it made a 100k-row insert about 3x slower, so ask for keys only when you need them.
  - **One tuning point.** `EfCoreBulkCommandDbContext.CreateConfig` builds the `BulkConfig` for every
    call. Batch size, timeouts, and SQL Server bulk-copy options belong there.

  The sample exposes `POST` (insert, returns keys), `PUT` (upsert), `PATCH` (update-where) and
  `DELETE` (delete-where) on `api/Sample/EFCore/Bulk`.

## Infrastructure Layer
- Third Party Libraries
  - Azure.Identity
- Framework References
  - Microsoft.AspNetCore.App (needed for `GlobalExceptionHandler` and the
    health check response writer, both of which are ASP.NET Core-specific
    cross-cutting concerns centralized in this layer)

## Testing Layer
- Third Party Libraries
  - coverlet.collector
  - EFCore.BulkExtensions.Sqlite, Microsoft.EntityFrameworkCore.Sqlite.Core, SQLitePCLRaw.bundle_e_sqlite3
    (in-memory database for the bulk-operation tests. The SQLite bundle is pinned past the one EF Core
    10.0.10 references, which GHSA-2m69-gcr7-jv3q flags)
  - FakeItEasy
  - Microsoft.NET.Test.Sdk
  - NetArchTest.eNhancedEdition
  - NUnit
  - NUnit.Analyzers
  - NUnit3TestAdapter

# Versioning

The solution follows [Semantic Versioning 2.0](https://semver.org). Versions are calculated at
build time by [MinVer](https://github.com/adamralph/minver) from git tags, so there are no version
numbers to edit in any project file. The configuration lives in `source/Directory.Build.props`, and
every project gets the same version. The `dotnet new` template package
(`template/Vercuski.OnionArch.Templates.csproj`) imports the same file through
`template/Directory.Build.props`, so the template's package version matches the solution's.

Package versions are also set in one place: `source/Directory.Packages.props` (Central Package
Management). Projects list the packages they use without a version.

| Git state | Version |
|---|---|
| No tags yet | `2.0.0-alpha.0.{height}` (from `MinVerMinimumMajorMinor`) |
| Commit tagged `v1.4.0` | `1.4.0` |
| 3 commits after `v1.4.0` | `1.4.1-alpha.0.3` |
| Commit tagged `v1.5.0-rc.1` | `1.5.0-rc.1` |
| 2 commits after `v1.5.0-rc.1` | `1.5.0-rc.1.2` |

`{height}` is the number of commits since the last tag, so every build has a unique version that
sorts correctly. The assembly attributes are set as follows:

- `AssemblyInformationalVersion` is the full version plus build metadata (the commit SHA), e.g.
  `1.4.1-alpha.0.3+2057147a69…`.
- `FileVersion` is `{Major}.{Minor}.{Patch}.0`.
- `AssemblyVersion` is `{Major}.0.0.0`, so it only changes on a breaking (major) release.

## Cutting a release

Releases are tagged automatically. After every push to `main` whose build, tests, and Docker images
succeed, the `Tag release` job in `.github/workflows/build.yml` has Claude
([claude-code-action](https://github.com/anthropics/claude-code-action)) read the commits since the
last release tag and classify them by the SemVer rules:

| Classification | Meaning | Example from `v1.4.0` |
|---|---|---|
| `major` | Breaking change to the public API: public types and members, HTTP contracts, configuration schema, or a removed/renamed template option | `v2.0.0` |
| `minor` | Backward-compatible feature, new template option, or deprecation | `v1.5.0` |
| `patch` | Backward-compatible fix to anything under `source/` | `v1.4.1` |
| `none` | Only CI, documentation, README, or the template verifier changed | no tag |

The job pushes only the tag. MinVer reads the version from it, so nothing is committed to `main`. The
tag push runs the Build and Template workflows again, which produce the release-versioned build and
template package. The job's step summary shows the classification and Claude's rationale, which is
also the tag's annotation (`git show v1.5.0`).

One-time setup, in the repository's **Settings > Secrets and variables > Actions**:

- `ANTHROPIC_API_KEY`, and the [Claude GitHub App](https://github.com/apps/claude) installed on the
  repository.
- `RELEASE_BOT_TOKEN`: a fine-grained personal access token for this repository only, with
  Contents = Read and write. Tags pushed with the default `GITHUB_TOKEN` do not start workflow runs,
  so without it the tag is still created but the release builds must be started by hand.

You can still tag by hand, for a pre-release or to override the classification. The job skips any
commit that already has a `v*` tag.

```bash
git tag v1.4.0          # or a pre-release: git tag v1.5.0-rc.1
git push origin v1.4.0
```

Tags must start with `v`. Pre-release tags are ignored when the job looks for the last release, so
the next automatic tag is still based on the last stable version.

## Where the version appears

- The `/health` response includes `version` and `informationalVersion`.
- The API's OpenAPI document (`/openapi/v1.json`, shown in Scalar) uses the version as `info.version`.
- Every host (API, Web, Console) logs `Starting {Application} {Version} … in {Environment}` at startup.
- In code, inject `ONIONARCH.Infrastructure.Versioning.ApplicationVersion` (a singleton) or use
  `ApplicationVersion.Current`.

## CI and Docker

- The GitHub Actions workflow (`.github/workflows/build.yml`) checks out with `fetch-depth: 0`. MinVer
  needs the tags and history, and a shallow clone would make every build look untagged.
- Docker builds have no `.git` in their context, so the version is passed in as a build argument.
  Without it the image is built as `2.0.0-alpha.0` and MinVer logs warning `MINVER1001`.

  ```bash
  docker build source -f source/ONIONARCH.Presentation.API/Dockerfile --build-arg APP_VERSION=1.4.0
  ```

  The image also gets an `org.opencontainers.image.version` label.
- Any other build can force a version with `-p:MinVerVersionOverride=1.4.0`.

# Version Notes

Versions are git tags (see [Versioning](#versioning)). `v2.0.0` was the first tag; earlier work was
never tagged and is summarized under 1.x. The annotated tags (`git show v2.0.1`) hold the full release
classification for each automated release.

## v4.2.4 (2026-12-24) — patch

Solutions generated with `--aspire` build again. Template options are unchanged, and a solution generated without
`--aspire` is the same as with v4.2.2. Tag `v4.2.3` is the same commit as `v4.2.4`, but package 4.2.3 on NuGet was
packed before this fix and does not contain it: it is v4.2.2 with updated release notes. To get the fix from NuGet,
use 4.2.4 or later.

- **Fix:** the AppHost references YamlDotNet 18.1.2. Aspire asks for 18.1.0, which NuGet now reports as vulnerable
  (GHSA-r5w3-c3gf-w53h). The audit warning failed the restore, because warnings are errors.
- **Upgrading a solution generated with `--aspire`:** add `<PackageVersion Include="YamlDotNet" Version="18.1.2" />`
  to the Aspire group in `Directory.Packages.props`, and `<PackageReference Include="YamlDotNet" />` to the AppHost
  project.

## v4.2.2 (2026-12-19) — patch

The `--ci github` pipeline pins factory release `v1.2.5` instead of `v1.0.0`. Template options are unchanged, and a
solution generated without `--ci github` is the same as with v4.2.1.

- **`pipeline.yml`**: every `uses:` line pins `v1.2.5`. In that release `container.yml` gains an `attest` input
  (default `auto`) that leaves out the build provenance and SBOM attestations, with a notice, in a private
  repository owned by a user account. GitHub cannot store attestations there, and the push job used to fail with
  "Feature not available for user-owned private repositories" after the image was pushed, which skipped the
  deployments. Public repositories and organizations on GitHub Enterprise Cloud still get both attestations.
- **`deploy/README.md`** mentions it.

## v4.2.1 (2026-12-19) — patch

The `--ci github` pipeline builds the image (of the API, or of the Web host when there is no API) on Microsoft's
chiseled base image. Template options are unchanged, and a solution generated without `--ci github` is the same as
with v4.2.0.

- **`pipeline.yml`**: the `container` job passes `container-family: resolute-chiseled-extra`, so the image is built
  on `mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra` instead of `aspnet:11.0`. The full image's
  Ubuntu packages and tools (`passwd`, `login.defs`, `pebble`) made Trivy fail the build with HIGH findings that
  have nothing to do with the app; the chiseled image has none of them. It keeps ICU and time zone data, and is
  about 140 MB smaller. It has no shell, so `docker exec ... sh` does not work; remove the line to go back. A
  console-only solution builds no image and is unchanged.
- **`deploy/README.md`** explains the image and how to switch back.
- **`verify-template.sh` check 9** checks the `container-family` line.
- The Dockerfiles, which are only for local builds, still use the full image.

## v4.2.0 (2026-12-18) — minor

New `--codeql` option. It is `true` by default, so a solution generated without it is the same as with v4.1.4.

- **`--codeql false`** (with `--ci github`) generates a pipeline whose `ci` job passes `codeql: false` to the
  factory's CI workflow, so it does not run CodeQL. Use it for a private repository without GitHub Advanced
  Security. With `--tests false` it sits under the same `with:` as `architecture-tests: ''`. The
  `security-events: write` permission stays, because GitHub checks the permissions of every job in the called
  workflow, including the skipped CodeQL job.
- **`verify-template.sh` check 9** also checks that CodeQL is on by default and off with `--codeql false`. The
  `Template` workflow adds two `--ci github --codeql false` cases, one of them with `--tests false`.

## v4.1.4 (2026-12-17) — patch

A docs-only change to the `--agents` output. A solution generated without `--agents` is unchanged.

- **Coding agent files:** `AGENTS.md` gains an optional *Spec-driven development* section. It shows how to install
  the [GitHub Spec Kit](https://github.com/github/spec-kit) `specify` CLI (Python 3.11+) and add the Software
  Factory's `factory-onion` preset (v1.2.0), then run `/speckit-constitution`, whose constitution adopts `AGENTS.md`
  as the service's rules so it stays the single source of truth. With `--agents claude` the `specify init` line
  uses `--integration claude`; with `generic` it takes the agent as a placeholder. The section also notes that
  Spec Kit's scripts need a real `python3` with PyYAML on the PATH, and that the Windows Store `python3` alias
  fails with exit code 9009.
- No public types, HTTP contracts, configuration keys or `template.json` symbols changed; the section uses the
  existing `agents` template conditional.

## v4.1.3 (2026-12-16) — patch

A dependency fix for `--shared-packages`. A solution generated without that option is unchanged.

- **Shared packages:** `--shared-packages` uses `Vercuski.BuildingBlocks.Data` 1.1.1, the release with the
  read/write health check fix. Onion registers its own database health check, so `/health` is unchanged; the other
  `Vercuski.BuildingBlocks.*` packages are unchanged too.
- **Template development:** the Template workflow's Aspire smoke job pulls Docker Hub images through Google's
  public mirror (`mirror.gcr.io`), so the postgres and mysql containers no longer fail on Docker Hub's anonymous
  pull limit (429). Docker falls back to Docker Hub for anything the mirror lacks. Only that job pulls containers.

## v4.1.2 (2026-12-16) — patch

Fixes the Documentation workflow on .NET 11. Generated code is unchanged apart from XML doc comments.

- **Docs build:** DocFX moves from 2.80.1 to 2.82.0. The older DocFX compiles with Roslyn 5.9, older than the
  .NET 11 SDK's 5.12, so the SDK's Razor, ASP.NET Core and validation source generators failed to load and
  `--warningsAsErrors` failed the build. 2.82.0 ships a `net11.0` build with Roslyn 5.12. The `docs.yml` workflow
  notes that `DOCFX_VERSION` must move with the SDK.
- **Docs build:** the Web project is back in the API reference. It had been excluded to work around the same
  problem, while the landing page still linked to it.
- **Doc comments:** fixed the comments DocFX then reported. A stale `<param name="accessor">` is gone from
  `CorrelationIdMiddleware.InvokeAsync`. In `DependencyInjection.cs` and `Worker.cs` the doc comments sit inside
  the `--shared-packages` template blocks, so each generated variant gets a matching comment. A `<see cref>` in
  `ResultExtensionsTests` now uses a fully qualified doc ID. No public types, signatures, HTTP contracts,
  configuration keys or template options changed.

## v4.1.1 (2026-12-16) — patch

- **Connection strings:** each host's `appsettings.json` now has a default connection string for the chosen
  `--database` (PostgreSQL and MySQL ones with a `<password>` placeholder), instead of a SQL Server one for every
  engine. `--database All` keeps SQL Server, which both sides start on. The `ConnectionStrings` section and key
  names are unchanged; `template.json` gains a conditional operation for `**/appsettings*.json` to support this.
- **`--quality-tooling`:** its help text and IDE label now describe what it adds (`coverConfig.xml` for dotCover)
  and no longer mention `SonarqubeAnalysis.bat`, which was removed in v3.0.3. The stale exclude entry for that
  file is gone too. The option's name, type and default are unchanged.
- **Template development:** `.gitattributes` keeps `*.yml` and `*.yaml` LF in every checkout. Template directives
  in YAML are matched as whole lines, and a trailing CR stopped the match, so installing the template from a
  Windows CRLF checkout left a stray `#endif` in the console-only `pipeline.yml`. The committed files were
  already LF, so only working copies change.

## v4.1.0 (2026-12-16) — minor

Adds the opt-in `--agents` option. It is off by default (`--agents none`), so a solution generated without it is the
same as before.

- **Template:** new `agents` option (`--agents`, `none`, `generic` or `claude`, default `none`). `generic` adds
  `AGENTS.md` and `.mcp.json`; `claude` also adds `CLAUDE.md` and up to four Claude Code skills. The content
  follows the other options: hosts, providers, data access, samples, tests, Aspire, shared packages, the analyzers'
  rule table only with `--source-generators`, and a deployment section only with `--ci github`.
- **Verification:** `verify-template.sh` check 10 checks, with `--agents`, that every path the agent files name
  exists in the generated solution, each skill has valid `name` and `description` frontmatter, `CLAUDE.md` names
  exactly the generated skills, the VBB rules appear exactly when the analyzers are on, and nothing points at the
  factory repository; template directives are also looked for in Markdown files. The `Template` workflow adds five
  `--agents` combinations.
- **Docs:** README *Coding agent files* section and the `--agents` option.

## v4.0.0 (2026-12-15) — major

Adds the opt-in `--ci github` option and replaces the sample `SimpleHealthCheck` with a real database health
check. The release is major because `ONIONARCH.Infrastructure.HealthChecks.SimpleHealthCheck`, a public type, was
removed, and the `/health` response changed shape: its `results` entry is now `DatabaseHealthCheck`, with different
data keys. The health check changes every generated solution; `--ci none` (the default) adds nothing else.

- **Breaking:** `SimpleHealthCheck` is gone. Code that referenced it, or clients that read its entry or data from
  `/health`, need to move to `DatabaseHealthCheck`. Because the new check reflects real database state, `/health`
  now returns 503 whenever either database is unreachable, so check any probe or load balancer that relies on it.
- **Template:** new `ci` option (`--ci`, `none` or `github`, default `none`). `github` adds
  `.github/workflows/pipeline.yml`, `deploy/docker-compose.yml` and `deploy/README.md`; a solution with no API or
  Web host gets the pipeline's build and tests only, and no `deploy/`. See [CI/CD pipeline](#cicd-pipeline).
- **Health check:** `/health` now reports `DatabaseHealthCheck`, which is healthy only when both the query and the
  command database answer (`SELECT 1` over each side's own provider, or EF Core's `CanConnectAsync` in an
  EF Core-only solution without the shared packages), within 5 seconds. Its data names each side's platform and
  state; connection errors are logged, not returned. It replaces the sample `SimpleHealthCheck`, which reported a
  random status, so this changes every generated solution: `/health` answers 503 while a database is unreachable,
  and the Aspire AppHost now waits on `/health` instead of `/alive`. The check lives in the Persistence layer, which
  now references Microsoft.Extensions.Diagnostics.HealthChecks.
- **Template development:** `verify-template.sh` also checks the generated pipeline with actionlint (that it calls
  only the factory's workflows, at one release, and waits for a health path the app maps) and runs
  `docker compose config` on the compose file; the `Template` workflow adds seven `--ci github` combinations.
- **Template development:** `verify-template.sh` no longer reports false failures under `set -o pipefail`.
  Piping a large build log into `grep -q` could make `echo` fail with SIGPIPE once `grep` found its match, so the
  zero-warnings check and the analyzer check (e.g. "did not report VBB1007") could fail even when the expected
  line was present. Both now pass the log to `grep` as a here-string.

## v3.3.0 (2026-12-15) — minor

Adds the opt-in `--source-generators` option. It is off by default, and with it off the generated output is the
same as v3.2.0. No existing template option, public type, HTTP contract, or configuration key was removed or
renamed.

- **Template:** new `SourceGenerators` option (`--source-generators`, bool, default `false`), also shown in Visual
  Studio's New Project dialog. When it is on, the solution references Vercuski.BuildingBlocks.Generators and
  Vercuski.BuildingBlocks.Analyzers 0.2.0, both development-only. See
  [Source generators and analyzers](#source-generators-and-analyzers).
- **Application:** with the option on, `Sender` is `partial` and dispatches through a `[GenerateDispatch]` method
  instead of reflection and `dynamic`, and `AddRequestHandlers()` is a `[RegisterImplementations]` method instead of
  an assembly scan. `ISender`, the handler and behavior interfaces, lifetimes and behavior order are unchanged;
  sending `null` now throws `ArgumentNullException`.
- **Analyzers:** a new `.editorconfig` sets the rings (`Domain | Infrastructure > Application > Persistence >
  Presentation`) and the namespaces Application and the controllers must not use; `Directory.Build.props`
  references the analyzers in every project but the tests.
- **Tests:** the architecture tests are unchanged and still run.
- **Template development:** `verify-template.sh` checks that the analyzers report a planted violation of each rule,
  and the `Template` workflow runs eight combinations with `--source-generators`, including `--aspire` and
  `--shared-packages`.

## v3.2.0 (2026-12-15) — minor

Adds the opt-in `--shared-packages` option. It is off by default, and with it off the generated output is the
same as v3.1.0. No existing template option, public type, HTTP contract, or configuration key was removed or
renamed.

- **Template:** new `SharedPackages` option (`--shared-packages`, bool, default `false`), also shown in Visual
  Studio's New Project dialog. When it is on, the solution references Vercuski.BuildingBlocks.Domain, AspNetCore
  and Data 0.1.0 and leaves out the code they replace, with its unit tests. See [Shared packages](#shared-packages).
- **Code replaced by the packages:** `Entity`/`IEntity`; the correlation ID accessor and middleware;
  `ApplicationVersion` and its startup log; the `/health` response writer; and `IDatabaseProvider`,
  `DatabaseProviderRegistry`, `ConnectionStringOptions`, and the Dapper connection factories with their
  Application-layer interfaces.
- **Persistence:** with the option on, the provider projects stay and implement the package's
  `IDatabaseProvider`. With EF Core, they also implement the new `IEfCoreDatabaseProvider`
  (`Persistence/Providers`), which adds `ConfigureEfCore` and `SupportsBulkOperations`; it stays in the solution
  because the packages contain no EF Core code.
- **Cross-cutting:** with the option on, `CorrelationIdAccessor` is an injected service, so
  `GlobalExceptionHandler` and the console `Worker` take it in their constructors. With Dapper, connection strings
  are validated when the host starts.
- **Dependencies:** the three `Vercuski.BuildingBlocks.*` packages (0.1.0) are added to
  `Directory.Packages.props`. They are included only when `--shared-packages` is on.
- **Template development:** `verify-template.sh` accepts the `Vercuski.BuildingBlocks` package names in generated
  output, and the `Template` workflow runs five more combinations with `--shared-packages`, including one with
  every option on and `--aspire`.

## v3.1.0 (2026-12-14) — minor

Adds opt-in [Aspire](https://aspire.dev) support. The new option is off by default, and with it off the
generated output is the same as v3.0.3. No existing template option, public type, HTTP contract, or
configuration key was removed or renamed.

- **Template:** new `IncludeAspire` option (`--aspire`, bool, default `false`). When it is on, the
  generated solution gets two more projects, and the API, Web, and Console hosts and their Dockerfiles
  are wired up to them. See [Running with Aspire](#running-with-aspire).
- **AppHost:** new `ONIONARCH.AppHost` project. It starts the database containers (SQL Server,
  PostgreSQL, and/or MySQL 8.4, depending on `--database`, with data volumes) and every generated host
  together, with the Aspire dashboard. `DatabasePlatform` in its `appsettings.json` picks each CQRS
  side's platform and is passed on to the hosts. When both sides use the same platform, they share
  one database. The AppHost is for local development and needs Docker; nothing else depends on it.
- **ServiceDefaults:** new `ONIONARCH.ServiceDefaults` project with a public `AddServiceDefaults()`
  (OpenTelemetry logs, traces, and metrics; service discovery; standard resilience for
  `IHttpClientFactory` clients) and `MapAliveEndpoint()`. Telemetry is exported over OTLP only when
  `OTEL_EXPORTER_OTLP_ENDPOINT` is set.
- **Health:** the web hosts map `/alive`, a liveness endpoint that runs no checks. The AppHost waits
  on it rather than `/health`, because the sample `SimpleHealthCheck` reports a random status.
- **Dependencies:** Aspire hosting packages 17.0.1, `Microsoft.Extensions.Http.Resilience` and
  `Microsoft.Extensions.ServiceDiscovery` 11.1.0, and OpenTelemetry 1.21/1.22 are added to
  `Directory.Packages.props`. They are included only when `--aspire` is on.
- **Tests and CI:** `ServiceDefaultsTests` for the API and Web hosts. The Template workflow builds and
  tests a generated solution with `--aspire` and starts its AppHost in Docker with
  `template/smoke-aspire.sh`.

## v3.0.3 (2026-12-14) — patch

Build, dependency, and test housekeeping. Public types, HTTP contracts, the configuration schema, and
the `dotnet new` template options are unchanged.

- **Build:** package versions are managed centrally in `source/Directory.Packages.props` (Central
  Package Management). The project files no longer carry inline versions, and both Dockerfiles copy
  the new file. Resolved package versions are unchanged.
- **Fix:** the patched `Microsoft.Bcl.Cryptography` reference (GHSA-jhxf-6qff-p2jg) in
  `Persistence.SqlServer` moved out of the EF Core–only block, so SQL Server projects generated with
  Dapper only now get it too.
- **Tests:** `NetArchTest.Rules` is replaced by `NetArchTest.eNhancedEdition`, and the architecture
  tests are updated to match.
- **Cleanup:** `source/SonarqubeAnalysis.bat`, a local helper script, is removed, and `.gitignore`
  ignores the Fody XSD.
- **Template:** the `template.json` description now says .NET 11 (description text only).

## v3.0.2 (2026-12-14) — patch

- **Dependencies:** `Microting.EntityFrameworkCore.MySql` 11.0.0 → 11.0.1 and `Scalar.AspNetCore`
  3.4.4 → 3.5.0.

## v3.0.1 (2026-12-14) — patch

- **Template package:** `Vercuski.OnionArch.Templates.csproj` now targets `net11.0`, matching the
  rest of the solution (it was still on `net10.0` in v3.0.0).
- **Docker:** `.dockerignore` excludes `**/.sonarqube`, so SonarQube analysis output stays out of the
  build context.
- **Docs:** .NET 11 upgrade and v3.0.0 release notes added to this README.

## v3.0.0 (2026-12-10) — major

Moves the solution, and every project the template generates, to .NET 11. Public types, HTTP
contracts, the configuration schema, and the `dotnet new` template options are unchanged, but .NET 10
is no longer supported **(breaking)**.

- **Platform:** every project targets `net11.0`; `net10.0` is dropped rather than multi-targeted
  **(breaking)**. Building needs the .NET 11 SDK, and running needs the .NET 11 runtime.
- **Docker:** the API and Web Dockerfiles use the `aspnet:11.0` and `sdk:11.0` images.
- **CI:** the Build, Documentation, and Template workflows set up .NET `11.0.x`.
- **Dependencies:** major upgrades to EF Core 11 (`11.0.1`), Npgsql and its EF Core provider 11,
  `Microting.EntityFrameworkCore.MySql` 11, EFCore.BulkExtensions 11, `Microsoft.Data.SqlClient` 8,
  MySqlConnector 3, `Microsoft.OpenApi` 3, and `Scalar.AspNetCore` 3. The ASP.NET Core and
  `Microsoft.Extensions` packages move to `11.0.1`, with minor updates to Dapper, MudBlazor,
  `Microsoft.NET.Test.Sdk`, NUnit3TestAdapter, and coverlet.
- **Packages:** `System.Security.Cryptography.Pkcs` is replaced by `Microsoft.Bcl.Cryptography`.
- **Code:** `DatabaseProviderRegistry` builds its dictionary with the C# collection-expression
  `[with(StringComparer.OrdinalIgnoreCase)]` syntax, which needs the .NET 11 compiler. The tests use
  collection expressions as well.

Upgrading from 2.x: install the .NET 11 SDK, change `TargetFramework` to `net11.0` in your projects,
update the package references above, and move any Dockerfiles and CI images to `11.0`.

## v2.0.5 (2026-11-30) — patch

- **Branding:** new template icon (`Documentation/Images/icon.svg`/`icon.png`). The NuGet package now
  carries the icon and this README, and Visual Studio's New Project dialog shows the icon via
  `ide.host.json`.

## v2.0.4 (2026-11-30) — patch

- **Packaging:** the template NuGet package now uses a plain `Major.Minor.Patch` version. MinVer's
  pre-release suffix on untagged commits (e.g. `2.0.3-alpha.0.2`) is stripped from the `.nupkg` only;
  the solution's assemblies keep the full MinVer version.
- **Docs:** release history added to this README.

## v2.0.3 (2026-11-30) — patch

- **Tests:** large expansion of the test suite. New application tests (logging behavior, sample DTOs,
  EF Core and Dapper sample handlers), persistence tests (EF Core contexts, Dapper repositories,
  connection factories, registration, and the SQL Server, PostgreSQL, and MySQL providers), and
  presentation tests (API controllers and `ResultExtensions`, the console `Worker`, and the Blazor
  components via bUnit, plus a Web host integration test). Shared test support adds an in-memory
  SQLite provider and a capturing logger.
- **Coverage:** every `dotnet test` run now collects coverage with coverlet in OpenCover format, written
  to `CoverageReports/` under the test project (configured by `coverage.runsettings`). The test project
  references every production project directly so none is left out of the report.
- **Template:** optional-feature exclusions in `template.json` now match the production projects.
- **Tooling:** SonarQube analysis scripts updated.

## v2.0.2 (2026-11-22) — patch

- **Persistence:** `DatabaseProviderRegistry` builds its dictionary with an explicit
  `StringComparer.OrdinalIgnoreCase` constructor (formatting only, no behavior change).
- **Docs:** the Presentation.Web project is excluded from the DocFX API documentation.

## v2.0.1 (2026-11-22) — patch

- **Releases:** automatic SemVer tagging. After a successful build on `main`, the `Tag release` job has
  Claude classify the commits since the last tag and push the new tag (see
  [Cutting a release](#cutting-a-release)). The job runs through the Claude Code CLI and validates its
  structured output.
- **Versioning:** the `dotnet new` template package imports `source/Directory.Build.props` through
  `template/Directory.Build.props`, so its package version matches the solution's.
- **Fix:** the health check response write now honors `RequestAborted`, so it stops when the client
  disconnects.
- **Tests:** architecture tests use `.Count != 0` in place of `.Any()` (same behavior).

## v2.0.0 (2026-10-25) — major

The first tagged release. It covers the July–October 2026 rework of the template. Breaking changes
from 1.x are marked **(breaking)**.

- **Platform:** .NET 10 and current package versions throughout.
- **CQRS:** MediatR replaced by an in-house dispatcher (`ISender`, `IQueryHandler<,>`,
  `ICommandHandler<,>`, `IPipelineBehavior<,>`) **(breaking)**. Handlers return `Result<T>`, mapped to
  HTTP responses by `ResultExtensions`. Handlers no longer log or catch exceptions; the centralized
  `GlobalExceptionHandler` and a logging pipeline behavior handle that.
- **Application layer:** decoupled from EF Core, Dapper, and raw SQL through abstractions (DbContext
  interfaces, repository ports, `IUnitOfWork`). Architecture rules enforced with NetArchTest.
- **Persistence:**
  - Split into a provider-agnostic core plus `Persistence.SqlServer`, `Persistence.PostgreSql`, and
    `Persistence.MySql`, registered through `DatabaseProviderRegistry` **(breaking)**.
  - Query and command sides each choose their platform from `DatabasePlatformOptions`, and an
    unregistered platform fails at startup.
  - MySQL/MariaDB support via `Microting.EntityFrameworkCore.MySql` and MySqlConnector, with an
    explicit `DatabasePlatform:MySqlServerVersion`.
  - Bulk writes through `IBulkCommandDbContext` (EFCore.BulkExtensions plus EF Core
    `ExecuteUpdate`/`ExecuteDelete`), with per-provider support reporting.
- **Cross-cutting:** correlation ID middleware, accessor, and logging scope.
- **Configuration:** `SwaggerOptions` removed (Scalar serves the OpenAPI document), and the
  `appsettings.json` logging section renamed from `LogLevel` to `LoggingLevel` **(breaking)**.
- **`dotnet new` template:** the solution doubles as the `onionarch` template, with options for hosts
  (`--api`, `--web`, `--console`), `--database`, `--data-access`, `--samples`, `--tests`, `--docker`,
  and `--quality-tooling`. It opens as a proper solution template in Visual Studio's New Project
  dialog, and CI verifies a matrix of option combinations with `template/verify-template.sh`.
- **Versioning:** MinVer calculates versions from git tags (minimum `2.0`). The version appears in
  `/health`, the OpenAPI document, and startup logs.
- **Documentation:** XML documentation comments across the codebase, with DocFX generating Markdown API
  docs that CI publishes to Vercuski/RepoDocumentation.
- **Tests:** NUnit upgraded, async assertion patterns, and in-memory SQLite bulk-operation tests.

## 1.x (untagged, February 2024 – May 2026)

The original template line, versioned before tags were introduced.

- **2024:** initial Onion Architecture solution with Domain, Application, Infrastructure, Persistence,
  and Presentation (Web, then API) layers. Separate CQRS command and query connections, a sample
  entity and controller, Docker support, options records, health checks, and MassTransit/RabbitMQ
  messaging. A Console host was added in October, and the solution moved to .NET 9 in November.
- **2025:** RabbitMQ and FluentAssertions removed, Swagger replaced with Scalar, Dapper added alongside
  EF Core for data access, SonarQube-driven cleanup, and regular NuGet updates.
- **Early 2026:** upgraded to .NET 10 and C# 12 features.

# Using as a `dotnet new` Template
The solution in `source/` doubles as a `dotnet new` template (`source/.template.config/`), packaged by
`template/Vercuski.OnionArch.Templates.csproj`. Installed templates also appear in Visual Studio's
New Project dialog, where the options below show as checkboxes and a drop-down.

```
dotnet new install source/                    # from a clone, or:
dotnet pack template/Vercuski.OnionArch.Templates.csproj -c Release -o artifacts
dotnet new install artifacts/Vercuski.OnionArch.Templates.<version>.nupkg

dotnet new onionarch -n Acme.Orders --web true --database PostgreSql
```

`-n` replaces `ONIONARCH` everywhere: project and solution names, namespaces, `ProjectKey`, and the
SonarQube project key. Solution GUIDs, `UserSecretsId`s, and development ports are regenerated.

| Option | Values | Default | Controls |
|---|---|---|---|
| `--api` | bool | `true` | Presentation.API host, its architecture and integration tests |
| `--web` | bool | `false` | Presentation.Web host (Blazor + MudBlazor) |
| `--console` | bool | `false` | Presentation.Console worker host |
| `--database`, `-db` | `SqlServer`, `PostgreSql`, `MySql`, `All` | `SqlServer` | Provider projects, their registrations, Dockerfile lines, the `DatabasePlatform` settings, and the hosts' default connection strings |
| `--data-access`, `-da` | `EfCore`, `Dapper`, `Both` | `Both` | The EF Core path (DbContexts, unit of work), the Dapper path (connection factories, repository ports), their provider methods and packages, and the MySQL server-version setting (EF only) |
| `--samples` | bool | `true` | The `SampleEntity` slice: entity, actions for each included path, DTOs, Dapper repositories, `SampleController` |
| `--tests` | bool | `true` | The test project |
| `--docker` | bool | `true` | Dockerfiles, `.dockerignore`, container launch profiles and tooling |
| `--aspire` | bool | `false` | Aspire AppHost and ServiceDefaults projects, see [Running with Aspire](#running-with-aspire) |
| `--shared-packages` | bool | `false` | Cross-cutting code from the Vercuski.BuildingBlocks.* NuGet packages instead of a copy, see [Shared packages](#shared-packages) |
| `--source-generators` | bool | `false` | Request dispatch and handler registration written at compile time, and architecture analyzers, see [Source generators and analyzers](#source-generators-and-analyzers) |
| `--ci` | `none`, `github` | `none` | A GitHub Actions pipeline and a Docker Compose deployment, see [CI/CD pipeline](#cicd-pipeline) |
| `--agents` | `none`, `generic`, `claude` | `none` | Instructions for AI coding agents (`AGENTS.md`, `.mcp.json`; with `claude` also `CLAUDE.md` and skills), see [Coding agent files](#coding-agent-files) |
| `--quality-tooling` | bool | `false` | `coverConfig.xml`, a JetBrains dotCover configuration for local coverage runs; set its paths to your clone |

If no host is selected, the API is included. `--database All` reproduces this repository's full
provider set and leaves the per-side choice to `appsettings.json`.

## Running with Aspire
`--aspire true` adds two projects:

- **AppHost** starts the database in a container and every host in the solution with one command, and shows
  their logs, traces and metrics in the [Aspire](https://aspire.dev) dashboard. It is for local development and needs Docker;
  each host still runs, tests and deploys without it.
- **ServiceDefaults** adds OpenTelemetry to each host, service discovery and resilience for clients created by
  `IHttpClientFactory`, and an `/alive` liveness endpoint for the web hosts. Telemetry is exported only when
  `OTEL_EXPORTER_OTLP_ENDPOINT` is set. The AppHost sets it; in production you can point it at any OTLP collector.

```
dotnet new onionarch -n Acme.Orders --web true --aspire true
dotnet run --project Acme.Orders/Acme.Orders.AppHost
```

The API and Web hosts use HTTPS, so trust the development certificate once (`dotnet dev-certs https --trust`).

`DatabasePlatform` in the AppHost's `appsettings.json` picks the platform of each CQRS side and overrides the
hosts' own setting. With `--database All`, the two sides can use different platforms, and only the servers in use
are started. Data is kept in Docker volumes between runs.

The database starts empty: create the tables yourself, for example with EF Core migrations. The server's port and
password are generated; copy the connection string from a host's environment variables in the dashboard
(`ConnectionStrings__CommandDbConnection`).

The AppHost checks the web hosts on `/health`, which includes the database check, so a host counts as started
only once it can reach both databases.

## Shared packages
By default a generated solution contains all of its code. With `--shared-packages true` the cross-cutting code
that every solution repeats comes from the [Vercuski.BuildingBlocks.*](https://www.nuget.org/packages?q=Vercuski.BuildingBlocks)
NuGet packages instead, so a fix there reaches every solution through a package update:

| Package | Replaces |
|---|---|
| Vercuski.BuildingBlocks.Domain | `Entity` and `IEntity` |
| Vercuski.BuildingBlocks.AspNetCore | the correlation ID accessor and middleware, `ApplicationVersion` and its startup log, and the `/health` response writer |
| Vercuski.BuildingBlocks.Data | `IDatabaseProvider`, `DatabaseProviderRegistry`, `ConnectionStringOptions`, and the Dapper connection factories and their Application-layer interfaces |

The provider projects stay: their providers implement the package's `IDatabaseProvider` and, with EF Core,
`IEfCoreDatabaseProvider`, which adds `ConfigureEfCore` and `SupportsBulkOperations` and stays in the solution
because the packages contain no EF Core code. `CorrelationIdAccessor` is an injected service rather than a static
class, so `GlobalExceptionHandler` and the console `Worker` take it in their constructors. With Dapper, the
connection strings are validated when the host starts. The `/health` response, configuration keys and
`DatabasePlatform` settings are the same either way.

## Source generators and analyzers
With `--source-generators true` the solution references two development-only packages, which add nothing to its
build output:

- **[Vercuski.BuildingBlocks.Generators](https://www.nuget.org/packages/Vercuski.BuildingBlocks.Generators)** writes
  two things at compile time. `Sender` dispatches through a generated table with one route per request type that
  has a handler, instead of `MakeGenericType` and a `dynamic` call for every request, so nothing is looked up by
  reflection and it works with trimming and native AOT. Behaviors still run in registration order, the first
  registered outermost. `AddRequestHandlers()` registers each handler (scoped) from a generated list instead of
  scanning the assembly. A request with no handler, or with two, is reported at compile time.
- **[Vercuski.BuildingBlocks.Analyzers](https://www.nuget.org/packages/Vercuski.BuildingBlocks.Analyzers)**, in every
  project but the tests, reports architecture rule violations as warnings while you type, which
  `TreatWarningsAsErrors` turns into build errors: a ring using an outer ring, Application using EF Core or Dapper,
  controllers using Dapper, handlers and entities that are not sealed or handlers not named `…Handler` (with code
  fixes), and command or query handlers that do not take a command or query port. The rules are set in the
  solution's `.editorconfig`; the [rule reference](https://github.com/Vercuski/SoftwareFactory/blob/main/docs/generators-analyzers.md) lists every rule and setting.

The architecture tests, including the custom handler-port rules, stay. They check the same rules against the
compiled assemblies, which also covers dependencies the analyzers do not see, such as a project or package reference
that no code uses yet, and they run in CI whatever the IDE shows.

## CI/CD pipeline
`--ci github` (off by default; `--ci none` generates exactly what earlier versions did) adds a build and
deployment pipeline that calls the [Software Factory](https://github.com/Vercuski/SoftwareFactory)'s reusable
GitHub Actions workflows:

- **`.github/workflows/pipeline.yml`**: every pull request and push builds with warnings as errors, runs the
  architecture tests and all tests with a coverage report, audits the NuGet packages for known vulnerabilities, runs
  CodeQL, and builds an image of the API (or of the Web host when there is no API; a console-only solution gets the build and tests only) with `dotnet publish -t:PublishContainer`, with an SBOM and a Trivy
  scan. A push to `main` also pushes the image to GitHub Container Registry with provenance attestations and deploys
  it to **staging**; a `v*` tag deploys to staging and then, once a reviewer approves, to **production**. Every
  `uses:` line pins the same factory release (`v1.2.5`), as the comment at the top of the file says.

  The image is built on Microsoft's chiseled image (`aspnet:11.0-resolute-chiseled-extra`, the `container-family`
  line in `pipeline.yml`): only what .NET needs, with ICU and time zone data, and no shell, package manager or
  system tools, so the Trivy scan has far less to flag than on the full `aspnet:11.0` image and the image is about
  140 MB smaller. `docker exec ... sh` does not work in it; remove the line to build on the full image.

  `--codeql false` leaves CodeQL out (it sets `codeql: false` on the `ci` job). CodeQL is free for public
  repositories, but a private repository needs GitHub Advanced Security, without which the scan fails. `--codeql`
  is `true` by default and only matters with `--ci github`; for example
  `dotnet new onionarch -n Acme.Orders --ci github --codeql false`.
- **`deploy/docker-compose.yml`**: the app on port 8080 with its database (SQL Server, PostgreSQL or MySQL, whichever was generated; SQL Server with `--database All`) in a Docker volume. The
  deployment copies it to a Docker host over SSH, waits for `/health`, and starts the previous version again if it
  does not become healthy.
- **`deploy/README.md`**: the GitHub environments, secrets and hosts to set up before the first deployment.

The generated solution still only needs nuget.org: the factory is only referenced by the workflow's `uses:` lines.
See the factory's [delivery pipeline](https://github.com/Vercuski/SoftwareFactory/blob/main/docs/delivery-pipeline.md)
for what each workflow does and how to set up a host.

`/health` includes the database check (`DatabaseHealthCheck`), so the deployment waits until the app can reach
both databases.

## Coding agent files
`--agents` (`none` by default, which generates exactly what earlier versions did) adds instructions for AI coding
agents, written for the options the solution was generated with:

| Value | Adds |
|---|---|
| `generic` | `AGENTS.md`, which Codex, GitHub Copilot, Cursor, Claude Code and most other agents read: the build, test and run commands, the projects and their layers (only the hosts and providers generated), where a new use case, repository method or endpoint goes, naming, testing expectations (with `--tests`) and the definition of done; the VBB rule table with `--source-generators` and a deployment section with `--ci github`. And `.mcp.json`, which starts the Software Factory's MCP server on the solution folder. |
| `claude` | The generic files, `CLAUDE.md` (which imports `AGENTS.md`) and Claude Code skills in `.claude/skills/`: `add-use-case`, `add-endpoint` (with the API host), `add-ef-migration` (with EF Core) and `fix-analyzer-findings` (with `--source-generators`). |

```
dotnet new onionarch -n Acme.Orders --agents claude --source-generators true
```

`.mcp.json` runs `dotnet tool exec Vercuski.Factory.Mcp`, the factory's MCP server, which builds and tests the
solution and explains the architecture rules for the agent; see the factory's
[agent layer](https://github.com/Vercuski/SoftwareFactory/blob/main/docs/agent-layer.md). **That package is not on
nuget.org yet:** until it is published, the agent cannot start the server and falls back to `dotnet build` and
`dotnet test`, as `AGENTS.md` tells it to.

`AGENTS.md` also has an optional section on planning larger features with
[GitHub Spec Kit](https://github.com/github/spec-kit) and the factory's `factory-onion` preset.

## Authoring rules
- The repository stays the reference implementation: every template directive is a comment
  (`//#if`, `<!--#if -->`, `#if` in Dockerfiles), so `source/ONIONARCH.sln` builds and tests as-is.
- The generated solution file comes from `source/.template.config/solution/ONIONARCH.App.sln`, a
  copy of the real solution with conditional blocks, kept separate because Visual Studio rewrites
  `ONIONARCH.sln` on save. When you add or remove a project, update both. Its name deliberately
  differs from `sourceName`: Visual Studio opens `<Name>.App.sln` (found through `primaryOutputs`
  and the `editorTreatAs: solution` tag) and re-saves it under the name chosen in the New Project
  dialog, while `dotnet new` renames it to `<Name>.sln`. A solution named after `sourceName` makes
  Visual Studio stop on a "File Modification Detected" prompt right after creation.
- Where a variant needs *different* code rather than less code, the alternate lives in a `//#else`
  branch on lines prefixed `//~`. They stay comments in the repository and are uncommented in
  generated output (see `SpecialCustomOperations` in `template.json`; the replacement operation must
  not be given an `id`, which leaves it disabled).
- `template/verify-template.sh` generates one option combination and checks that it builds with zero
  warnings, passes its tests, contains no template directives or `ONIONARCH`/`Vercuski` leftovers,
  has valid JSON and database settings that match the generated providers, and that its `.sln`
  matches the projects on disk. The `Template` workflow runs it across a matrix of combinations;
  its all-on case also fails if the template solution drifts from `source/ONIONARCH.sln`. With
  `--source-generators` it also adds a file with one deliberate violation of each architecture rule to the
  Persistence project and checks that the analyzers report every one of them, and nothing in the generated code.
- `template/smoke-aspire.sh` generates a solution with `--aspire true`, starts its AppHost in Docker, and checks
  that every host becomes healthy and that its telemetry reaches the dashboard.

# Documentation

API documentation is generated as Markdown from the XML documentation comments (`///`) with
[DocFX](https://dotnet.github.io/docfx/). The configuration lives in `Documentation/DocFX`.

- On every push to `main`, the `Documentation` workflow (`.github/workflows/docs.yml`) generates the
  pages and publishes them to [Vercuski/RepoDocumentation](https://github.com/Vercuski/RepoDocumentation)
  under a folder named after this repository (`ONIONARCH.Template/`), where GitHub renders them
  directly: a `README.md` landing page (from `Documentation/DocFX/landing-page.md`) and one page per
  namespace and type under `api/`.
- DocFX's Markdown output leaves `<see cref="..."/>` references unresolved, so
  `Documentation/DocFX/PostProcess.cs` (a .NET 11 file-based app) turns them into links. It fails the
  build on any broken link or anchor, and DocFX runs with `--warningsAsErrors`, matching
  `TreatWarningsAsErrors` for code.
- Publishing requires a `DOCS_REPO_TOKEN` secret: a fine-grained personal access token with
  **Contents: Read and write** on `Vercuski/RepoDocumentation` only.
- To generate the same output locally (written to `Documentation/DocFX/_site`):

  ```bash
  dotnet tool install --global docfx
  cd Documentation/DocFX
  docfx metadata docfx.json
  dotnet run PostProcess.cs
  ```
