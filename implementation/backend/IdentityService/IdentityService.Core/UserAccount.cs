namespace IdentityService.Core;

public sealed record UserAccount(
    UserProfile Profile,
    LoginName Login,
    string PasswordHash
);