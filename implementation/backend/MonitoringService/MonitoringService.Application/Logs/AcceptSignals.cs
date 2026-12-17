using System.Text.Json;
using MonitoringService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Serialization;
using Shared.WebApplication.Results;
using Shared.WebApplication.Validation;

namespace MonitoringService.Application;

internal static class AcceptSignals
{
    public static async Task<IResult> Sample(Guid attemptId, PresenceSample request, HttpContext context,
        AttemptAccess access, IMonitoringRepository repository, TimeProvider clock, CancellationToken ct) {
        var scope = await access.Verify(attemptId, context, ct, includeQuestions: false);
        if (scope is Err error) return ApiError.Result(error);
        if (scope is not Ok<AuthorizedAttempt>(var attempt)) return ApiError.Result(MonitoringErrors.InvalidScope);
        Dictionary<string, string[]> errors = [];
        if (request.PageInstanceId == Guid.Empty) errors["pageInstanceId"] = ["Укажите страницу попытки."];
        if (request.Sequence <= 0) errors["sequence"] = ["Номер образца должен быть положительным."];
        if (errors.Count > 0)
            return ApiError.Result(new Err(ErrKind.Validation, "invalid_presence", "Проверьте данные присутствия.", errors));
        var now = clock.GetUtcNow();
        if (attempt.FinishedAt <= now || now < attempt.StartedAt) return ApiError.Result(MonitoringErrors.OutsideAttempt);
        return await repository.Sample(attempt.Scope, request, attempt.StartedAt, now, ct) switch {
            Err failure => ApiError.Result(failure),
            Ok<DateTimeOffset>(var receivedAt) => ApiSuccess.Ok(new { receivedAt })
        };
    }

    public static async Task<IResult> Handle(
        Guid attemptId, SignalBatch request, HttpContext context,
        AttemptAccess access, IMonitoringRepository repository, TimeProvider clock, CancellationToken ct) {
        var scope = await access.Verify(attemptId, context, ct);
        if (scope is Err failure) return ApiError.Result(failure);
        if (scope is not Ok<AuthorizedAttempt>(var attempt)) return ApiError.Result(MonitoringErrors.InvalidScope);

        if (request.Events is not { Length: >= 1 and <= 100 }) {
            return ApiError.Result(Err.Field("validation_failed", "events", "Передайте от 1 до 100 событий в пачке."));
        }

        var (events, errors) = ParseBatch(request.Events);
        if (RequestValidator.ValidateFields(errors, "Проверьте поля событий мониторинга.") is Err validationError) {
            return ApiError.Result(validationError);
        }

        var now = clock.GetUtcNow();
        if (events.Any(e => e.QuestionId is not Guid id || !attempt.QuestionIds.Contains(id)))
            return ApiError.Result(MonitoringErrors.InvalidScope);
        if (events.Any(e => e.OccurredAt < attempt.StartedAt || e.OccurredAt > now || e.OccurredAt > attempt.FinishedAt))
            return ApiError.Result(MonitoringErrors.OutsideAttempt);
        return await repository.Append(attempt.Scope, events, attempt.StartedAt, now, ct) switch {
            Err error => ApiError.Result(error),
            Ok<IReadOnlyList<Guid>> acknowledged => ApiSuccess.Ok(new SignalAcknowledgement(acknowledged.Value))
        };
    }

    private static ErrOr<MonitoringSignal> ReadSignal(JsonElement json) {
        if (json.ValueKind != JsonValueKind.Object) return MonitoringSignal.Parse(null);
        try {
            var result = MonitoringSignal.Parse(json.Deserialize<SignalInput>(AppJson.Options));
            if (result is Ok<MonitoringSignal> signal &&
                JsonElement.DeepEquals(json, JsonSerializer.SerializeToElement(signal.Value, AppJson.Options)))
                return result;
        }
        catch (JsonException) {
            // A malformed item should report its own field and leave the rest of the batch uncommitted.
        }
        return MonitoringSignal.Parse(null);
    }

    private static (List<BrowserEvent> Events, Dictionary<string, string[]> Errors) ParseBatch(
        EventInput?[] inputs) {
        var events = new List<BrowserEvent>(inputs.Length);
        var errors = new Dictionary<string, string[]>();

        for (var index = 0; index < inputs.Length; index++) {
            var input = inputs[index];
            if (input is null) {
                errors[$"events[{index}]"] = ["Укажите событие мониторинга."];
                continue;
            }

            switch (ReadSignal(input.Signal)) {
                case Err signalError:
                    errors[$"events[{index}].signal"] = [signalError.Message];
                    break;
                case Ok<MonitoringSignal> signal:
                    var browserEvent = BrowserEvent.Parse(input.EventId, input.PageInstanceId, input.Sequence,
                        input.OccurredAt, input.QuestionId, signal.Value);
                    switch (browserEvent) {
                        case Err eventError:
                            errors[$"events[{index}]"] = [eventError.Message];
                            break;
                        case Ok<BrowserEvent> parsed:
                            events.Add(parsed.Value);
                            break;
                    }
                    break;
            }
        }

        return (events, errors);
    }
}