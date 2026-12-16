namespace IdentityService.Application.Accounts;

internal sealed record RegistrationRequest(
    string? Login,
    string? Password,
    string? FirstName,
    string? LastName,
    string? MiddleName,
    string? GroupId,
    string? TeacherSecretCode
);