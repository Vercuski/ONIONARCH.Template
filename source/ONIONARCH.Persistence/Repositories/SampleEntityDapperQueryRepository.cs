using Dapper;
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.Data;
//#else
using ONIONARCH.Application.Abstractions.ConnectionFactory;
//#endif
using ONIONARCH.Application.Abstractions.Repositories;
using ONIONARCH.Domain.Entities;

namespace ONIONARCH.Persistence.Repositories;

/// <summary>
/// Dapper implementation of <see cref="ISampleEntityDapperQueryRepository"/>, executing
/// parameterized SQL against the <c>SampleTable</c> table in the query database.
/// </summary>
/// <param name="connectionFactory">Creates connections to the query database.</param>
public sealed class SampleEntityDapperQueryRepository(IDbReadOnlyConnectionFactory connectionFactory)
    : ISampleEntityDapperQueryRepository
{
    /// <inheritdoc />
    public async Task<List<SampleEntityDefinition>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        const string sql = "SELECT SampleId, SampleString, SampleBoolean, SampleInt, SampleDecimal FROM SampleTable";
        using var connection = connectionFactory.CreateConnection();
        var command = new CommandDefinition(sql, cancellationToken: cancellationToken);
        var response = await connection.QueryAsync<SampleEntityDefinition>(command);
        return [.. response];
    }

    /// <inheritdoc />
    public async Task<SampleEntityDefinition?> GetByIdAsync(int sampleId, CancellationToken cancellationToken = default)
    {
        const string sql = "SELECT SampleId, SampleString, SampleBoolean, SampleInt, SampleDecimal FROM SampleTable WHERE SampleId = @SampleId";
        using var connection = connectionFactory.CreateConnection();
        var command = new CommandDefinition(sql, new { SampleId = sampleId }, cancellationToken: cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<SampleEntityDefinition>(command);
    }
}
