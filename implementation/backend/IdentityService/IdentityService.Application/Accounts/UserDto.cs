using IdentityService.Core;
using Shared.Domain.Users;

namespace IdentityService.Application.Accounts;

internal sealed record UserDto(
    Guid UserId,
    string FirstName,
    string LastName,
    string MiddleName,
    UserRole Role,
    string? GroupId
)
{
    public static UserDto From(UserProfile profile) => new(
        profile.Id.Value, profile.Name.FirstName.Value, profile.Name.LastName.Value,
        profile.Name.MiddleName.Value, profile.Role, profile.Group?.Value);
}