using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace ONIONARCH.ServiceDefaults;

/// <summary>
/// Aspire service defaults shared by every host: OpenTelemetry logs, metrics and traces, and service
/// discovery and resilience for outgoing HTTP calls.
/// </summary>
/// <remarks>
/// The Infrastructure layer already maps <c>/health</c>, so only <c>/alive</c> is added here.
/// </remarks>
public static class ServiceDefaultsExtensions
{
    /// <summary>
    /// Adds the service defaults to a host.
    /// </summary>
    /// <param name="builder">The host builder to register services with.</param>
    /// <returns>The same <paramref name="builder"/>, for chaining.</returns>
    /// <remarks>
    /// Call this after <c>AddInfrastructureRegistration()</c>, which clears the logging providers
    /// registered before it and would remove the OpenTelemetry one.
    /// </remarks>
    public static IHostApplicationBuilder AddServiceDefaults(this IHostApplicationBuilder builder)
    {
        builder.AddOpenTelemetryRegistration();

        builder.Services.AddServiceDiscovery();
        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            // Retries, a circuit breaker and timeouts for every HttpClient created by IHttpClientFactory.
            http.AddStandardResilienceHandler();
            // Lets clients call other Aspire resources by name, e.g. https+http://api.
            http.AddServiceDiscovery();
        });

        return builder;
    }

    /// <summary>
    /// Maps <c>/alive</c>, which runs no checks, so it answers <c>200</c> whenever the process can serve
    /// requests. Use it for liveness probes: a failing dependency must not get the host restarted.
    /// </summary>
    /// <param name="app">The web application to configure.</param>
    /// <returns>The same <paramref name="app"/>, for chaining.</returns>
    public static WebApplication MapAliveEndpoint(this WebApplication app)
    {
        app.MapHealthChecks("/alive", new HealthCheckOptions { Predicate = _ => false });
        return app;
    }

    /// <summary>
    /// Registers OpenTelemetry logs, metrics and traces. They are exported over OTLP only when
    /// <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> is set, which the AppHost does.
    /// </summary>
    /// <param name="builder">The host builder to register services with.</param>
    private static void AddOpenTelemetryRegistration(this IHostApplicationBuilder builder)
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            // Scopes carry the CorrelationId.
            logging.IncludeScopes = true;
        });

        var openTelemetry = builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation())
            .WithTracing(tracing => tracing
                .AddSource(builder.Environment.ApplicationName)
                // Health probes are frequent and would drown out real requests.
                .AddAspNetCoreInstrumentation(options => options.Filter = context =>
                    !context.Request.Path.StartsWithSegments("/health")
                    && !context.Request.Path.StartsWithSegments("/alive"))
                .AddHttpClientInstrumentation());

        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            openTelemetry.UseOtlpExporter();
        }
    }
}
