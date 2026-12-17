using System.Globalization;
using System.Security.Claims;
using System.Threading.Channels;
using Dapper;
using Microsoft.AspNetCore.Http.Features;
using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests;
using Shared.Domain.Users;
using Shared.Infrastructure.Kafka;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;
using Shared.WebApplication.Results;
using Shared.WebApplication.TestStorage;
using Shared.WebApplication;
using TestTakingService.Core;
using TestTakingService.Database;

namespace TestTakingService.Application;

internal static class SseEndpoint
{
    internal static async Task Stream(Guid sessionId, HttpContext http, IRuntimeQueries runtime, IRuntimePresence presence,
        RuntimeEventStream stream, TimeProvider time, ILogger<RuntimeEventStream> logger, CancellationToken ct) {
        var context = http.GetUserCtx();
        var (user, teacher) = context switch {
            TeacherUserCtx owner => (owner.UserId, true),
            StudentUserCtx student => (student.UserId, false),
            _ => (null, false)
        };
        if (user is null) {
            await ApiError.Result(RuntimeErrors.NotFound).ExecuteAsync(http);
            return;
        }
        var preload = !teacher && AttemptEndpoints.Requested(http) != Delivery.Plain;
        using var subscription = stream.Subscribe(sessionId, teacher, preload);
        var initial = await runtime.GetStateVersion(sessionId, user, teacher, ct);
        if (initial is not Ok<long> first) {
            await ApiError.Result(initial is Err error ? error : RuntimeErrors.NotFound).ExecuteAsync(http);
            return;
        }
        var stateVersion = first.Value;
        var connection = Guid.NewGuid();
        var heartbeatDuration = TimeSpan.FromSeconds(Random.Shared.Next(12, 17));
        using var connectionStop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (long.TryParse(http.User.FindFirstValue("exp"), out var expiresAt)) {
            var duration = DateTimeOffset.FromUnixTimeSeconds(expiresAt) - time.GetUtcNow();
            if (duration <= TimeSpan.Zero) return;
            connectionStop.CancelAfter(duration);
        }
        var connectionToken = connectionStop.Token;
        try {
            if (!teacher) await presence.TouchPresence(connection, sessionId, user.Value, connectionToken);
            http.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
            http.Response.StatusCode = 200;
            http.Response.ContentType = "text/event-stream; charset=utf-8";
            http.Response.Headers.CacheControl = "private, no-store, no-transform";
            http.Response.Headers["X-Accel-Buffering"] = "no";
            await Send(http, stateVersion, false, connectionToken);

            var read = subscription.Stream.Reader.ReadAsync(connectionToken).AsTask();
            var heartbeat = Task.Delay(heartbeatDuration, time, connectionToken);
            while (!connectionToken.IsCancellationRequested) {
                if (await Task.WhenAny(read, heartbeat) == heartbeat) {
                    var allowedVersion = await runtime.GetStateVersion(sessionId, user, teacher, connectionToken);
                    if (allowedVersion is not Ok<long> version) break;
                    if (!teacher) await presence.TouchPresence(connection, sessionId, user.Value, connectionToken);
                    if (version.Value > stateVersion) {
                        stateVersion = version.Value;
                        await Send(http, stateVersion, false, connectionToken);
                    }
                    else {
                        await http.Response.WriteAsync(": heartbeat\n\n", connectionToken);
                        await http.Response.Body.FlushAsync(connectionToken);
                    }
                    heartbeat = Task.Delay(heartbeatDuration, time, connectionToken);
                }
                else {
                    var signal = await read;
                    read = subscription.Stream.Reader.ReadAsync(connectionToken).AsTask();
                    if (signal.Version <= stateVersion) continue;
                    if (signal.Version is long next) stateVersion = next;
                    if (preload && signal.Delivery is not null &&
                        await signal.Delivery.Value.WaitAsync(connectionToken) is { } delivery &&
                        delivery.Keys.TryGetValue(user.Value, out var unlock)) {
                        await Send(http, stateVersion, false, connectionToken, delivery, unlock);
                    }
                    else await Send(http, stateVersion, signal.Presence, connectionToken);
                }
            }
        }
        catch (OperationCanceledException) when (connectionToken.IsCancellationRequested) { }
        catch (IOException) when (http.Response.HasStarted) { }
        finally {
            await connectionStop.CancelAsync();
            if (!teacher) {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await presence.Disconnect(connection, cleanup.Token); }
                catch (Exception exception) {
                    logger.LogDebug("Presence will expire after disconnect ({FailureType}).", exception.GetType().Name);
                }
            }
        }
    }

    private static async Task Send(HttpContext http, long stateVersion, bool presence, CancellationToken ct,
        QuestionBroadcast? delivery = null, QuestionUnlock? unlock = null) {
        var data = delivery is null ? AppJson.Write(new { stateVersion, presence })
            : AppJson.Write(new { stateVersion, presence, delivery.Run, delivery.ServerTime, unlock });
        await http.Response.WriteAsync($"data: {data}\n\n", ct);
        await http.Response.Body.FlushAsync(ct);
    }
}