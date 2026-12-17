using System.Net.Http.Headers;
using System.Net;
using MonitoringService.Core;
using Shared.Auth;
using Shared.Domain.Errors;

namespace MonitoringService.Application;

internal sealed record AuthorizedAttempt(AttemptScope Scope, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, Guid[] QuestionIds);

internal sealed class AttemptAccess(HttpClient client, PlatformTokens tokens)
{
    private sealed record Window(bool IsOk, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, Guid[] QuestionIds);

    public async Task<ErrOr<AuthorizedAttempt>> Verify(Guid attemptId, HttpContext context, CancellationToken ct, bool includeQuestions = true) {
        if (!AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization, out var authorization)
            || !string.Equals(authorization.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(authorization.Parameter)
            || tokens.ReadMonitoring(authorization.Parameter) is not { } claims)
            return MonitoringErrors.InvalidToken;
        if (claims.AttemptId != attemptId) return MonitoringErrors.InvalidScope;
        if (AttemptScope.Parse(attemptId, claims.SessionId, claims.StudentId) is not Ok<AttemptScope> scope)
            return MonitoringErrors.InvalidToken;

        try {
            var path = $"/internal/attempts/{attemptId}/monitoring?studentId={claims.StudentId}&sessionId={claims.SessionId}&includeQuestions={includeQuestions}";
            using var response = await client.GetAsync(path, ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return MonitoringErrors.InvalidScope;
            response.EnsureSuccessStatusCode();
            var window = await response.Content.ReadFromJsonAsync<Window>(ct);
            if (window is not { IsOk: true, QuestionIds: not null }) return Unavailable;
            return new Ok<AuthorizedAttempt>(new(scope.Value, window.StartedAt, window.FinishedAt, window.QuestionIds));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException) {
            return Unavailable;
        }
    }

    private static Err Unavailable => new(ErrKind.Unavailable, "attempt_unavailable", "Не удалось проверить попытку.");
}