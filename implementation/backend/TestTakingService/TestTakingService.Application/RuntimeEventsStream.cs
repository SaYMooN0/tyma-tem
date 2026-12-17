using System.Globalization;
using System.Threading.Channels;
using Dapper;
using Npgsql;
using Shared.Infrastructure.Postgres;
using TestTakingService.Core;

namespace TestTakingService.Application;

internal sealed class RuntimeEventStream(PlatformDatabase store, IAttempts attempts, ILogger<RuntimeEventStream> logger) : BackgroundService
{
    internal sealed record Signal(long? Version, bool TeacherOnly, bool Presence = false,
        Lazy<Task<QuestionBroadcast?>>? Delivery = null);

    private readonly Dictionary<Guid, List<Subscription>> streams = [];
    private readonly object gate = new();

    internal Subscription Subscribe(Guid session, bool teacher, bool preload) {
        var stream = Channel.CreateBounded<Signal>(new BoundedChannelOptions(1) {
            FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = false
        });
        var subscription = new Subscription(this, session, teacher, preload, stream);
        lock (gate) {
            if (!streams.TryGetValue(session, out var subscribers)) streams.Add(session, subscribers = []);
            subscribers.Add(subscription);
        }
        return subscription;
    }

    private void Publish(Guid session, Signal signal) {
        lock (gate) {
            if (!streams.TryGetValue(session, out var subscribers)) return;
            foreach (var subscriber in subscribers)
                if (!signal.TeacherOnly || subscriber.Teacher)
                    subscriber.Write(signal);
        }
    }

    private void PublishVersion(Guid session, long version, CancellationToken ct) =>
        Publish(session, new(version, false, Delivery: new(() => ReadDelivery(session, version, ct))));

    private sealed record SessionVersion(Guid SessionId, long StateVersion);

    private async Task RestoreVersions(NpgsqlConnection db, CancellationToken ct) {
        Guid[] sessions;
        lock (gate) sessions = streams.Keys.ToArray();
        if (sessions.Length == 0) return;

        // LISTEN must commit first. Changes during the gap are now in this snapshot, and
        // later commits will also notify us. SSE subscribers discard duplicate versions.
        var current = await db.QueryAsync<SessionVersion>(new CommandDefinition("""
            SELECT session_id, state_version FROM session_runtime WHERE session_id = ANY(@Sessions)
            """, new { Sessions = sessions }, cancellationToken: ct));
        foreach (var row in current) PublishVersion(row.SessionId, row.StateVersion, ct);
    }

    private void Remove(Subscription subscription) {
        lock (gate) {
            if (!streams.TryGetValue(subscription.Session, out var subscribers)) return;
            subscribers.Remove(subscription);
            if (subscribers.Count == 0) streams.Remove(subscription.Session);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct) {
        var retry = TimeSpan.FromMilliseconds(250);
        while (!ct.IsCancellationRequested) {
            try {
                await using var db = await store.Open(ct);
                db.Notification += (_, eventArgs) => {
                    var fields = eventArgs.Payload.Split(':', 2);
                    if (fields.Length != 2 || !Guid.TryParse(fields[0], out var session)) return;
                    if (fields[1] == "teacher") Publish(session, new(null, true, true));
                    else if (fields[1] == "presence") Publish(session, new(null, false, true));
                    else if (long.TryParse(fields[1], CultureInfo.InvariantCulture, out var version))
                        PublishVersion(session, version, ct);
                };
                await db.ExecuteAsync(new CommandDefinition("LISTEN platform_runtime", cancellationToken: ct));
                await RestoreVersions(db, ct);
                retry = TimeSpan.FromMilliseconds(250);
                while (!ct.IsCancellationRequested) await db.WaitAsync(ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) {
                logger.LogWarning("SSE change listener will reconnect ({FailureType}).", ex.GetType().Name);
                await Task.Delay(retry, ct);
                retry = TimeSpan.FromSeconds(1);
            }
        }
    }

    private async Task<QuestionBroadcast?> ReadDelivery(Guid session, long version, CancellationToken stopping) {
        try {
            // Shared by all connections to this version. Closing one tab cannot cancel the other students' query.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            return await attempts.Broadcast(session, version, timeout.Token);
        }
        catch (Exception ex) {
            logger.LogWarning("SSE will request a fresh view ({FailureType}).", ex.GetType().Name);
            return null;
        }
    }

    internal sealed class Subscription(RuntimeEventStream owner, Guid session, bool teacher, bool preload, Channel<Signal> channel) : IDisposable
    {
        internal Guid Session { get; } = session;
        internal bool Teacher { get; } = teacher;
        internal Channel<Signal> Stream { get; } = channel;
        internal void Write(Signal signal) {
            // The new client refreshes the lobby count periodically. Avoid quadratic fan-out when a group joins.
            if (preload && signal.Presence) return;
            if (Stream.Reader.TryPeek(out var queued) && queued.Version > (signal.Version ?? -1))
                return;
            Stream.Writer.TryWrite(signal);
        }

        public void Dispose() => owner.Remove(this);
    }
}