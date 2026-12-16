using Shared.Domain.Errors;

namespace Shared.Domain.Users;

public sealed record UnauthenticatedUserCtx(Err Error);