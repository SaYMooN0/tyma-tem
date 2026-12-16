namespace TestTakingService.Core;

public sealed record RunInstruction(
    RunAction Action,
    Guid? RunId = null,
    int? Position = null,
    bool? Accepting = null,
    string? RequestKey = null
);