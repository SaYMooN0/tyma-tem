using System.Data.Common;
using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace MonitoringService.Core;

public interface IMonitoringProjection
{
    Task UpdateSessionAccess(
        SessionId session, UserId supervisor, long revision, DbTransaction transaction, CancellationToken ct);

    Task<ErrOrNothing> SetAttemptFinished(
        AttemptScope attempt, DateTimeOffset startedAt, DateTimeOffset finishedAt, DateTimeOffset gatherAfter,
        DbTransaction transaction, CancellationToken ct);
}