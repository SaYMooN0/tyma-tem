using System.Text.Json;
using SessionsService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Serialization;

namespace SessionsService.Application;

internal sealed class ParticipantDirectory(HttpClient client)
{
    private sealed record Check(bool IsOk, bool GroupsFound, bool StudentsFound);

    public async Task<Err?> Validate(string[]? groups, Guid[]? students, CancellationToken ct) {
        if (groups is not { Length: > 0 } && students is not { Length: > 0 }) return null;
        try {
            var ids = new { GroupIds = groups ?? [], StudentIds = students ?? [] };
            using var response = await client.PostAsJsonAsync("/internal/participants/check", ids, AppJson.Options, ct);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<Check>(AppJson.Options, ct);
            if (result is not { IsOk: true }) throw new HttpRequestException("Invalid directory response.");

            Dictionary<string, string[]> errors = [];
            if (!result.GroupsFound) errors["groupIds"] = ["Выберите существующие группы со студентами."];
            if (!result.StudentsFound) errors["studentIds"] = ["Часть студентов не найдена. Проверьте состав назначения."];
            return errors.Count == 0 ? null : SessionErrors.Invalid(errors);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested) {
            return new Err(ErrKind.Unavailable, "directory_unavailable", "Не удалось проверить состав. Повторите сохранение.");
        }
    }
}