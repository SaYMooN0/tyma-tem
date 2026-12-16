using System.Text.Json.Serialization;

namespace Shared.Domain.Tests;

public sealed record Choice(
    Guid Id,
    string? Text,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ContentItem? Block = null
);