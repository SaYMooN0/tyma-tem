using System.Data;
using System.Text.RegularExpressions;
using Dapper;
using Npgsql;

namespace Shared.Infrastructure.Postgres;

public sealed partial class PlatformDatabase : IAsyncDisposable
{
    private readonly NpgsqlDataSource dataSource;
    private readonly string schema;

    public PlatformDatabase(string connectionString, string schema) {
        if (!SchemaPattern().IsMatch(schema))
            throw new ArgumentException("Invalid database schema.", nameof(schema));
        this.schema = schema;
        var configured = new NpgsqlConnectionStringBuilder(connectionString) { SearchPath = schema };
        dataSource = NpgsqlDataSource.Create(configured.ConnectionString);
        DefaultTypeMap.MatchNamesWithUnderscores = true;
        SqlMapper.AddTypeHandler(new UtcDateTimeOffsetHandler());
    }

    public ValueTask<NpgsqlConnection> Open(CancellationToken ct) =>
        dataSource.OpenConnectionAsync(ct);

    public ValueTask DisposeAsync() => dataSource.DisposeAsync();

    public async Task Migrate(IEnumerable<Migration> migrations, CancellationToken ct) {
        await using var db = await Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        await db.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(hashtext(@Schema), 438210)",
            new { Schema = schema }, tx, cancellationToken: ct));
        await db.ExecuteAsync(new CommandDefinition($"CREATE SCHEMA IF NOT EXISTS \"{schema}\"", transaction: tx,
            cancellationToken: ct));
        await db.ExecuteAsync(new CommandDefinition("""
            CREATE TABLE IF NOT EXISTS migrations (name text PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS outbox (
                sequence bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                event_id uuid UNIQUE NOT NULL,
                event_type text NOT NULL,
                topic text NOT NULL,
                message_key text NOT NULL,
                payload jsonb NOT NULL,
                sent_at timestamptz
            );
            CREATE INDEX IF NOT EXISTS outbox_pending ON outbox (sequence) WHERE sent_at IS NULL;
            CREATE TABLE IF NOT EXISTS handled_events (
                event_id uuid PRIMARY KEY,
                event_type text NOT NULL,
                handled_at timestamptz NOT NULL DEFAULT now()
            );
            """, transaction: tx, cancellationToken: ct));

        foreach (var migration in migrations.OrderBy(m => m.Name, StringComparer.Ordinal)) {
            var exists = await db.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT EXISTS(SELECT 1 FROM migrations WHERE name = @Name)", migration, tx, cancellationToken: ct));
            if (exists) continue;
            await db.ExecuteAsync(new CommandDefinition(migration.Sql, transaction: tx, cancellationToken: ct));
            await db.ExecuteAsync(new CommandDefinition("INSERT INTO migrations(name) VALUES (@Name)", migration, tx,
                cancellationToken: ct));
        }

        await tx.CommitAsync(ct);
    }

    public async Task<bool> IsReady(CancellationToken ct) {
        try {
            await using var db = await Open(ct);
            return await db.ExecuteScalarAsync<int>(new CommandDefinition("SELECT 1", cancellationToken: ct)) == 1;
        }
        catch (NpgsqlException) { return false; }
    }

    [GeneratedRegex(@"\A[a-z][a-z0-9_]{0,62}\z")]
    private static partial Regex SchemaPattern();

    private sealed class UtcDateTimeOffsetHandler : SqlMapper.TypeHandler<DateTimeOffset>
    {
        public override DateTimeOffset Parse(object value) => value switch {
            DateTimeOffset offset => offset.ToUniversalTime(),
            DateTime date when date.Kind == DateTimeKind.Utc => new(date),
            _ => throw new DataException("Expected timestamp with time zone.")
        };

        public override void SetValue(IDbDataParameter parameter, DateTimeOffset value) =>
            parameter.Value = value.UtcDateTime;
    }
}