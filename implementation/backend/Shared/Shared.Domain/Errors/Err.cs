namespace Shared.Domain.Errors;

public sealed record Err(
    ErrKind Kind,
    string Code,
    string Message,
    IReadOnlyDictionary<string, string[]>? Details = null
)
{
    public static Err Field(string code, string field, string message) =>
        new(ErrKind.Validation, code, message, new Dictionary<string, string[]> { [field] = [message] });
}