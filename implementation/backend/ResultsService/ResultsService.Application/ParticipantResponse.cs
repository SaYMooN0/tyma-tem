using ResultsService.Core;

namespace ResultsService.Application;

internal sealed record ParticipantResponse(
    Guid StudentId,
    string? GroupId,
    int SubmittedAttemptCount,
    string Status,
    AttemptResponse[] Attempts,
    Guid? SelectedAttemptId,
    PublishedGrade? Grade,
    bool Overridden
)
{
    internal static ParticipantResponse From(ResultParticipant participant, bool canShowGrades) {
        var submitted = participant.Attempts.Where(attempt => attempt.FinishedAt is not null).ToArray();
        var included = canShowGrades ? participant.Attempts : submitted;
        var attempts = included.Select(attempt => new AttemptResponse(attempt.Id.Value, attempt.Number, attempt.FinishedAt,
            !canShowGrades ? "Submitted" : attempt.Grade is null ? "Pending" : "Graded",
            canShowGrades ? attempt.Grade : null, canShowGrades ? attempt.QuestionScores : null)).ToArray();
        var selected = canShowGrades ? ResultRules.Select(included, participant.Override) : null;
        var status = attempts.Length == 0 ? "NotTaken" : !canShowGrades ? "Submitted" : selected is null ? "Pending" : "Graded";

        return new ParticipantResponse(participant.Student.Value, participant.GroupId?.Value, submitted.Length, status, attempts,
            selected?.Id.Value, selected?.Grade, canShowGrades && participant.Override is not null);
    }
}