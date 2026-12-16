using ResultsService.Core;
using Shared.Domain.Serialization;
using Shared.Domain.Tests;

namespace ResultsService.Database;

internal sealed class SessionRow
{
    public Guid SessionId { get; init; }
    public string? SessionName { get; init; }
    public Guid? TestVersionId { get; init; }
    public string? TestName { get; init; }
    public Guid[] ParticipantIds { get; init; } = [];
    public DateTime? StartsAt { get; init; }
    public DateTime? EndsAt { get; init; }
    public DateTime? CancelledAt { get; init; }
    public DateTime? FinishedAt { get; init; }
    public string? Visibility { get; init; }
    public int? ExpectedSubmissions { get; init; }
    public int ReceivedSubmissions { get; init; }

    public ResultSession ToSession() => new(Core.SessionId.Create(SessionId), SessionName,
        TestVersionId is { } id ? Shared.Domain.Ids.TestId.Create(id) : null, TestName,
        StartsAt, EndsAt, CancelledAt, FinishedAt, Visibility is null ? null : AppJson.Read<ResultVisibility>(Visibility),
        ExpectedSubmissions, ReceivedSubmissions);
}