using ResultsService.Core;

namespace ResultsService.Application;

internal sealed record AttemptResponse(
    Guid AttemptId,
    int? AttemptNumber,
    DateTimeOffset? FinishedAt,
    string Status,
    PublishedGrade? Grade,
    Dictionary<Guid, decimal?>? QuestionScores
);