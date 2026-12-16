using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace ResultsService.Core;

public sealed record ResultSession(
    SessionId Id,
    string? Name,
    TestId? TestId,
    string? TestName,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    DateTimeOffset? CancelledAt,
    DateTimeOffset? FinishedAt,
    ResultVisibility? Visibility,
    int? ExpectedSubmissions,
    int ReceivedSubmissions
);