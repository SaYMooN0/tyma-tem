using Npgsql;
using Shared.Domain.Errors;
using Shared.IntegrationEvents;

namespace ResultsService.Database;

public interface IResultsProjection
{
    Task<ErrOrNothing> Apply(
        IntegrationEvent evt, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct);
}