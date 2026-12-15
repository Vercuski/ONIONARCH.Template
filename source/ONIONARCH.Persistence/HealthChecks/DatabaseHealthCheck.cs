using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
//#if (HasDapper || SharedPackages)
using Microsoft.Extensions.Options;
//#else
//~using Microsoft.EntityFrameworkCore;
//~using Microsoft.Extensions.DependencyInjection;
//~using ONIONARCH.Persistence.Contexts;
//#endif
//#if (!SharedPackages && HasDapper)
using ONIONARCH.Persistence.Options;
using System.Data.Common;
//#endif
//#if (!SharedPackages)
using ONIONARCH.Persistence.Providers;
//#endif
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.Data;
//#endif

namespace ONIONARCH.Persistence.HealthChecks;

/// <summary>
/// Reports whether the application can reach both of its databases: the command (write) database
/// and the query (read) database.
/// </summary>
/// <remarks>
/// <para>
/// Registered by <c>AddPersistenceRegistrations</c> with a 5 second timeout, and reported on
/// <c>/health</c>. The result is <see cref="HealthStatus.Healthy"/> only when both databases answer;
/// if either does not, it is <see cref="HealthStatus.Unhealthy"/>, because the requests that use that
/// side would fail. A deployment that waits for <c>/health</c> therefore waits for the databases too.
/// </para>
/// <para>
//#if (HasDapper || SharedPackages)
/// Each side is probed with its own short-lived connection from that side's
/// <see cref="IDatabaseProvider"/> running <c>SELECT 1</c>, so it works the same with EF Core and
/// Dapper, and with different platforms on the two sides.
//#else
//~/// Each side is probed with its DbContext's <c>Database.CanConnectAsync</c>, in the check's own
//~/// service scope, so a probe never shares a connection with a request.
//#endif
/// </para>
/// <para>
/// Its data names the platform and the state of each side, for example
/// <c>{ "commandEngine": "MSSQL", "commandDatabase": "Reachable", "queryEngine": "MSSQL", "queryDatabase": "Unreachable" }</c>.
/// Connection errors are logged, not returned, because they can reveal server names. A connection
/// string the driver rejects is reported the same way, as unreachable, rather than failing the request.
/// </para>
/// </remarks>
/// <param name="queryDatabaseProvider">The provider of the query database.</param>
/// <param name="commandDatabaseProvider">The provider of the command database.</param>
//#if (HasDapper || SharedPackages)
/// <param name="connectionStringOptions">The query and command connection strings.</param>
//#else
//~/// <param name="services">The check's own scope, which the DbContexts are resolved from.</param>
//#endif
/// <param name="logger">Records why a database could not be reached.</param>
internal sealed class DatabaseHealthCheck(
    IDatabaseProvider queryDatabaseProvider,
    IDatabaseProvider commandDatabaseProvider,
//#if (HasDapper || SharedPackages)
    IOptions<ConnectionStringOptions> connectionStringOptions,
//#else
//~    IServiceProvider services,
//#endif
    ILogger<DatabaseHealthCheck> logger) : IHealthCheck
{
    /// <summary>The name the check is registered under, and reported with on <c>/health</c>.</summary>
    public const string Name = "DatabaseHealthCheck";

    /// <summary>
    /// How long the check may run before it is reported as unhealthy, so an unreachable database
    /// cannot make <c>/health</c> hang until the driver's own connect timeout.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Probes both databases, in parallel, and reports the combined result.
    /// </summary>
    /// <param name="context">Context for the health check registration being evaluated.</param>
    /// <param name="cancellationToken">Cancelled when the check exceeds its registration timeout.</param>
    /// <returns>
    /// <see cref="HealthStatus.Healthy"/> when both databases answer; otherwise the registration's
    /// failure status (<see cref="HealthStatus.Unhealthy"/>).
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// The registration timeout elapsed; the health check service reports it as a timeout.
    /// </exception>
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
//#if (HasDapper || SharedPackages)
        var connectionStrings = connectionStringOptions.Value;
        var command = CanConnectAsync(commandDatabaseProvider, connectionStrings.CommandDbConnection, "command", cancellationToken);
        var query = CanConnectAsync(queryDatabaseProvider, connectionStrings.QueryDbConnection, "query", cancellationToken);
//#else
//~        // A DbContext is not thread-safe, but these are two different contexts.
//~        var command = CanConnectAsync<CommandDbContext>("command", cancellationToken);
//~        var query = CanConnectAsync<QueryDbContext>("query", cancellationToken);
//#endif
        var both = Task.WhenAll(command, query);

        try
        {
            // Database drivers do not all honour cancellation while opening a connection, so stop
            // waiting when the timeout elapses. Each probe still disposes its connection when it ends.
            await both.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Observe the abandoned probes' eventual failure so it is not reported as unobserved.
            _ = both.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            throw;
        }

        var commandReachable = await command;
        var queryReachable = await query;
        var data = new Dictionary<string, object>
        {
            ["commandEngine"] = commandDatabaseProvider.Platform,
            ["commandDatabase"] = commandReachable ? "Reachable" : "Unreachable",
            ["queryEngine"] = queryDatabaseProvider.Platform,
            ["queryDatabase"] = queryReachable ? "Reachable" : "Unreachable",
        };

        return (commandReachable, queryReachable) switch
        {
            (true, true) => HealthCheckResult.Healthy("Both databases are reachable.", data),
            (false, false) => Failed("Neither database is reachable."),
            (false, true) => Failed("The command database is not reachable."),
            (true, false) => Failed("The query database is not reachable."),
        };

        HealthCheckResult Failed(string description) => new(context.Registration.FailureStatus, description, data: data);
    }
//#if (HasDapper || SharedPackages)

    /// <summary>
    /// Opens a new connection, runs <c>SELECT 1</c> (valid on every supported platform), and disposes
    /// it. Any failure other than cancellation, including a connection string the driver rejects, is
    /// logged as a warning.
    /// </summary>
    /// <param name="provider">Creates the connection for the side's platform.</param>
    /// <param name="connectionString">The connection string of the database to probe.</param>
    /// <param name="side">"command" or "query"; used only in the log message.</param>
    /// <param name="cancellationToken">A token that cancels the attempt.</param>
    /// <returns><see langword="true"/> if the query succeeded; otherwise <see langword="false"/>.</returns>
    private async Task<bool> CanConnectAsync(
        IDatabaseProvider provider, string connectionString, string side, CancellationToken cancellationToken)
    {
        try
        {
//#if (SharedPackages)
//~            await using var connection = provider.CreateConnection(connectionString);
//#else
            // Every ADO.NET driver's connection is a DbConnection, which has the asynchronous methods.
            await using var connection = (DbConnection)provider.CreateConnection(connectionString);
//#endif
            await connection.OpenAsync(cancellationToken);
            await using var probe = connection.CreateCommand();
            probe.CommandText = "SELECT 1";
            await probe.ExecuteScalarAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Health check could not reach the {Side} database.", side);
            return false;
        }
    }
//#else

//~    /// <summary>
//~    /// Asks EF Core whether the context's database can be reached. EF Core reports a connection
//~    /// failure as <see langword="false"/>; anything else, including a context that cannot be created
//~    /// from its connection string, is logged as a warning.
//~    /// </summary>
//~    /// <typeparam name="TContext">The context of the side to probe.</typeparam>
//~    /// <param name="side">"command" or "query"; used only in the log message.</param>
//~    /// <param name="cancellationToken">A token that cancels the attempt.</param>
//~    /// <returns><see langword="true"/> if the database answered.</returns>
//~    private async Task<bool> CanConnectAsync<TContext>(string side, CancellationToken cancellationToken)
//~        where TContext : DbContext
//~    {
//~        try
//~        {
//~            if (await services.GetRequiredService<TContext>().Database.CanConnectAsync(cancellationToken))
//~            {
//~                return true;
//~            }
//~
//~            logger.LogWarning("Health check could not reach the {Side} database.", side);
//~            return false;
//~        }
//~        catch (Exception exception) when (exception is not OperationCanceledException)
//~        {
//~            logger.LogWarning(exception, "Health check could not reach the {Side} database.", side);
//~            return false;
//~        }
//~    }
//#endif
}
