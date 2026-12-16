using System.Text.Json.Serialization;
using Shared.Domain.Ids;
using Shared.Domain.Tests;
using Shared.IntegrationEvents;

namespace GradingService.Core;

public sealed record GradingSubmission(
    Guid AttemptId,
    Guid SessionId,
    [property: JsonPropertyName("testVersionId")] TestId TestId,
    Guid StudentId,
    Guid SupervisorId,
    int AttemptNumber,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    SubmissionReason Reason,
    SubmittedQuestion[] Questions
)
{
    public static GradingSubmission FromEvent(AttemptFinished submission) => new(
        submission.AttemptId, submission.SessionId, submission.TestId, submission.StudentId, submission.SupervisorId,
        submission.AttemptNumber, submission.StartedAt, submission.FinishedAt, submission.Reason, submission.Questions);
}