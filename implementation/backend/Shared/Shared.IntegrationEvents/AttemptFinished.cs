using Shared.Domain.Ids;
using Shared.Domain.Tests;
using Shared.Domain;

namespace Shared.IntegrationEvents;

public sealed record AttemptFinished(
    Guid AttemptId,
    Guid SessionId,
    TestId TestId,
    Guid StudentId,
    Guid SupervisorId,
    int AttemptNumber,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    SubmissionReason Reason,
    SubmittedQuestion[] Questions
) : IntegrationEvent;