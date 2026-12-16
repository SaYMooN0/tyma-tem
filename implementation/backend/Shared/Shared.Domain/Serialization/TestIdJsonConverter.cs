using System.Text.Json.Serialization;
using System.Text.Json;
using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace Shared.Domain.Serialization;

public sealed class TestIdJsonConverter : JsonConverter<TestId>
{
    public override TestId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String && reader.TryGetGuid(out var id) && TestId.Parse(id) is Ok<TestId> valid
            ? valid.Value
            : throw new JsonException("Invalid test ID.");

    public override void Write(Utf8JsonWriter writer, TestId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}