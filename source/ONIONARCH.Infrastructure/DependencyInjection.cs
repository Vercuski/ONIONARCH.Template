using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.AspNetCore.Correlation;
//#else
using ONIONARCH.Infrastructure.Correlation;
//#endif
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.AspNetCore.HealthChecks;
//#else
using ONIONARCH.Infrastructure.HealthChecks;
//#endif
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.AspNetCore.Versioning;
//#else
using ONIONARCH.Infrastructure.Versioning;
//#endif
using System.Reflection;

namespace ONIONARCH.Infrastructure;

/// <summary>
/// Composition-root extensions that register and wire up the Infrastructure layer's
/// cross-cutting services (health checks, logging, correlation IDs, problem details).
/// </summary>
public static class DependencyInjection
{
//#if (SharedPackages)
//~    /// <summary>
//~    /// Maps the <c>/health</c> endpoint, formatting the report with
//~    /// <see cref="HealthCheckResponseWriter.WriteAsync"/>.
//~    /// </summary>
//~    /// <param name="app">The web application to configure.</param>
//~    /// <returns>The same <paramref name="app"/>, for chaining.</returns>
//#else
    /// <summary>
    /// Maps the <c>/health</c> endpoint, formatting the report with
    /// <see cref="HealthCheckConfiguration.WriteResponse"/>.
    /// </summary>
    /// <param name="app">The web application to configure.</param>
    /// <returns>The same <paramref name="app"/>, for chaining.</returns>
//#endif
    public static WebApplication? AddInfrastructureApplicationRegistration(this WebApplication app)
    {
        app.MapHealthChecks("/health", new HealthCheckOptions
        {
//#if (SharedPackages)
//~            ResponseWriter = HealthCheckResponseWriter.WriteAsync
//#else
            ResponseWriter = HealthCheckConfiguration.WriteResponse
//#endif
        });
        return app;
    }

    /// <summary>
    /// Adds <see cref="CorrelationIdMiddleware"/> to the request pipeline.
    /// </summary>
    /// <param name="app">The web application to configure.</param>
    /// <returns>The same <paramref name="app"/>, for chaining.</returns>
    /// <remarks>
    /// Call this before <c>UseExceptionHandler()</c> so the correlation ID is already set when
    /// the global exception handler builds its response.
    /// </remarks>
    public static WebApplication UseCorrelationIdMiddleware(this WebApplication app)
    {
//#if (SharedPackages)
//~        app.UseCorrelationId();
//#else
        app.UseMiddleware<CorrelationIdMiddleware>();
//#endif
        return app;
    }

    /// <summary>
    /// Registers the Infrastructure layer's services: health checks, logging providers,
    /// the singleton <see cref="CorrelationIdAccessor"/>, the singleton <see cref="ApplicationVersion"/>
    /// (plus a hosted service that logs it at startup), and ProblemDetails support.
    /// </summary>
    /// <param name="builder">The host builder to register services with.</param>
    /// <returns>The same <paramref name="builder"/>, for chaining.</returns>
    /// <remarks>
    /// <c>AddProblemDetails()</c> is required when a host pairs <c>AddExceptionHandler&lt;T&gt;()</c>
    /// with the parameterless <c>UseExceptionHandler()</c>; without it the host throws at startup.
    /// </remarks>
    public static IHostApplicationBuilder AddInfrastructureRegistration(this IHostApplicationBuilder builder)
    {
        builder.AddHealthChecksRegistration();
        builder.AddLoggingRegistration();
//#if (SharedPackages)
//~        builder.Services.AddCorrelationId();
//#else
        builder.Services.AddSingleton<CorrelationIdAccessor>();
//#endif
//#if (SharedPackages)
//~        // Every project is versioned from the same git tags, so this assembly's version is the application's.
//~        builder.Services.AddApplicationVersion(typeof(DependencyInjection).Assembly);
//#else
        builder.Services.AddSingleton(ApplicationVersion.Current);
//#endif
//#if (!SharedPackages)
        builder.Services.AddHostedService<ApplicationVersionLogger>();
//#endif
        builder.Services.AddProblemDetails();
        return builder;
    }

    /// <summary>
    /// Registers every concrete <see cref="IHealthCheck"/> implementation found in this assembly,
    /// named after its type and created through <see cref="ActivatorUtilities"/> so it can take
    /// constructor dependencies. Add a class here to report another dependency on <c>/health</c>;
    /// the database check is registered by the Persistence layer.
    /// </summary>
    /// <param name="builder">The host builder to register services with.</param>
    /// <returns>The same <paramref name="builder"/>, for chaining.</returns>
    private static IHostApplicationBuilder AddHealthChecksRegistration(this IHostApplicationBuilder builder)
    {
//#if (SharedPackages)
//~        builder.Services.AddHealthChecks().AddChecksFromAssembly(Assembly.GetExecutingAssembly());
//#else
        var healthCheckBuilder = builder.Services.AddHealthChecks();
        foreach (var healthCheckType in Assembly.GetExecutingAssembly()
            .GetTypes().Where(type => !type.IsAbstract &&
            type.GetInterfaces().Contains(typeof(IHealthCheck))))
        {
            healthCheckBuilder.Add(new HealthCheckRegistration(
                healthCheckType.Name,
                serviceProvider => (IHealthCheck)ActivatorUtilities.CreateInstance(serviceProvider, healthCheckType),
                failureStatus: null,
                tags: null));
        }
//#endif
        return builder;
    }

    /// <summary>
    /// Replaces the default logging providers. Outside Production, a simple console logger with
    /// scopes enabled is added so correlation IDs appear on each line; in Production no provider
    /// is added here, so one must be configured elsewhere for logs to be emitted.
    /// </summary>
    /// <param name="builder">The host builder to register services with.</param>
    /// <returns>The same <paramref name="builder"/>, for chaining.</returns>
    private static IHostApplicationBuilder AddLoggingRegistration(this IHostApplicationBuilder builder)
    {
        builder.Services.AddLogging(config =>
        {
            config.ClearProviders();
            if (!builder.Environment.IsProduction())
            {
                config.AddSimpleConsole(options => options.IncludeScopes = true);
            }
        });
        return builder;
    }
}
