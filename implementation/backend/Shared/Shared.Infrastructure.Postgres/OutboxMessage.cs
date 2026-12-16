namespace Shared.Infrastructure.Postgres;

public sealed record OutboxMessage(
    Guid EventId,
    string EventType,
    string Topic,
    string MessageKey,
    string Payload
);