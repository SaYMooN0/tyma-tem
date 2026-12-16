using Shared.Domain.Errors;

namespace ResultsService.Core;

public static class ResultsErrors
{
    public static Err NotFound => new(ErrKind.NotFound, "results_not_found", "Ведомость не найдена.");

    public static Err InvalidSelection => Err.Field("invalid_attempt_selection", "attemptId",
        "Выберите сданную и оценённую попытку этого студента.");
}