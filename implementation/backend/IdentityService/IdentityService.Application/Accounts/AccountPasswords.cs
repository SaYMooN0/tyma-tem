using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using IdentityService.Core;
using Microsoft.AspNetCore.Identity;

namespace IdentityService.Application.Accounts;

internal sealed class AccountPasswords(IPasswordHasher<string> hasher)
{
    private readonly string dummyHash = hasher.HashPassword(
        string.Empty, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

    public static bool IsValid([NotNullWhen(true)] string? password) =>
        password is { Length: >= 8 and <= 256 } && !string.IsNullOrWhiteSpace(password);

    public string Hash(LoginName login, string password) => hasher.HashPassword(login.Value, password);

    public bool Matches(LoginName login, UserAccount? account, string password) {
        var result = hasher.VerifyHashedPassword(login.Value, account?.PasswordHash ?? dummyHash, password);
        return account is not null && result != PasswordVerificationResult.Failed;
    }
}