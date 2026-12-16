using Shared.Domain.Errors;

namespace TestTakingService.Core;

public static class RuntimeErrors
{
    public static readonly Err NotFound = new(ErrKind.NotFound, "runtime_not_found", "Сессия или попытка недоступна.");
    public static readonly Err NotReady = new(ErrKind.Conflict, "runtime_not_ready", "Сессия готовится или приём ответов приостановлен.");
    public static readonly Err Closed = new(ErrKind.Conflict, "runtime_closed", "Приём ответов завершён.");
    public static readonly Err NoAttemptRemaining = new(ErrKind.Conflict, "attempt_limit", "Доступные попытки закончились.");
    public static readonly Err InvalidState = new(ErrKind.Conflict, "invalid_runtime_state", "Команда недоступна в текущем состоянии.");
    public static readonly Err InvalidPosition = new(ErrKind.Conflict, "question_not_available", "Этот вопрос сейчас недоступен.");
    public static readonly Err InvalidAnswer = Err.Field("invalid_answer", "answer", "Проверьте выбранные варианты ответа.");
    public static readonly Err EditingDisabled = new(ErrKind.Conflict, "answer_locked", "Ответ уже принят и не подлежит изменению.");
    public static readonly Err VariantsUnavailable = new(ErrKind.Unavailable, "variants_unavailable", "Вариант временно недоступен. Повторите запрос.");
    public static readonly Err Removed = new(ErrKind.Gone, "attempt_expired", "Данные попытки доступны в истории результатов.");
    public static readonly Err AdmissionRequired = new(ErrKind.Forbidden, "admission_required", "Для этого запуска нужен код подключения.");
    public static readonly Err InvalidAdmission = Err.Field("invalid_join_code", "code", "Код неверный или это прохождение вам недоступно.");
    public static readonly Err TooManyCodes = new(ErrKind.Throttled, "join_code_limit", "Слишком много попыток. Попробуйте через минуту.");
    public static readonly Err CodeUnavailable = new(ErrKind.Unavailable, "join_code_unavailable", "Не удалось выделить код. Повторите запуск.");
    public static readonly Err InvalidKey = Err.Field("invalid_idempotency_key", "idempotencyKey", "Некорректный ключ запроса.");
    public static readonly Err QuestionClosed = new(ErrKind.Conflict, "question_closed", "Время ответа на вопрос истекло.");
}