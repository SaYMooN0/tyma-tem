using Shared.Domain.Errors;

namespace IdentityService.Core;

public static class IdentityErrors
{
    private const string LoginTakenMessage = "Этот логин уже зарегистрирован.";

    public static Err LoginTaken => new(ErrKind.Conflict, "login_taken", LoginTakenMessage,
        new Dictionary<string, string[]> { ["login"] = [LoginTakenMessage] });

    public static Err InvalidCredentials =>
        new(ErrKind.Unauthenticated, "invalid_credentials", "Неверный логин или пароль.");

    public static Err UserNotFound =>
        new(ErrKind.NotFound, "user_not_found", "Пользователь не найден.");
}