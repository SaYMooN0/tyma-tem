using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace SessionsService.Core;

public interface ISessions
{
    Task<IReadOnlyList<TestMetric>> TestMetrics(UserId author, CancellationToken ct);
    Task<bool> SetTestMetric(UserId author, Guid testId, bool pilot, decimal? baselineMinutes, CancellationToken ct);
    Task<bool> HasOpenSessions(TestId testId, CancellationToken ct);
    Task<IReadOnlyList<TestId>> MissingCatalogEntries(CancellationToken ct);
    Task FillCatalogEntry(TestId testId, string name, NavigationMode navigation, CancellationToken ct);
    Task<IReadOnlyList<SessionDetails>> List(UserId caller, bool teacher, GroupId? group, TestId? testId,
        DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct);
    Task<ErrOr<SessionDetails>> Find(SessionId sessionId, UserId caller, bool teacher, GroupId? group, CancellationToken ct);
    Task<ErrOr<SessionDetails>> Create(NewSession request, UserId supervisor,
        Func<Task<SessionTest?>> getTest, CancellationToken ct);
    Task<ErrOr<SessionDetails>> Update(SessionId sessionId, UserId supervisor, SessionChanges changes, CancellationToken ct);
    Task<ErrOr<SessionDetails>> Command(SessionId sessionId, UserId supervisor, SessionCommand command, CancellationToken ct);
}