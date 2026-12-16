using Npgsql;
using Shared.IntegrationEvents;

namespace TestTakingService.Database;

public interface IRuntimeProjection
{
    Task Apply(IntegrationEvent message, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct);
}