using System.Text.Json.Serialization;
using Shared.Domain.Tests;

namespace TestTakingService.Core;

public sealed record AttemptView(
    Guid AttemptId,
    Guid SessionId,
    int AttemptNumber,
    NavigationMode Navigation,
    int CurrentPosition,
    int QuestionCount,
    QuestionView[] Questions,
    DateTimeOffset StartedAt,
    DateTimeOffset? Deadline,
    DateTimeOffset? FinishedAt,
    bool AllowAnswerEditing,
    int AnsweredCount,
    DateTimeOffset ServerTime,
    string? MonitoringToken = null,
    [property: JsonIgnore] bool CanMonitor = false,
    bool MonitoringEnabled = true,
    bool ObfuscationEnabled = false,
    DateTimeOffset? QuestionDeadline = null,
    int[]? AnsweredPositions = null,
    bool BlockSuspiciousActions = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] byte[][]? Preload = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] QuestionUnlock? Unlock = null
);