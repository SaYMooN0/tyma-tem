using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Shared.Domain.Errors;

namespace Shared.Domain.Ids;

public sealed partial record GroupId
{
    private GroupId(string value) => Value = value;
    public string Value { get; }

    public static ErrOr<GroupId> Parse(string? input) => TryCreate(input, out var group)
        ? new Ok<GroupId>(group)
        : Err.Field("invalid_group_id", "groupId", "Укажите код группы в формате ЭФБО-01-24.");

    public static bool TryCreate(string? input, [NotNullWhen(true)] out GroupId? group) {
        group = null;
        if (input is null || !GroupPattern().IsMatch(input))
            return false;
        group = new(input.ToUpperInvariant());
        return true;
    }

    [GeneratedRegex(@"\A\p{L}{4}-[0-9]{2}-[0-9]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex GroupPattern();
}