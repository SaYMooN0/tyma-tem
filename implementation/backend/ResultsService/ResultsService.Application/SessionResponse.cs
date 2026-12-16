using ResultsService.Core;
using Shared.Domain.Ids;

namespace ResultsService.Application;

internal sealed record SessionResponse(
    Guid SessionId,
    string? SessionName,
    TestId? TestId,
    string? TestName,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    DateTimeOffset? CancelledAt,
    DateTimeOffset? FinishedAt,
    bool Finalized,
    ParticipantResponse[] Participants
)
{
    internal static SessionResponse From(SessionResults result) {
        var session = result.Session;
        return new(session.Id.Value, session.Name, session.TestId, session.TestName, session.StartsAt, session.EndsAt,
            session.CancelledAt, session.FinishedAt,
            ResultRules.IsFinalized(session.ExpectedSubmissions, session.ReceivedSubmissions),
            result.Participants.Select(item => ParticipantResponse.From(item, canShowGrades: true)).ToArray());
    }
}