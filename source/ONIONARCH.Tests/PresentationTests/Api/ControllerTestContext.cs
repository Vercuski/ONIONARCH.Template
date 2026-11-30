using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace ONIONARCH.Tests.PresentationTests.Api;

/// <summary>
/// Gives a controller instantiated directly in a unit test the request services MVC normally
/// provides, so helpers such as <see cref="ControllerBase.Problem(string?, string?, int?, string?, string?)"/>
/// (which resolves <c>ProblemDetailsFactory</c>) work without hosting the app.
/// </summary>
internal static class ControllerTestContext
{
    /// <summary>The MVC core services, built once and shared (they are stateless).</summary>
    private static readonly ServiceProvider RequestServices =
        new ServiceCollection().AddLogging().AddMvcCore().Services.BuildServiceProvider();

    /// <summary>
    /// Attaches a fresh <see cref="HttpContext"/> backed by the MVC core services to <paramref name="controller"/>.
    /// </summary>
    /// <typeparam name="TController">The controller type.</typeparam>
    /// <param name="controller">The controller to prepare.</param>
    /// <returns>The same <paramref name="controller"/>, for chaining.</returns>
    public static TController WithHttpContext<TController>(this TController controller) where TController : ControllerBase
    {
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { RequestServices = RequestServices }
        };
        return controller;
    }
}
