using System.Security.Cryptography;
using System.Text;
using IdentityService.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Users;
using Shared.WebApplication.Results;
using Shared.WebApplication.Validation;

namespace IdentityService.Application.Accounts;

internal static class AccountEndpoints
{
    public static void MapAccountEndpoints(this WebApplication app) {
        var accounts = app.MapGroup("").AllowAnonymous()
            .WithMetadata(new RequestSizeLimitAttribute(16_384));

        accounts.MapPost("/check-login", CheckLogin);
        accounts.MapPost("/register-student", RegisterStudent);
        accounts.MapPost("/register-teacher", RegisterTeacher);
        accounts.MapPost("/login", Login);
    }

    private sealed record CheckLoginRequest(string? Login);

    private static async Task<IResult> CheckLogin(CheckLoginRequest request, IUserRepository users, CancellationToken ct) {
        var login = LoginName.Parse(request.Login);
        if (login is Err error)
            return ApiError.Result(Err.Field("invalid_login", "login", error.Message));

        if (await users.LoginExists(ReadValid(login), ct))
            return ApiError.Result(IdentityErrors.LoginTaken);

        return ApiSuccess.Ok(new { available = true });
    }

    private static Task<IResult> RegisterStudent(
        RegistrationRequest request,
        IUserRepository users,
        AccountPasswords passwords,
        PlatformTokens tokens,
        CancellationToken ct) =>
        Register(request, UserRole.Student, users, passwords, tokens, ct);

    private static Task<IResult> RegisterTeacher(
        RegistrationRequest request,
        IOptionsMonitor<TeacherRegistrationOptions> options,
        IUserRepository users,
        AccountPasswords passwords,
        PlatformTokens tokens,
        CancellationToken ct) {
        if (!SecretMatches(options.CurrentValue.SecretCode, request.TeacherSecretCode)) {
            const string message = "Неверный код регистрации преподавателя.";
            return Task.FromResult(ApiError.Result(new Err(ErrKind.Forbidden, "invalid_teacher_code", message,
                new Dictionary<string, string[]> { ["teacherSecretCode"] = [message] })));
        }

        return Register(request, UserRole.Teacher, users, passwords, tokens, ct);
    }

    private static async Task<IResult> Register(
        RegistrationRequest request,
        UserRole role,
        IUserRepository users,
        AccountPasswords passwords,
        PlatformTokens tokens,
        CancellationToken ct) {
        var errors = new Dictionary<string, string[]>();
        var login = LoginName.Parse(request.Login);
        AddError(login, "login", errors);

        if (!AccountPasswords.IsValid(request.Password))
            errors["password"] = ["Укажите пароль длиной от 8 до 256 символов."];

        var firstName = NamePart.Parse(request.FirstName);
        var lastName = NamePart.Parse(request.LastName);
        var middleName = NamePart.Parse(request.MiddleName);
        AddError(firstName, "firstName", errors);
        AddError(lastName, "lastName", errors);
        AddError(middleName, "middleName", errors);
        GroupId? group = null;
        if (role == UserRole.Student) {
            var id = GroupId.Parse(request.GroupId);
            AddError(id, "groupId", errors);
            if (id is Ok<GroupId> valid) group = valid.Value;
        }

        if (RequestValidator.ValidateFields(errors, "Проверьте поля регистрации.") is Err validationError)
            return ApiError.Result(validationError);

        var profile = new UserProfile(
            UserId.Create(Guid.NewGuid()), role, group, new PersonName(ReadValid(firstName), ReadValid(lastName), ReadValid(middleName)));
        var validLogin = ReadValid(login);
        var account = new UserAccount(profile, validLogin, passwords.Hash(validLogin, request.Password!));
        var session = Session(profile, tokens);
        if (await users.Register(account, ct) is Err registrationError)
            return ApiError.Result(registrationError);

        return ApiSuccess.Created($"/users/{profile.Id.Value}", session);
    }

    private static async Task<IResult> Login(
        LoginRequest request,
        IUserRepository users,
        AccountPasswords passwords,
        PlatformTokens tokens,
        CancellationToken ct) {
        if (LoginName.Parse(request.Login) is not Ok<LoginName> login || !AccountPasswords.IsValid(request.Password))
            return ApiError.Result(IdentityErrors.InvalidCredentials);

        var lookup = await users.FindByLogin(login.Value, ct);
        var account = lookup is Ok<UserAccount> found ? found.Value : null;
        if (!passwords.Matches(login.Value, account, request.Password) || account is null)
            return ApiError.Result(IdentityErrors.InvalidCredentials);

        return ApiSuccess.Ok(Session(account.Profile, tokens));
    }

    private static AccountSession Session(UserProfile profile, PlatformTokens tokens) =>
        new(tokens.IssueAccess(profile.Id.Value, profile.Role, profile.Group?.Value), UserDto.From(profile));

    private static void AddError<T>(ErrOr<T> parsed, string field, Dictionary<string, string[]> errors) {
        if (parsed is Err error) {
            errors[field] = [error.Message];
        }
    }

    private static T ReadValid<T>(ErrOr<T> parsed) =>
        parsed is Ok<T> success ? success.Value : throw new InvalidOperationException("The registration input was not validated.");

    private static bool SecretMatches(string? configured, string? provided) {
        if (string.IsNullOrWhiteSpace(configured) || string.IsNullOrEmpty(provided))
            return false;

        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(configured)),
            SHA256.HashData(Encoding.UTF8.GetBytes(provided)));
    }
}
