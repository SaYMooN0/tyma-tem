using IdentityService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Users;

namespace IdentityService.Database;

internal class ProfileRow
{
    public Guid UserId { get; init; }
    public string Role { get; init; } = null!;
    public string? GroupId { get; init; }
    public string FirstName { get; init; } = null!;
    public string LastName { get; init; } = null!;
    public string MiddleName { get; init; } = null!;

    public UserProfile ToProfile() {
        var role = Role switch {
            nameof(UserRole.Teacher) => UserRole.Teacher,
            nameof(UserRole.Student) => UserRole.Student,
            _ => throw InvalidUser()
        };
        GroupId? group = null;
        if (GroupId is not null && !Shared.Domain.Ids.GroupId.TryCreate(GroupId, out group))
            throw InvalidUser();
        if ((role == UserRole.Student) != (group is not null))
            throw InvalidUser();

        return new UserProfile(
            Shared.Domain.Ids.UserId.Create(UserId), role, group,
            new PersonName(
                ReadNamePart(FirstName),
                ReadNamePart(LastName),
                ReadNamePart(MiddleName)));
    }

    private static NamePart ReadNamePart(string value) =>
        NamePart.Parse(value) is Ok<NamePart> name ? name.Value : throw InvalidUser();

    protected static InvalidOperationException InvalidUser() =>
        new("The stored identity does not satisfy the users table contract.");
}