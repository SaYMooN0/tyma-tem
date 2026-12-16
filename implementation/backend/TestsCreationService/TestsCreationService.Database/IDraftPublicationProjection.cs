using Npgsql;
using Shared.IntegrationEvents;

namespace TestsCreationService.Database;

public interface IDraftPublicationProjection
{
    Task Apply(NpgsqlConnection db, NpgsqlTransaction tx, TestCreated publication, CancellationToken ct);
}