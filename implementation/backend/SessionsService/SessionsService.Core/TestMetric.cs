namespace SessionsService.Core;

public sealed record TestMetric(Guid TestVersionId, string TestName, DateTimeOffset PublishedAt,
    DateTimeOffset? DraftCreatedAt, DateTimeOffset? AssignedAt, int QuestionCount, int BankCount,
    bool Pilot, decimal? BaselineMinutes);
