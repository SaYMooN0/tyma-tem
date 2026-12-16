using Shared.Domain.Ids;
using Shared.Domain.Users;
using Shared.Domain;

namespace IdentityService.Core;

public sealed record DirectoryQuery(
    string[] Terms,
    UserRole? Role,
    GroupId? Group,
    int Page,
    int PageSize
);