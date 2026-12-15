//#if (SharedPackages && HasEfCore)
//~using Microsoft.EntityFrameworkCore;
//~using Vercuski.BuildingBlocks.Data;

//~namespace ONIONARCH.Persistence.Providers;

//~/// <summary>
//~/// An <see cref="IDatabaseProvider"/> from Vercuski.BuildingBlocks.Data that also configures EF Core.
//~/// The packages contain no EF Core code, so this part stays in the solution: each provider project
//~/// implements it, and the EF Core registrations need it.
//~/// </summary>
//~public interface IEfCoreDatabaseProvider : IDatabaseProvider
//~{
//~    /// <summary>
//~    /// Configures <paramref name="optionsBuilder"/> to use this platform's EF Core provider.
//~    /// </summary>
//~    /// <param name="optionsBuilder">The EF Core options builder to configure.</param>
//~    /// <param name="connectionString">The connection string to use.</param>
//~    void ConfigureEfCore(DbContextOptionsBuilder optionsBuilder, string connectionString);

//~    /// <summary>
//~    /// Gets a value indicating whether the platform supports the EFCore.BulkExtensions operations.
//~    /// </summary>
//~    bool SupportsBulkOperations { get; }
//~}
//#endif
