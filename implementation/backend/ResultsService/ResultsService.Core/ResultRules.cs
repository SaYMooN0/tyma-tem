using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace ResultsService.Core;

public static class ResultRules
{
    public static ResultAttempt? Select(IReadOnlyCollection<ResultAttempt> attempts, AttemptId? selected) {
        var graded = attempts.Where(attempt => attempt.Grade is not null).ToArray();
        return graded.FirstOrDefault(attempt => attempt.Id == selected) ??
            graded.OrderByDescending(attempt => Ratio(attempt.Grade!))
                .ThenBy(attempt => attempt.Number ?? int.MaxValue)
                .ThenBy(attempt => attempt.Id.Value)
                .FirstOrDefault();
    }

    public static bool IsFinalized(int? expected, IEnumerable<ResultAttempt> attempts) =>
        IsFinalized(expected, attempts.Where(attempt => attempt.FinishedAt is not null).Select(attempt => attempt.Id).Distinct().Count());

    public static bool IsFinalized(int? expected, int received) =>
        expected.HasValue && received == expected.Value;

    public static bool CanShowGrades(ResultVisibility? visibility, DateTimeOffset now) =>
        visibility?.Mode == ResultVisibilityMode.Visible ||
        visibility?.Mode == ResultVisibilityMode.VisibleAfterDate &&
        visibility.At is { } opensAt && now >= opensAt;

    private static decimal Ratio(PublishedGrade grade) => grade.MaxScore > 0 ? grade.Score / grade.MaxScore : 0m;
}