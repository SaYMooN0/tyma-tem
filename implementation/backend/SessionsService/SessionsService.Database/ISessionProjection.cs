using Npgsql;
using Shared.IntegrationEvents;

namespace SessionsService.Database;

public interface ISessionProjection
{
    Task ApplyCreated(NpgsqlConnection db, NpgsqlTransaction tx, TestCreated publication, CancellationToken ct);
    Task ApplyFinished(NpgsqlConnection db, NpgsqlTransaction tx, SessionFinished finished, CancellationToken ct);
}