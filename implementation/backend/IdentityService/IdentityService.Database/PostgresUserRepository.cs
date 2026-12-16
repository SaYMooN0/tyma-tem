using System.Data;
using Dapper;
using IdentityService.Core;
using IdentityService.Messaging;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Users;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;

namespace IdentityService.Database;

internal sealed class PostgresUserRepository(PlatformDatabase database) : IUserRepository
{
    private const string ProfileColumns = """
        user_id AS "UserId", role AS "Role", group_id AS "GroupId",
        first_name AS "FirstName", last_name AS "LastName", middle_name AS "MiddleName"
        """;

    public async Task<ErrOrNothing> Register(UserAccount account, CancellationToken ct) {
        const string sql = """
            INSERT INTO users (user_id, login, password_hash, role, group_id, first_name, last_name, middle_name)
            VALUES (@UserId, @Login, @PasswordHash, @Role, @GroupId, @FirstName, @LastName, @MiddleName)
            ON CONFLICT (login) DO NOTHING
            """;

        var profile = account.Profile;
        await using var connection = await database.Open(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var inserted = await connection.ExecuteAsync(new CommandDefinition(sql, new {
            UserId = profile.Id.Value,
            Login = account.Login.Value,
            account.PasswordHash,
            Role = profile.Role.ToString(),
            GroupId = profile.Group?.Value,
            FirstName = profile.Name.FirstName.Value,
            LastName = profile.Name.LastName.Value,
            MiddleName = profile.Name.MiddleName.Value
        }, transaction, cancellationToken: ct));

        if (inserted == 0) {
            return IdentityErrors.LoginTaken;
        }

        await Outbox.Add(connection, transaction, TopicNames.NewUserAdded,
            profile.Id.Value.ToString(), UserEvents.RegisteredUser(profile), ct);
        await transaction.CommitAsync(ct);
        return new Ok();
    }

    public async Task<bool> LoginExists(LoginName login, CancellationToken ct) {
        const string sql = "SELECT EXISTS (SELECT 1 FROM users WHERE login = @Login)";
        await using var connection = await database.Open(ct);
        return await connection.QuerySingleAsync<bool>(
            new CommandDefinition(sql, new { Login = login.Value }, cancellationToken: ct));
    }

    public async Task<ErrOr<UserAccount>> FindByLogin(LoginName login, CancellationToken ct) {
        var sql = $"""
            SELECT {ProfileColumns}, login AS "Login", password_hash AS "PasswordHash"
            FROM users WHERE login = @Login
            """;

        await using var connection = await database.Open(ct);
        var row = await connection.QuerySingleOrDefaultAsync<AccountRow>(
            new CommandDefinition(sql, new { Login = login.Value }, cancellationToken: ct));

        return row is null
            ? IdentityErrors.InvalidCredentials
            : new Ok<UserAccount>(row.ToAccount());
    }

    public async Task<ErrOr<UserProfile>> FindById(UserId userId, CancellationToken ct) {
        var sql = $"SELECT {ProfileColumns} FROM users WHERE user_id = @UserId";
        await using var connection = await database.Open(ct);
        var row = await connection.QuerySingleOrDefaultAsync<ProfileRow>(new CommandDefinition(
            sql, new { UserId = userId.Value }, cancellationToken: ct));

        return row is null ? IdentityErrors.UserNotFound : new Ok<UserProfile>(row.ToProfile());
    }

    public Task<DirectoryPage<UserProfile>> Search(DirectoryQuery query, CancellationToken ct) {
        const string filter = """
            FROM users
            WHERE (CAST(@Role AS text) IS NULL OR role = @Role)
              AND (CAST(@GroupId AS text) IS NULL OR group_id = @GroupId)
              AND NOT EXISTS (
                  SELECT 1 FROM unnest(@Terms) AS terms(term)
                  WHERE strpos(
                      lower(concat_ws(' ', last_name, first_name, middle_name, group_id) COLLATE "und-x-icu"),
                      lower(term COLLATE "und-x-icu")
                  ) = 0
              )
            """;

        var sql = $"""
            SELECT count(*) {filter};
            SELECT {ProfileColumns} {filter}
            ORDER BY last_name, first_name, middle_name, user_id
            LIMIT @Limit OFFSET @Offset
            """;

        return ReadPage<ProfileRow, UserProfile>(sql, new {
            Role = query.Role?.ToString(),
            GroupId = query.Group?.Value,
            query.Terms,
            Limit = query.PageSize,
            Offset = (query.Page - 1L) * query.PageSize
        }, row => row.ToProfile(), ct);
    }

    public Task<DirectoryPage<GroupSummary>> SearchGroups(string search, int page, int pageSize, CancellationToken ct) {
        const string filter = "FROM users WHERE role = 'Student' AND strpos(group_id, @Search) > 0";
        const string sql = $"""
            SELECT count(DISTINCT group_id) {filter};
            SELECT group_id AS "Id", count(*) AS "StudentCount" {filter}
            GROUP BY group_id ORDER BY group_id LIMIT @Limit OFFSET @Offset
            """;

        return ReadPage<GroupRow, GroupSummary>(sql, new {
            Search = search.ToUpperInvariant(),
            Limit = pageSize,
            Offset = (page - 1L) * pageSize
        }, row => row.ToSummary(), ct);
    }

    public async Task<IReadOnlyList<UserProfile>> FindUsers(IReadOnlyCollection<UserId> ids, CancellationToken ct) {
        const string sql = $"SELECT {ProfileColumns} FROM users WHERE user_id = ANY(@Ids)";
        await using var connection = await database.Open(ct);
        var command = new CommandDefinition(sql, new { Ids = ids.Select(id => id.Value).ToArray() },
            cancellationToken: ct);
        return (await connection.QueryAsync<ProfileRow>(command)).Select(row => row.ToProfile()).ToArray();
    }

    public async Task<IReadOnlyList<GroupSummary>> FindGroups(IReadOnlyCollection<GroupId> ids, CancellationToken ct) {
        const string sql = """
            SELECT group_id AS "Id", count(*) AS "StudentCount"
            FROM users WHERE role = 'Student' AND group_id = ANY(@Ids) GROUP BY group_id
            """;
        await using var connection = await database.Open(ct);
        var command = new CommandDefinition(sql, new { Ids = ids.Select(id => id.Value).ToArray() },
            cancellationToken: ct);
        return (await connection.QueryAsync<GroupRow>(command)).Select(row => row.ToSummary()).ToArray();
    }

    private async Task<DirectoryPage<T>> ReadPage<TRow, T>(
        string sql, object parameters, Func<TRow, T> convert, CancellationToken ct) {
        await using var connection = await database.Open(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var command = new CommandDefinition(sql, parameters, transaction, cancellationToken: ct);
        using var rows = await connection.QueryMultipleAsync(command);
        var total = await rows.ReadSingleAsync<long>();
        var items = (await rows.ReadAsync<TRow>()).Select(convert).ToArray();
        await transaction.CommitAsync(ct);
        return new DirectoryPage<T>(items, total);
    }

    private sealed record GroupRow(string Id, long StudentCount)
    {
        public GroupSummary ToSummary() => GroupId.TryCreate(Id, out var group)
            ? new GroupSummary(group, StudentCount)
            : throw new InvalidDataException("Invalid group in the users directory.");
    }
}