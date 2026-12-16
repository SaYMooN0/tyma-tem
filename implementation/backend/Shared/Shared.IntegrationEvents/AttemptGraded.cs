namespace Shared.IntegrationEvents;

public sealed record AttemptGraded(
    Guid AttemptId,
    Guid SessionId,
    Guid StudentId,
    int GradeVersion,
    decimal Score,
    decimal MaxScore,
    DateTimeOffset GradedAt,
    Dictionary<Guid, decimal>? QuestionScores = null
) : IntegrationEvent;