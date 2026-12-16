using Npgsql;
using Shared.Domain.Errors;
using Shared.IntegrationEvents;

namespace GradingService.Database;

public interface IGradingProjection
{
    Task<ErrOrNothing> Apply(
        IntegrationEvent evt, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct);
}