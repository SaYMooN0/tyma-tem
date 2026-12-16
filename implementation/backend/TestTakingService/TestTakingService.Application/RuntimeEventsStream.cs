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

internal sealed class RuntimeEventStream(PlatformDatabase store, ILogger<RuntimeEventStream> logger) : BackgroundService
{
    internal sealed record Signal(long? Version, bool TeacherOnly, bool Presence = false);

    private readonly Dictionary<Guid, List<Subscription>> streams = [];
    private readonly object gate = new();

    internal Subscription Subscribe(Guid session, bool teacher) {
        var stream = Channel.CreateBounded<Signal>(new BoundedChannelOptions(1) {
            FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = false
        });
        var subscription = new Subscription(this, session, teacher, stream);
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

    private void SignalReconnect() {
        lock (gate)
            foreach (var subscriber in streams.Values.SelectMany(value => value))
                subscriber.Write(new(null, false));
    }

    private void Remove(Subscription subscription) {
        lock (gate) {
            if (!streams.TryGetValue(subscription.Session, out var subscribers)) return;
            subscribers.Remove(subscription);
            if (subscribers.Count == 0) streams.Remove(subscription.Session);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct) {
        while (!ct.IsCancellationRequested) {
            try {
                await using var db = await store.Open(ct);
                db.Notification += (_, eventArgs) => {
                    var fields = eventArgs.Payload.Split(':', 2);
                    if (fields.Length != 2 || !Guid.TryParse(fields[0], out var session)) return;
                    if (fields[1] == "teacher") Publish(session, new(null, true, true));
                    else if (fields[1] == "presence") Publish(session, new(null, false, true));
                    else if (long.TryParse(fields[1], CultureInfo.InvariantCulture, out var version))
                        Publish(session, new(version, false));
                };
                await db.ExecuteAsync(new CommandDefinition("LISTEN platform_runtime", cancellationToken: ct));
                SignalReconnect();
                while (!ct.IsCancellationRequested) await db.WaitAsync(ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) {
                logger.LogWarning("SSE change listener will reconnect ({FailureType}).", ex.GetType().Name);
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
        }
    }

    internal sealed class Subscription(RuntimeEventStream owner, Guid session, bool teacher, Channel<Signal> channel) : IDisposable
    {
        internal Guid Session { get; } = session;
        internal bool Teacher { get; } = teacher;
        internal Channel<Signal> Stream { get; } = channel;
        internal void Write(Signal signal) {
            if (Stream.Reader.TryPeek(out var queued) && queued.Version > (signal.Version ?? -1))
                return;
            Stream.Writer.TryWrite(signal);
        }

        public void Dispose() => owner.Remove(this);
    }
}