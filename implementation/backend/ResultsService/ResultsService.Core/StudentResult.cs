namespace ResultsService.Core;

public sealed record StudentResult(
    ResultSession Session,
    ResultParticipant Participant
);