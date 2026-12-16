using System.Text;
using Shared.Domain.Errors;

namespace IdentityService.Core;

public sealed record NamePart
{
    private NamePart(string value) => Value = value;
    public string Value { get; }

    public static ErrOr<NamePart> Parse(string? value) {
        if (string.IsNullOrEmpty(value) || value.Length > 200)
            return Invalid;

        var letters = 0;
        foreach (Rune rune in value.EnumerateRunes()) {
            if (!Rune.IsLetter(rune) || ++letters > 100)
                return Invalid;
        }

        return new Ok<NamePart>(new NamePart(value));
    }

    private static Err Invalid =>
        new(ErrKind.Validation, "invalid_name", "Поле должно содержать от 1 до 100 букв.");
}