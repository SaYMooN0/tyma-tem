using System.Buffers.Binary;
using System.Security.Cryptography;
using Dapper;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests;
using Shared.Domain.Users;
using Shared.IntegrationEvents;
using TestTakingService.Core;

namespace TestTakingService.Database;

internal sealed partial class PostgresRuntime
{
    private sealed record BatchRow(Guid BatchId, Guid TestVersionId, int Count);

    private async Task<VariantSnapshot> TakeVariant(NpgsqlConnection db, NpgsqlTransaction tx, Guid version, Guid fallbackBatch,
        CancellationToken ct, int fallbackCount = 3) {
        var free = await TakeFree(db, tx, version, ct);
        if (free is not null) return free;

        // Only empty pools need the version lock. Students claiming available variants use row locks with SKIP LOCKED.
        await LockVersion(db, tx, version, ct);
        free = await TakeFree(db, tx, version, ct);
        if (free is not null) return free;

        var response = await storage.Generate(TestId.Create(version), fallbackBatch, fallbackCount, ct);
        await SavePool(db, tx, version, response.Variants.Skip(1).ToArray(), ct);
        return response.Variants[0];
    }

    private static async Task<VariantSnapshot?> TakeFree(NpgsqlConnection db, NpgsqlTransaction tx, Guid version, CancellationToken ct) {
        var json = await db.QuerySingleOrDefaultAsync<string>(new CommandDefinition("""
            DELETE FROM pooled_variants WHERE variant_id=(
                SELECT variant_id FROM pooled_variants WHERE test_version_id=@Version ORDER BY variant_id
                LIMIT 1 FOR UPDATE SKIP LOCKED
            ) RETURNING snapshot::text
            """, new { Version = version }, tx, cancellationToken: ct));
        return json is null ? null : AppJson.Read<VariantSnapshot>(json);
    }

    public async Task PlanPool(CancellationToken ct) {
        await using var db = await store.Open(ct);
        var now = time.GetUtcNow();
        var versions = await db.QueryAsync<Guid>(new CommandDefinition("""
            SELECT DISTINCT r.test_version_id FROM session_runtime r JOIN runtime_tests t USING(test_version_id)
            WHERE r.prepared_revision>0 AND r.prepared_revision>=r.details_revision
              AND r.finished_at IS NULL AND r.cancelled_at IS NULL AND (r.ends_at IS NULL OR r.ends_at>@Now)
              AND (r.starts_at IS NULL OR r.starts_at<=@Horizon)
            """, new { Now = now, Horizon = now + TimeSpan.FromMinutes(2) }, cancellationToken: ct));
        foreach (var version in versions) {
            await using var tx = await db.BeginTransactionAsync(ct);
            await LockVersion(db, tx, version, ct);
            var needed = await db.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT coalesce(sum(CASE WHEN t.settings->>'navigation'='SharedAndControlled'
                     THEN CASE WHEN r.active_run IS NULL THEN 1 ELSE 0 END
                     ELSE (SELECT count(*) FROM participants p WHERE p.session_id=r.session_id AND p.eligible
                            AND (r.max_attempts IS NULL OR p.attempts_used<r.max_attempts)) END),0)::int
                FROM session_runtime r JOIN runtime_tests t USING(test_version_id)
                WHERE r.test_version_id=@Version AND r.prepared_revision>0 AND r.prepared_revision>=r.details_revision
                  AND r.finished_at IS NULL AND r.cancelled_at IS NULL AND (r.ends_at IS NULL OR r.ends_at>@Now)
                  AND (r.starts_at IS NULL OR r.starts_at<=@Horizon)
                """, new { Version = version, Now = now, Horizon = now + TimeSpan.FromMinutes(2) }, tx, cancellationToken: ct));
            var existing = await db.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT (SELECT count(*) FROM pooled_variants WHERE test_version_id=@Version)::int
                    + coalesce((SELECT sum(count)::int FROM variant_batches WHERE test_version_id=@Version AND applied_at IS NULL),0)
                """, new { Version = version }, tx, cancellationToken: ct));
            var plans = PoolRules.Plan(needed - existing);
            if (plans.Length > 0)
                await db.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO variant_batches(batch_id,test_version_id,count)
                    SELECT batch_id,@Version,count FROM unnest(@BatchIds::uuid[],@Counts::int[]) AS b(batch_id,count)
                    """, new { Version = version, BatchIds = plans.Select(_ => Guid.NewGuid()).ToArray(), Counts = plans },
                    tx, cancellationToken: ct));
            await tx.CommitAsync(ct);
        }
    }

    public async Task<bool> FillOneBatch(CancellationToken ct) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var batch = await db.QuerySingleOrDefaultAsync<BatchRow>(new CommandDefinition("""
            SELECT batch_id,test_version_id,count FROM variant_batches
            WHERE applied_at IS NULL AND next_try_at<=now()
            ORDER BY created_at,batch_id LIMIT 1 FOR UPDATE SKIP LOCKED
            """, transaction: tx, cancellationToken: ct));
        if (batch is null) return false;

        try {
            var response = await storage.Generate(TestId.Create(batch.TestVersionId), batch.BatchId, batch.Count, ct);
            await SavePool(db, tx, batch.TestVersionId, response.Variants, ct);
            await db.ExecuteAsync(new CommandDefinition("UPDATE variant_batches SET applied_at=now() WHERE batch_id=@BatchId",
                batch, tx, cancellationToken: ct));
        }
        catch (Exception ex) when (IsStorageUnavailable(ex, ct)) {
            await db.ExecuteAsync(new CommandDefinition("""
                UPDATE variant_batches SET next_try_at=now()+interval '3 seconds' WHERE batch_id=@BatchId
                """, batch, tx, cancellationToken: ct));
        }
        await tx.CommitAsync(ct);
        return true;
    }

    public async Task DeleteUnusedPools(CancellationToken ct) {
        await using var db = await store.Open(ct);
        var now = time.GetUtcNow();
        var versions = await db.QueryAsync<Guid>(new CommandDefinition("""
            SELECT DISTINCT test_version_id FROM pooled_variants p
            WHERE NOT EXISTS (SELECT 1 FROM session_runtime r WHERE r.test_version_id=p.test_version_id
                AND r.finished_at IS NULL AND r.cancelled_at IS NULL AND (r.ends_at IS NULL OR r.ends_at>@Now))
            UNION
            SELECT DISTINCT test_version_id FROM variant_batches b WHERE applied_at IS NULL
                AND NOT EXISTS (SELECT 1 FROM session_runtime r WHERE r.test_version_id=b.test_version_id
                AND r.finished_at IS NULL AND r.cancelled_at IS NULL AND (r.ends_at IS NULL OR r.ends_at>@Now))
            """, new { Now = now }, cancellationToken: ct));
        foreach (var version in versions) {
            await using var tx = await db.BeginTransactionAsync(ct);
            await LockVersion(db, tx, version, ct);
            await db.ExecuteAsync(new CommandDefinition("""
                DELETE FROM pooled_variants WHERE test_version_id=@Version
                AND NOT EXISTS (SELECT 1 FROM session_runtime r WHERE r.test_version_id=@Version
                    AND r.finished_at IS NULL AND r.cancelled_at IS NULL AND (r.ends_at IS NULL OR r.ends_at>@Now));
                DELETE FROM variant_batches WHERE test_version_id=@Version AND applied_at IS NULL
                AND NOT EXISTS (SELECT 1 FROM session_runtime r WHERE r.test_version_id=@Version
                    AND r.finished_at IS NULL AND r.cancelled_at IS NULL AND (r.ends_at IS NULL OR r.ends_at>@Now))
                """, new { Version = version, Now = now }, tx, cancellationToken: ct));
            await tx.CommitAsync(ct);
        }
    }

    private static Task SavePool(NpgsqlConnection db, NpgsqlTransaction tx, Guid version, VariantSnapshot[] variants,
        CancellationToken ct) => variants.Length == 0 ? Task.CompletedTask : db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO pooled_variants(variant_id,test_version_id,snapshot)
            SELECT variant_id,@Version,CAST(snapshot AS jsonb) FROM unnest(@Ids::uuid[],@Snapshots::text[]) AS v(variant_id,snapshot)
            ON CONFLICT(variant_id) DO NOTHING
            """, new {
            Version = version,
            Ids = variants.Select(v => v.VariantId).ToArray(),
            Snapshots = variants.Select(AppJson.Write).ToArray()
        }, tx, cancellationToken: ct));

    private static Task LockVersion(NpgsqlConnection db, NpgsqlTransaction tx, Guid version, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(hashtext(@Key), 438212)",
            new { Key = version.ToString() }, tx, cancellationToken: ct));

    private static Guid StableRequestId(Guid session, Guid caller, int number, bool managed) {
        Span<byte> data = stackalloc byte[37];
        session.TryWriteBytes(data[..16]);
        caller.TryWriteBytes(data[16..32]);
        BinaryPrimitives.WriteInt32LittleEndian(data[32..36], number);
        data[36] = managed ? (byte)1 : (byte)0;
        return new Guid(SHA256.HashData(data).AsSpan(0, 16));
    }

    private static bool IsStorageUnavailable(Exception exception, CancellationToken ct) =>
        !ct.IsCancellationRequested && exception is HttpRequestException or TaskCanceledException;
}