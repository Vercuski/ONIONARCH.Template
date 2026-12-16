---
name: add-use-case
description: Add a use case (a command or query with its handler and tests) to this onion service. Use when asked to add a feature, operation or business action.
---

# Add a use case

Read `AGENTS.md` first.
<!--#if (IncludeSamples && HasEfCore) -->
The reference use cases are in `ONIONARCH.Application/Actions/SampleEntityEFCore/`.
<!--#endif -->
<!--#if (IncludeSamples && HasDapper) -->
The Dapper reference use cases are in `ONIONARCH.Application/Actions/SampleEntityDapper/`.
<!--#endif -->

1. **Name it** `<Verb><Entity>` (`CreateInvoice`, `GetSingleInvoice`) and decide: a command changes state, a
   query only reads.
2. **Create** `ONIONARCH.Application/Actions/<Entity>/Commands/<Verb><Entity>.cs` (or `Queries/`), namespace
   `ONIONARCH.Application.Actions.<Entity>.Commands`, with:
   - `public sealed record <Verb><Entity>Request(...) : ICommandRequest<Result<T>>` (query:
     `IQueryRequest<Result<T>>`).
   - `internal sealed class <Verb><Entity>Handler(<port>) : ICommandHandler<<Verb><Entity>Request, Result<T>>`
     (query: `IQueryHandler<...>`) with `public async Task<Result<T>> Handle(<Request> request, CancellationToken
     cancellationToken)`.
3. **Pick the port** for the constructor.
<!--#if (HasEfCore) -->
   EF Core: `ICommandDbContext` or `IBulkCommandDbContext` for a command, `IQueryDbContext` for a query.
<!--#endif -->
<!--#if (HasDapper) -->
   Dapper: an `I<Entity>DapperCommandRepository` for a command, an `I<Entity>DapperQueryRepository` for a query.
<!--#endif -->
   Never a DbContext class, a connection or Dapper directly: Application must not use EF Core or Dapper.
4. **Return a `Result<T>`**: `Result<T>.Success(value)` or a failure for expected outcomes such as "not found";
   exceptions are for bugs.
5. **Do not register the handler**: it is picked up from the assembly.
<!--#if (HasDapper) -->
6. **New Dapper SQL?** Add the method to the repository interface in `ONIONARCH.Application/Abstractions/Repositories/`,
   implement it in `ONIONARCH.Persistence/Repositories/`, and register a new repository in
   `ONIONARCH.Persistence/DependencyInjection.cs`.
<!--#endif -->
<!--#if (HasApi) -->
7. **Expose it** with a controller action (see the `add-endpoint` skill) and a DTO in
   `ONIONARCH.Application/Contracts/Dtos/` that implements `IDomainMapper<TEntity>` when the request carries an
   entity.
<!--#endif -->
<!--#if (IncludeTests && IncludeSamples && HasEfCore) -->
8. **Test it** in `ONIONARCH.Tests/ApplicationTests/` (copy `SampleEntityEFCoreHandlerTests.cs`): success and each
   failure.
<!--#elseif (IncludeTests && IncludeSamples) -->
8. **Test it** in `ONIONARCH.Tests/ApplicationTests/` (copy `SampleEntityDapperHandlerTests.cs`): success and each
   failure.
<!--#elseif (IncludeTests) -->
8. **Test it** in `ONIONARCH.Tests/ApplicationTests/`: success and each failure.
<!--#endif -->
<!--#if (SourceGenerators) -->
9. **Verify**: `dotnet build` (0 warnings, no VBB findings) and `dotnet test`, or the `factory` MCP server's
   `verify_service`. Fix findings with the `fix-analyzer-findings` skill.
<!--#else -->
9. **Verify**: `dotnet build` (0 warnings) and `dotnet test`, or the `factory` MCP server's `verify_service`.
<!--#endif -->
