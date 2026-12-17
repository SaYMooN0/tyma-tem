using Dapper;
using SessionsService.Core;
using Shared.Domain.Ids;

namespace SessionsService.Database;

internal sealed partial class PostgresSessions
{
    public async Task<IReadOnlyList<TestMetric>> TestMetrics(UserId author, CancellationToken ct) {
        await using var db = await store.Open(ct);
        var rows = await db.QueryAsync<TestMetric>(new CommandDefinition("""
            WITH assigned AS (
                SELECT version.draft_id,min(s.first_group_at) AS assigned_at
                FROM published_test_settings version
                JOIN sessions s USING(test_version_id)
                WHERE version.author_id=@Author AND s.supervisor_id=@Author AND s.first_group_at IS NOT NULL
                GROUP BY version.draft_id
            )
            SELECT p.test_version_id,p.test_name,p.published_at,p.draft_created_at,a.assigned_at,
                   p.first_question_count AS question_count,p.first_bank_count AS bank_count,p.pilot,p.baseline_minutes
            FROM published_test_settings p LEFT JOIN assigned a USING(draft_id)
            WHERE p.author_id=@Author AND p.first_question_count IS NOT NULL
            ORDER BY p.published_at DESC,p.test_version_id
            """, new { Author = author.Value }, cancellationToken: ct));
        return rows.ToArray();
    }

    public async Task<bool> SetTestMetric(UserId author, Guid testId, bool pilot, decimal? baselineMinutes, CancellationToken ct) {
        await using var db = await store.Open(ct);
        return await db.ExecuteAsync(new CommandDefinition("""
            UPDATE published_test_settings SET pilot=@Pilot,baseline_minutes=@BaselineMinutes
            WHERE author_id=@Author AND test_version_id=@TestId AND first_question_count IS NOT NULL
            """, new { Author = author.Value, TestId = testId, Pilot = pilot, BaselineMinutes = baselineMinutes },
            cancellationToken: ct)) == 1;
    }
}
