using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ONIONARCH.Presentation.API;
using System.Net;

namespace ONIONARCH.Tests.PresentationTests.Api;

/// <summary>
/// Boots the real ONIONARCH.Presentation.API host in memory and verifies that it uses the Aspire service
/// defaults. Neither test touches the database.
/// </summary>
[TestFixture]
public class ServiceDefaultsTests
{
    /// <summary>
    /// Verifies that the host logs to OpenTelemetry. This fails if <c>AddServiceDefaults()</c> runs
    /// before <c>AddInfrastructureRegistration()</c>, which clears the logging providers.
    /// </summary>
    [Test]
    public void Host_Should_LogToOpenTelemetry()
    {
        using var factory = new WebApplicationFactory<ApiAssemblyMarker>();

        var providers = factory.Services.GetServices<ILoggerProvider>().Select(provider => provider.GetType().Name);

        Assert.That(providers, Does.Contain("OpenTelemetryLoggerProvider"));
    }

    /// <summary>
    /// Verifies that <c>/alive</c> answers 200 whatever the health checks report.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AliveEndpoint_Should_BeHealthy()
    {
        using var factory = new WebApplicationFactory<ApiAssemblyMarker>();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/alive");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }
}
