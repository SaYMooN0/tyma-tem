namespace GradingService.Core;

public sealed record PublishedGrade(
    int Version,
    decimal Score,
    decimal MaxScore,
    DateTimeOffset GradedAt
);