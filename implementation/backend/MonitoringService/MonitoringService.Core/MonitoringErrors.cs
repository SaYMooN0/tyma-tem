using Shared.Domain.Errors;

namespace MonitoringService.Core;

public static class MonitoringErrors
{
    public static Err NotFound => new(ErrKind.NotFound, "monitoring_log_not_found", "Журнал мониторинга не найден.");

    public static Err OutsideAttempt =>
        new(ErrKind.Conflict, "outside_attempt", "Наблюдение возможно только во время попытки.");

    public static Err Conflict =>
        new(ErrKind.Conflict, "signal_conflict", "Событие с этим идентификатором или номером уже отличается.");

    public static Err InvalidToken =>
        new(ErrKind.Unauthenticated, "invalid_monitoring_token", "Требуется действующий токен мониторинга.");

    public static Err InvalidScope =>
        new(ErrKind.Forbidden, "invalid_monitoring_scope", "Токен выдан для другой попытки.");
}