using System.Text.Json;
using Shared.Domain.Errors;
using Shared.Domain.Serialization;

namespace Shared.IntegrationEvents;

public sealed record EventEnvelope(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    IntegrationEvent Body
)
{
    // PostgreSQL jsonb can reorder properties, including the discriminator.
    private static readonly JsonSerializerOptions EventJson = new(AppJson.Options) {
        AllowOutOfOrderMetadataProperties = true,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    public static string Write(Guid eventId, DateTimeOffset occurredAt, IntegrationEvent body) {
        var json = JsonSerializer.SerializeToNode(body, EventJson)?.AsObject()
            ?? throw new JsonException("Event body must be an object.");
        json.Add("eventId", eventId);
        json.Add("occurredAt", occurredAt);
        return json.ToJsonString(EventJson);
    }

    public static ErrOr<EventEnvelope> ReadMessage(string? json) {
        if (json is not null) {
            try {
                return new Ok<EventEnvelope>(Parse(json));
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException) {
                // The bytes will not change on retry. Do not retain or log the payload here.
            }
        }
        return new Err(ErrKind.Validation, "invalid_kafka_event", "Некорректный формат события Kafka.");
    }

    public static EventEnvelope Parse(string json) {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var id = root.GetProperty("eventId").GetGuid();
        var type = root.GetProperty("eventType").GetString();
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(type))
            throw new JsonException("Invalid Kafka event metadata.");

        var body = root.Deserialize<IntegrationEvent>(EventJson) ?? throw new JsonException("Missing event body.");
        return new(id, type, root.GetProperty("occurredAt").GetDateTimeOffset().ToUniversalTime(), body);
    }
}