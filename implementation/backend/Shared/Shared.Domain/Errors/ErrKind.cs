namespace Shared.Domain.Errors;

public enum ErrKind
{
    InvalidRequest,
    Validation,
    Unauthenticated,
    Forbidden,
    NotFound,
    Conflict,
    Unavailable,
    Gone,
    Throttled,
    Internal
}