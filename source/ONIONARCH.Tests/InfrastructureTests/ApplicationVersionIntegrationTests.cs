using Microsoft.AspNetCore.Mvc.Testing;
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.AspNetCore.Versioning;
//#else
using ONIONARCH.Infrastructure.Versioning;
//#endif
using ONIONARCH.Presentation.API;
using System.Text.Json;

namespace ONIONARCH.Tests.InfrastructureTests;

/// <summary>
/// Boots the real ONIONARCH.Presentation.API host in-memory and verifies the application version is
/// surfaced where callers can see it: the <c>/health</c> response and the OpenAPI document.
/// Neither endpoint touches the database.
/// </summary>
[TestFixture]
public class ApplicationVersionIntegrationTests
{
//#if (SharedPackages)
//~    /// <summary>The version the application registers: the Infrastructure assembly's.</summary>
//~    private static readonly ApplicationVersion Expected = ApplicationVersion.FromAssembly(typeof(ONIONARCH.Infrastructure.DependencyInjection).Assembly);
//#endif
    /// <summary>
    /// Verifies that the <c>/health</c> response body reports the semantic and informational versions.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task HealthEndpoint_Should_ReportApplicationVersion()
    {
        using var factory = new WebApplicationFactory<ApiAssemblyMarker>();
        var client = factory.CreateClient();

        // The sample health check reports a random status, so the HTTP status code varies;
        // the body (including the version) is written either way.
        var response = await client.GetAsync("/health");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.RootElement.GetProperty("version").GetString(),
//#if (SharedPackages)
//~                Is.EqualTo(Expected.SemanticVersion));
//#else
                Is.EqualTo(ApplicationVersion.Current.SemanticVersion));
//#endif
            Assert.That(document.RootElement.GetProperty("informationalVersion").GetString(),
//#if (SharedPackages)
//~                Is.EqualTo(Expected.InformationalVersion));
//#else
                Is.EqualTo(ApplicationVersion.Current.InformationalVersion));
//#endif
        }
    }

    /// <summary>
    /// Verifies that the OpenAPI document's <c>info.version</c> is the application's semantic version.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OpenApiDocument_Should_ReportApplicationVersion()
    {
        using var factory = new WebApplicationFactory<ApiAssemblyMarker>();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        var documentVersion = document.RootElement.GetProperty("info").GetProperty("version").GetString();
//#if (SharedPackages)
//~        Assert.That(documentVersion, Is.EqualTo(Expected.SemanticVersion));
//#else
        Assert.That(documentVersion, Is.EqualTo(ApplicationVersion.Current.SemanticVersion));
//#endif
    }
}
