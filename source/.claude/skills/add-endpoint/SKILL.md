---
name: add-endpoint
description: Add an HTTP endpoint (a controller action) to this onion service that sends a request to a use case. Use when asked for a new route or API operation.
---

# Add an endpoint

Endpoints are controller actions in `ONIONARCH.Presentation.API/Controllers/`.
<!--#if (IncludeSamples) -->
`ONIONARCH.Presentation.API/Controllers/SampleController.cs` is the reference.
<!--#endif -->

1. **The use case first.** An action only sends a request; the logic lives in a handler (see the `add-use-case`
   skill).
2. **Controller**: an existing one for the resource, or a new `public class <Resource>Controller(ISender sender) :
   ControllerBase` with `[Route("api/[controller]")]` and `[ApiController]`.
3. **Action**: an `[HttpGet]`, `[HttpPost]`, `[HttpPut]` or `[HttpDelete]` method with a route template and
   constrained parameters, which builds the request (from a DTO's `MapToDomain()` when there is a body), calls
   `await sender.Send(request, cancellationToken)` and returns `result.ToActionResult(this, ...)` (see
   `ONIONARCH.Presentation.API/Extensions/ResultExtensions.cs`).
4. **Keep the controller thin**: no Persistence types, no Dapper, no EF Core, no business rules.
5. **Bodies are DTOs** in `ONIONARCH.Application/Contracts/Dtos/` (`sealed record ...Dto`), not entities.
<!--#if (IncludeTests) -->
6. **Test it** in `ONIONARCH.Tests/PresentationTests/Api/`: each status code the action can return.
<!--#endif -->
7. **Verify** with `dotnet build` and `dotnet test`, or `verify_service`.
