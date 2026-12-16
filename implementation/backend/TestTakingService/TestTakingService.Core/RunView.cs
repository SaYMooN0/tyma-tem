namespace TestTakingService.Core;

public sealed record RunView(
    Guid RunId,
    int CurrentPosition,
    int QuestionCount,
    bool AcceptingAnswers,
    bool Paused,
    QuestionView? Question,
    string? JoinCode,
    DateTimeOffset? QuestionDeadline,
    bool AnswerRevealed,
    int? QuestionRemainingSeconds
);