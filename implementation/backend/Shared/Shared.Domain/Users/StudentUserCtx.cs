using Shared.Domain.Ids;

namespace Shared.Domain.Users;

public sealed record StudentUserCtx(
    UserId UserId,
    GroupId GroupId
);