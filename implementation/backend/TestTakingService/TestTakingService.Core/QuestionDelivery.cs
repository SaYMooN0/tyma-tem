using System.Text.Json;
using System.Text.Json.Serialization;

namespace TestTakingService.Core;

public enum Delivery { Plain, Preload, Key }

public sealed record QuestionUnlock(
    Guid AttemptId,
    int Position,
    byte[] Key,
    JsonElement? Answer,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? ExpectedAnswer = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Explanation = null
);

// Internal fan-out only. Every subscriber receives exactly its own entry.
public sealed record QuestionBroadcast(
    RunView Run,
    DateTimeOffset ServerTime,
    [property: JsonIgnore] IReadOnlyDictionary<Guid, QuestionUnlock> Keys
);
