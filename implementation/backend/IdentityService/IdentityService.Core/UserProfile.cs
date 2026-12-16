using Shared.Domain.Ids;
using Shared.Domain.Users;
using Shared.Domain;

namespace IdentityService.Core;

public sealed record UserProfile(
    UserId Id,
    UserRole Role,
    GroupId? Group,
    PersonName Name
);