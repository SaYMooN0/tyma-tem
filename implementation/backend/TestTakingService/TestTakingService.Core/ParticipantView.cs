namespace TestTakingService.Core;

public sealed record ParticipantView(
    Guid StudentId,
    bool Connected,
    Guid? AttemptId,
    int AttemptsUsed,
    int SubmittedAttempts,
    bool Eligible
);