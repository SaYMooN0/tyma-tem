namespace Shared.Domain.Errors;

public union ErrOr<T>(Ok<T>, Err);