using Shared.Domain.Errors;

namespace IdentityService.Core;

public sealed record LoginName
{
    private LoginName(string value) => Value = value;
    public string Value { get; }

    public static ErrOr<LoginName> Parse(string? value) {
        var trimmed = value?.Trim();
        if (trimmed is null || trimmed.Length is < 1 or > 100 || trimmed.Any(char.IsControl))
            return Invalid;

        try {
            var canonical = trimmed.Normalize().ToLowerInvariant().Normalize();
            return canonical.Length <= 100 ? new Ok<LoginName>(new LoginName(canonical)) : Invalid;
        }
        catch (ArgumentException) {
            return Invalid;
        }
    }

    private static Err Invalid =>
        new(ErrKind.Validation, "invalid_login", "Укажите логин длиной от 1 до 100 символов.");
}