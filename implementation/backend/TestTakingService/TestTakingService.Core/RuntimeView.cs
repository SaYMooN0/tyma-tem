using Shared.Domain.Tests;

namespace TestTakingService.Core;

public sealed record RuntimeView(
    Guid SessionId,
    RuntimeStatus Status,
    long StateVersion,
    NavigationMode? Navigation,
    ParticipantView[] Participants,
    RunView? Run,
    Guid? ActiveAttemptId,
    int? RemainingAttempts,
    bool CanStart,
    bool Admitted,
    int ConnectedStudentCount,
    DateTimeOffset ServerTime,
    int? AttemptDurationSeconds,
    int AssignmentRevision,
    int? CompletedStudentCount = null,
    int? AnsweredStudentCount = null
);