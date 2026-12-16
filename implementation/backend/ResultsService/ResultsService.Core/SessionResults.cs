namespace ResultsService.Core;

public sealed record SessionResults(
    ResultSession Session,
    ResultParticipant[] Participants
);