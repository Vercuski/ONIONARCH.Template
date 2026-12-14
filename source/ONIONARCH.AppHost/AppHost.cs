// Aspire AppHost: starts the database and every host together for local development, with a dashboard
// for their logs, traces and metrics. It needs Docker (or Podman). Nothing else depends on this
// project: each host still runs, tests and deploys on its own.
using Aspire.Hosting.Dotnet;

var builder = DistributedApplication.CreateBuilder(args);

// The databases this AppHost can start. The data volumes keep their contents between runs.
var databases = new Dictionary<string, Func<IResourceBuilder<IResourceWithConnectionString>>>(StringComparer.OrdinalIgnoreCase)
{
//#if (HasSqlServer)
    ["MSSQL"] = () => builder.AddSqlServer("sqlserver").WithDataVolume().AddDatabase("sqlserver-sample", "sample"),
//#endif
//#if (HasPostgreSql)
    ["PostgreSQL"] = () => builder.AddPostgres("postgres").WithDataVolume().AddDatabase("postgres-sample", "sample"),
//#endif
//#if (HasMySql)
    // Keep the tag in step with any DatabasePlatform:MySqlServerVersion in the hosts' appsettings.json.
    ["MySQL"] = () => builder.AddMySql("mysql").WithImageTag("8.4").WithDataVolume().AddDatabase("mysql-sample", "sample"),
//#endif
};

// DatabasePlatform in this project's appsettings.json picks the platform of each side of the CQRS split,
// and is passed on to every host. When both sides use the same platform they share one database; to
// send reads to a replica, add it here and use it as queryDatabase.
var queryPlatform = GetPlatform("QueryDbPlatform");
var commandPlatform = GetPlatform("CommandDbPlatform");
var commandDatabase = databases[commandPlatform]();
var queryDatabase = string.Equals(queryPlatform, commandPlatform, StringComparison.OrdinalIgnoreCase)
    ? commandDatabase
    : databases[queryPlatform]();

// Web hosts are checked on /alive rather than /health, because the sample SimpleHealthCheck behind
// /health reports a random status. Switch to /health once it is replaced with a real check.
//#if (HasApi)
AddHost("api", "ONIONARCH.Presentation.API").WithHttpHealthCheck("/alive");
//#endif
//#if (HasWeb)
AddHost("web", "ONIONARCH.Presentation.Web").WithHttpHealthCheck("/alive");
//#endif
//#if (HasConsole)
AddHost("console", "ONIONARCH.Presentation.Console");
//#endif

builder.Build().Run();

string GetPlatform(string side)
{
    var platform = builder.Configuration[$"DatabasePlatform:{side}"];
    return platform is not null && databases.ContainsKey(platform)
        ? platform
        : throw new InvalidOperationException(
            $"DatabasePlatform:{side} is '{platform}'. Available platforms: {string.Join(", ", databases.Keys)}.");
}

IResourceBuilder<DotnetProjectResource> AddHost(string name, string project) =>
    builder.AddDotnetProject(name, $"../{project}/{project}.csproj")
        .WithReference(queryDatabase, connectionName: "QueryDbConnection")
        .WithReference(commandDatabase, connectionName: "CommandDbConnection")
        .WithEnvironment("DatabasePlatform__QueryDbPlatform", queryPlatform)
        .WithEnvironment("DatabasePlatform__CommandDbPlatform", commandPlatform)
        .WaitFor(queryDatabase)
        .WaitFor(commandDatabase);
