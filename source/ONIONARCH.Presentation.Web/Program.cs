// Composition root for the Blazor Server (MudBlazor) web host.
using MudBlazor.Services;
using ONIONARCH.Application;
using ONIONARCH.Infrastructure;
using ONIONARCH.Infrastructure.Exceptions;
using ONIONARCH.Persistence;
//#if (HasMySql)
using ONIONARCH.Persistence.MySql;
//#endif
//#if (HasPostgreSql)
using ONIONARCH.Persistence.PostgreSql;
//#endif
//#if (HasSqlServer)
using ONIONARCH.Persistence.SqlServer;
//#endif
using ONIONARCH.Presentation.Web.Components;
//#if (IncludeAspire)
using ONIONARCH.ServiceDefaults;
//#endif

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.AddApplicationRegistration();
// Database providers this host can run against; DatabasePlatform in appsettings.json picks one
// per CQRS side. Remove a line (and its project reference) to drop that platform.
builder.AddPersistenceRegistrations(providers =>
{
//#if (HasSqlServer)
    providers.AddSqlServer();
//#endif
//#if (HasPostgreSql)
    providers.AddPostgreSql();
//#endif
//#if (HasMySql)
//#if (HasEfCore)
    providers.AddMySql(builder.Configuration);
//#else
//~    providers.AddMySql();
//#endif
//#endif
});
builder.AddInfrastructureRegistration();
//#if (IncludeAspire)
// After AddInfrastructureRegistration(), which clears the logging providers registered before it.
builder.AddServiceDefaults();
//#endif

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddMudServices();

var app = builder.Build();

// Correlation ID middleware must run before the exception handler so error responses carry the ID.
app.UseCorrelationIdMiddleware();
app.UseExceptionHandler();
// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();
app.AddInfrastructureApplicationRegistration();
//#if (IncludeAspire)
app.MapAliveEndpoint();
//#endif
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();
