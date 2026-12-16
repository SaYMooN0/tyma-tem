using Dapper;
using Npgsql;
using Shared.Domain.Ids;

namespace Shared.Infrastructure.Postgres;

// Serialize session creation and archiving across services before either checks the other.
// Both services use the same Postgres cluster. Commit or rollback releases the lock.
public static class TestVersionLock
{
    public static Task Acquire(NpgsqlConnection db, NpgsqlTransaction tx, TestId id, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(hashtextextended(@Id, 438211))",
            new { Id = id.Value.ToString() }, tx, cancellationToken: ct));
}
