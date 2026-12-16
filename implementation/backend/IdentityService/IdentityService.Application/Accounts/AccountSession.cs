namespace IdentityService.Application.Accounts;

internal sealed record AccountSession(
    string Token,
    UserDto User
);