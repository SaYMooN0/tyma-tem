using System.Text.Json.Serialization;
using System.Text.Json;
using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace Shared.Domain.Serialization;

public sealed class DraftTestIdJsonConverter : JsonConverter<DraftTestId>
{
    public override DraftTestId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String && reader.TryGetGuid(out var id) && DraftTestId.Parse(id) is Ok<DraftTestId> valid
            ? valid.Value
            : throw new JsonException("Invalid draft test ID.");

    public override void Write(Utf8JsonWriter writer, DraftTestId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}