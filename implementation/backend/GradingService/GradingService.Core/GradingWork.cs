using Shared.Domain.Errors;
using Shared.Domain.Tests;
using Shared.Domain.Tests.Rules;

namespace GradingService.Core;

public sealed record GradingWork(
    GradingSubmission Submission,
    decimal?[] Points,
    PublishedGrade? Grade
)
{
    public static GradingWork Create(GradingSubmission submission, DateTimeOffset now) {
        var points = submission.Questions.Select(QuestionScoring.InitialScore).ToArray();
        return new GradingWork(submission, points, Publish(submission.Questions, points, 1, now));
    }

    public ErrOr<GradingWork> Apply(IReadOnlyCollection<ManualGrade> grades, DateTimeOffset now) {
        if (grades.Count == 0) {
            return GradingErrors.InvalidGrades("Укажите хотя бы один ручной балл.");
        }

        var index = Submission.Questions
            .Select((question, position) => (question.QuestionId, position))
            .ToDictionary(item => item.QuestionId, item => item.position);

        var points = Points.ToArray();
        var seen = new HashSet<Guid>();
        Dictionary<string, string[]> errors = [];
        var gradeIndex = 0;
        foreach (var grade in grades) {
            var path = $"questionGrades[{gradeIndex++}]";
            if (!seen.Add(grade.QuestionId) || !index.TryGetValue(grade.QuestionId, out var position)) {
                errors[$"{path}.questionId"] = ["Укажите вопрос этой попытки без повторов."];
                continue;
            }

            var question = Submission.Questions[position];
            if (!QuestionScoring.IsManualSubmission(question) || grade.Score < 0m || grade.Score > question.MaxScore) {
                errors[$"{path}.score"] = ["Выберите вопрос для ручной проверки и балл в пределах максимума."];
                continue;
            }

            points[position] = grade.Score;
        }

        if (errors.Count > 0) return new Err(ErrKind.Validation, "invalid_question_grades", "Проверьте баллы.", errors);
        if (points.SequenceEqual(Points)) {
            return new Ok<GradingWork>(this);
        }

        var gradeVersion = checked((Grade?.Version ?? 0) + 1);
        var gradeAfterReview = Publish(Submission.Questions, points, gradeVersion, now);
        return new Ok<GradingWork>(new GradingWork(Submission, points, gradeAfterReview));
    }

    private static PublishedGrade? Publish(
        SubmittedQuestion[] questions, decimal?[] points, int version, DateTimeOffset now) =>
        points.All(point => point.HasValue)
            ? new PublishedGrade(version, points.Sum(point => point.GetValueOrDefault()),
                questions.Sum(question => question.MaxScore), now)
            : null;
}