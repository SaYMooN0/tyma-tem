using Shared.Domain.Ids;

namespace ResultsService.Core;

public sealed record ResultAttempt(
    AttemptId Id,
    int? Number,
    DateTimeOffset? FinishedAt,
    PublishedGrade? Grade,
    Dictionary<Guid, decimal?>? QuestionScores = null
);