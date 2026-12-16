using ResultsService.Core;
using Shared.Domain.Serialization;

namespace ResultsService.Database;

internal sealed class AttemptRow
{
    public Guid AttemptId { get; init; }
    public Guid SessionId { get; init; }
    public Guid StudentId { get; init; }
    public int? AttemptNumber { get; init; }
    public DateTime? FinishedAt { get; init; }
    public int? GradeVersion { get; init; }
    public decimal? Score { get; init; }
    public decimal? MaxScore { get; init; }
    public DateTime? GradedAt { get; init; }
    public string? QuestionScores { get; init; }

    public ResultAttempt ToAttempt() => new(Shared.Domain.Ids.AttemptId.Create(AttemptId), AttemptNumber, FinishedAt,
        GradeVersion is { } version ? new PublishedGrade(version, Score!.Value, MaxScore!.Value, GradedAt!.Value) : null,
        QuestionScores is null ? null : AppJson.Read<Dictionary<Guid, decimal?>>(QuestionScores));
}