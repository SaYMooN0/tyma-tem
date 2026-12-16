using Dapper;
using IdentityService.Core;
using IdentityService.Database;
using Microsoft.Extensions.DependencyInjection;
using Shared.Domain.Ids;
using Shared.Domain.Users;
using Shared.Infrastructure.Postgres;

namespace IdentityService.Tests;

public sealed class ParticipantDirectoryTests
{
    [Test]
    public async Task DirectoryCombinesNamesAndGroupCodesAndResolvesOnlySelectedIds(CancellationToken ct) {
        var connection = Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connection)) Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        var schema = $"identity_test_{Guid.NewGuid():N}";
        await using var database = new PlatformDatabase(connection!, schema);
        await using var services = new ServiceCollection().AddSingleton(database).AddDatabase().BuildServiceProvider();
        try {
            await database.Migrate(services.GetServices<Migration>(), ct);
            await using var db = await database.Open(ct);
            const string seed = """
                INSERT INTO users(user_id, login, password_hash, role, group_id, first_name, last_name, middle_name)
                SELECT gen_random_uuid(), n::text, 'test', 'Student', 'ЭФБО-01-24', 'Борис', 'Иванов', 'Петрович'
                FROM generate_series(1, 25) n;
                INSERT INTO users(user_id, login, password_hash, role, group_id, first_name, last_name, middle_name)
                VALUES (gen_random_uuid(), 'second', 'test', 'Student', 'ЭФБО-02-24', 'Борис', 'Иванов', 'Петрович'),
                       (gen_random_uuid(), 'third', 'test', 'Student', 'ЭФБО-03-25', 'Олег', 'Иванов', 'Петрович'),
                       (gen_random_uuid(), 'teacher', 'test', 'Teacher', NULL, 'Борис', 'Иванов', 'Петрович')
                """;
            await db.ExecuteAsync(new CommandDefinition(seed, cancellationToken: ct));

            var users = services.GetRequiredService<IUserRepository>();
            var groups = await users.SearchGroups("эфбо-0", 1, 1, ct);
            await Assert.That(groups.Total).IsEqualTo(3L);
            var first = groups.Items.Single();
            await Assert.That(first.GroupId.Value).IsEqualTo("ЭФБО-01-24");
            await Assert.That(first.StudentCount).IsEqualTo(25L);
            var next = await users.SearchGroups("24", 2, 1, ct);
            await Assert.That(next.Total).IsEqualTo(2L);
            await Assert.That(next.Items.Single().GroupId.Value).IsEqualTo("ЭФБО-02-24");

            var roster = new DirectoryQuery([], UserRole.Student, first.GroupId, 2, 20);
            var page = await users.Search(roster, ct);
            await Assert.That(page.Total).IsEqualTo(25L);
            await Assert.That(page.Items.Count).IsEqualTo(5);
            var mixed = new DirectoryQuery(["иВАН", "эфбо-02", "бор"], UserRole.Student, null, 1, 10);
            var found = (await users.Search(mixed, ct)).Items.Single();
            await Assert.That(found.Group).IsEqualTo(next.Items.Single().GroupId);
            await Assert.That((await users.Search(mixed with { Group = first.GroupId }, ct)).Total).IsEqualTo(0L);
            await Assert.That((await users.Search(mixed with { Terms = ["%"] }, ct)).Items).IsEmpty();

            var selected = await users.FindUsers([found.Id, found.Id, UserId.Create(Guid.NewGuid())], ct);
            await Assert.That(selected.Single()).IsEqualTo(found);
            var selectedGroups = await users.FindGroups([first.GroupId, first.GroupId], ct);
            await Assert.That(selectedGroups.Single()).IsEqualTo(first);
        }
        finally {
            await using var db = await database.Open(CancellationToken.None);
            await db.ExecuteAsync($"DROP SCHEMA IF EXISTS {schema} CASCADE");
        }
    }
}