using Shared.Domain.Errors;

namespace Shared.WebApplication.Validation;

public static class RequestValidator
{
    public static ErrOrNothing ValidateFields(IReadOnlyDictionary<string, string[]> errors, string message) {
        if (errors.Count == 0)
            return new Ok();

        return new Err(ErrKind.Validation, "validation_failed", message, errors);
    }
}