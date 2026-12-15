using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.AspNetCore.Correlation;
//#else
using ONIONARCH.Infrastructure.Correlation;
//#endif
using ONIONARCH.Presentation.Web;
using System.Net;

namespace ONIONARCH.Tests.PresentationTests.Web;

/// <summary>
/// Boots the real ONIONARCH.Presentation.Web host in memory and requests its pages, verifying the
/// Program.cs wiring end to end: the layers register, the middleware pipeline runs, and the Razor
/// components prerender. No page touches the database, so no database server is needed.
/// </summary>
[TestFixture]
public class WebHostIntegrationTests
{
    /// <summary>
    /// Verifies that the home page prerenders through the layout and MudBlazor providers, and that the
    /// correlation ID middleware runs for page requests.
    /// </summary>
    /// <param name="environment">The hosting environment (Production also exercises the HSTS branch).</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestCase("Development")]
    [TestCase("Production")]
    public async Task HomePage_Should_Render_WithACorrelationIdHeader(string environment)
    {
        await using var factory = Factory(environment);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/");
        string html = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(html, Does.Contain("<title>Home</title>"));
            Assert.That(html, Does.Contain("Log Information Test").And.Contain("Log Trace Test"));
            Assert.That(response.Headers.Contains(CorrelationIdMiddleware.HeaderName), Is.True);
        }
    }

    /// <summary>Verifies that the error page renders and shows the failing request's ID.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ErrorPage_Should_Render_WithARequestId()
    {
        await using var factory = Factory("Production");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/Error");
        string html = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(html, Does.Contain("An error occurred while processing your request."));
            Assert.That(html, Does.Contain("Request ID:"));
        }
    }

    /// <summary>Creates a factory for the Web host in the given environment.</summary>
    /// <param name="environment">The hosting environment name.</param>
    /// <returns>The factory; the caller disposes it.</returns>
    private static WebApplicationFactory<WebAssemblyMarker> Factory(string environment) =>
        new WebApplicationFactory<WebAssemblyMarker>().WithWebHostBuilder(builder => builder.UseEnvironment(environment));
}
