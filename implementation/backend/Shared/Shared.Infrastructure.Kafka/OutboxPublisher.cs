using Confluent.Kafka;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shared.Infrastructure.Postgres;

namespace Shared.Infrastructure.Kafka;

internal sealed class OutboxPublisher(PlatformDatabase store, KafkaSettings config,
    IEnumerable<IOutboxAcknowledgement> acknowledgements, ILogger<OutboxPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct) {
        using var producer = new ProducerBuilder<string, string>(new ProducerConfig {
            BootstrapServers = config.BootstrapServers,
            EnableIdempotence = true,
            Acks = Acks.All,
            MessageMaxBytes = KafkaSettings.RecordMaxBytes,
            MessageTimeoutMs = 5_000
        }).Build();

        while (!ct.IsCancellationRequested) {
            try {
                if (await Publish(producer, ct))
                    continue;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) {
                logger.LogWarning("Outbox publication will retry ({FailureType}).", ex.GetType().Name);
            }
            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }
    }

    private async Task<bool> Publish(IProducer<string, string> producer, CancellationToken ct) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);

        var rows = await Outbox.ReadPending(db, tx, ct);
        if (rows.Count == 0) return false;

        // Enqueue in sequence order on the single idempotent producer. Commit acknowledgements
        // only after the whole bounded batch has reached Kafka. Consumers deduplicate retries.
        var deliveries = await Task.WhenAll(rows.Select(row => producer.ProduceAsync(row.Topic,
            new Message<string, string> { Key = row.MessageKey, Value = row.Payload }, ct)));
        if (deliveries.Any(delivery => delivery.Status != PersistenceStatus.Persisted))
            throw new InvalidOperationException("Kafka publication was not confirmed.");
        foreach (var row in rows) {
            foreach (var acknowledgement in acknowledgements)
                await acknowledgement.Acknowledge(row.EventType, row.MessageKey, db, tx, ct);
            await Outbox.MarkSent(db, tx, row.EventId, ct);
        }
        await tx.CommitAsync(ct);
        return true;
    }
}