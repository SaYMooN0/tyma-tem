using ResultsService.Core;
using Shared.Domain.Ids;

namespace ResultsService.Application;

internal sealed record HistoryResponse(
    Guid SessionId,
    string? SessionName,
    TestId? TestId,
    string? TestName,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    DateTimeOffset? CancelledAt,
    DateTimeOffset? FinishedAt,
    bool Finalized,
    Guid StudentId,
    string? GroupId,
    int SubmittedAttemptCount,
    string Status,
    AttemptResponse[] Attempts,
    Guid? SelectedAttemptId,
    PublishedGrade? Grade,
    bool Overridden,
    bool ResultsVisible
)
{
    internal static HistoryResponse From(StudentResult result, DateTimeOffset now) {
        var session = result.Session;
        var visible = ResultRules.CanShowGrades(session.Visibility, now);
        var participant = ParticipantResponse.From(result.Participant, visible);
        return new(session.Id.Value, session.Name, session.TestId, session.TestName, session.StartsAt, session.EndsAt,
            session.CancelledAt, session.FinishedAt,
            ResultRules.IsFinalized(session.ExpectedSubmissions, session.ReceivedSubmissions),
            participant.StudentId, participant.GroupId, participant.SubmittedAttemptCount, participant.Status,
            participant.Attempts, participant.SelectedAttemptId, participant.Grade, participant.Overridden, visible);
    }
}