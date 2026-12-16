using System.Text.Json.Serialization;

namespace Shared.Domain.Tests;

public sealed record TestContent(
    string? Name = null,
    Question[]? Questions = null,
    QuestionSlot[]? Structure = null,
    TestSettings? Settings = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TestCover? Cover = null
);

public sealed record TestCover(string? Preset = null, FileReference? File = null);