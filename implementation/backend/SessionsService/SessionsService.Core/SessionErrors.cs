using Shared.Domain.Errors;

namespace SessionsService.Core;

public static class SessionErrors
{
    public static Err NotFound { get; } = new(ErrKind.NotFound, "session_not_found", "Сессия недоступна.");
    public static Err AlreadyClosed { get; } = new(ErrKind.Conflict, "session_closed", "Сессия закрывается или закрыта.");
    public static Err NotManual { get; } = new(ErrKind.Conflict, "scheduled_start", "Для сессии задан запуск по расписанию.");
    public static Err OptionsLocked { get; } = new(ErrKind.Conflict, "session_options_locked",
        "Сессия уже началась. Изменить время начала, лимит попыток, мониторинг и обфускацию больше нельзя.");
    public static Err InvalidSchedule { get; } = Err.Field("invalid_session", "end", "Проверьте порядок дат и время окончания.");
    public static Err CatalogUnavailable { get; } = new(ErrKind.Unavailable, "catalog_unavailable", "Каталог временно недоступен.");
    public static Err TestUnavailable { get; } = new(ErrKind.Conflict, "test_unavailable", "Выберите тест из действующего каталога.");

    public static Err Invalid(Dictionary<string, string[]> fields) =>
        new(ErrKind.Validation, "invalid_session", "Проверьте поля сессии.", fields);

    public static Dictionary<string, string[]> ValidateAssignment(string[]? groups, Guid[]? students, int? maxAttempts) {
        Dictionary<string, string[]> errors = [];
        if (groups is [] && students is []) errors["studentIds"] = ["Выберите хотя бы одну группу или студента."];
        if (maxAttempts is < 1 or > 10000) errors["maxAttempts"] = ["Укажите от 1 до 10 000 попыток."];
        return errors;
    }
}