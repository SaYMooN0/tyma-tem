using Shared.Domain.Ids;

namespace ResultsService.Core;

public sealed record ResultParticipant(
    UserId Student,
    GroupId? GroupId,
    ResultAttempt[] Attempts,
    AttemptId? Override
);