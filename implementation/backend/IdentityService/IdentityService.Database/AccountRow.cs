using IdentityService.Core;
using Shared.Domain.Errors;

namespace IdentityService.Database;

internal sealed class AccountRow : ProfileRow
{
    public string Login { get; init; } = null!;
    public string PasswordHash { get; init; } = null!;

    public UserAccount ToAccount() => LoginName.Parse(Login) is Ok<LoginName> login
        ? new UserAccount(ToProfile(), login.Value, PasswordHash)
        : throw InvalidUser();
}