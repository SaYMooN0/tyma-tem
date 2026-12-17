using GradingService.Core;
using Shared.Domain.Ids;
using Shared.Domain.Tests.Rules;

namespace GradingService.Application;

internal sealed record GradingResponse(
    Guid AttemptId,
    Guid SessionId,
    Guid StudentId,
    TestId TestId,
    Guid SupervisorId,
    int AttemptNumber,
    int Revision,
    DateTimeOffset FinishedAt,
    GradingQuestionResponse[] Questions,
    PublishedGrade? Grade,
    MonitoringSummary? Monitoring
)
{
    public static GradingResponse From(GradingCard card) {
        var submission = card.Work.Submission;
        var questions = submission.Questions.Select((question, index) => {
            var score = card.Work.Points[index];
            var source = score is null ? null : QuestionScoring.IsManualSubmission(question) ? "Manual" : "Automatic";
            return new GradingQuestionResponse(question.QuestionId, question.Content, question.AnswerPresentation,
                question.Answer, question.ExpectedAnswer, question.Explanation, question.GradingRule, question.MaxScore,
                score, source, question.ContentItems);
        }).ToArray();

        return new(submission.AttemptId, submission.SessionId, submission.StudentId, submission.TestId,
            submission.SupervisorId, submission.AttemptNumber, card.Work.Revision, submission.FinishedAt, questions, card.Work.Grade,
            card.Monitoring);
    }
}