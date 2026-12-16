using Confluent.Kafka;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shared.Domain.Errors;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;

namespace Shared.Infrastructure.Kafka;

internal sealed class KafkaConsumer(PlatformDatabase store, KafkaSettings config,
    IEnumerable<IKafkaEventHandler> handlers, ILogger<KafkaConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct) {
        var byTopic = handlers.SelectMany(handler => handler.Topics.Select(topic => (topic, handler)))
            .ToLookup(entry => entry.topic, entry => entry.handler, StringComparer.Ordinal);
        if (!byTopic.Any()) return;

        while (!ct.IsCancellationRequested) {
            using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig {
                BootstrapServers = config.BootstrapServers,
                GroupId = config.GroupId,
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false,
                EnableAutoOffsetStore = false,
                AllowAutoCreateTopics = false,
                MaxPartitionFetchBytes = KafkaSettings.RecordMaxBytes,
                FetchMaxBytes = 4 * KafkaSettings.RecordMaxBytes
            }).Build();

            try {
                consumer.Subscribe(byTopic.Select(topic => topic.Key));
                while (!ct.IsCancellationRequested) {
                    var message = consumer.Consume(ct);
                    switch (EventEnvelope.ReadMessage(message.Message.Value)) {
                        case Ok<EventEnvelope> ok:
                            await Apply(byTopic[message.Topic], ok.Value, ct);
                            break;
                        case Err error:
                            logger.LogWarning("Skipping malformed Kafka record {TopicPartitionOffset} ({Code}).",
                                message.TopicPartitionOffset, error.Code);
                            break;
                    }
                    consumer.Commit(message);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) {
                // Restart the subscription at committed offsets. Changes already in PostgreSQL are deduplicated.
                logger.LogWarning("Kafka consumption will retry ({FailureType}).", ex.GetType().Name);
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
            finally {
                consumer.Close();
            }
        }
    }

    private async Task Apply(IEnumerable<IKafkaEventHandler> handlers, EventEnvelope envelope, CancellationToken ct) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        if (await ProcessedEvent.TryBegin(db, tx, envelope, ct))
            foreach (var handler in handlers)
                await handler.Handle(envelope, db, tx, ct);
        await tx.CommitAsync(ct);
    }
}