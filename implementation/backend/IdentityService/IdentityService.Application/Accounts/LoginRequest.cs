namespace IdentityService.Application.Accounts;

internal sealed record LoginRequest(
    string? Login,
    string? Password
);