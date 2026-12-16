namespace TestTakingService.Core;

public interface IRuntimePresence
{
    Task TouchPresence(Guid connection, Guid session, Guid student, CancellationToken ct);
    Task Disconnect(Guid connection, CancellationToken ct);
}