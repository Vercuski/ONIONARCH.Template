using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ONIONARCH.Application;

namespace ONIONARCH.Tests.TestSupport;

/// <summary>
/// Builds a service provider with the Application layer registered exactly as a host registers it
/// (<c>AddApplicationRegistration</c>), plus whatever test doubles a test supplies for the ports.
/// Handlers are internal, so tests reach them the way Presentation does: through <c>ISender</c>.
/// </summary>
internal static class ApplicationServices
{
    /// <summary>
    /// Builds the provider.
    /// </summary>
    /// <param name="registerPorts">Registers test doubles for the ports the handlers under test depend on.</param>
    /// <returns>The root service provider, with scope validation on.</returns>
    public static ServiceProvider Build(Action<IServiceCollection> registerPorts)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services.AddLogging();
        builder.AddApplicationRegistration();
        registerPorts(builder.Services);
        return builder.Services.BuildServiceProvider(validateScopes: true);
    }
}
