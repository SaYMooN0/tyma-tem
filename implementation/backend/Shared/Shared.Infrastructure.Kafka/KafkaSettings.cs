namespace Shared.Infrastructure.Kafka;

public sealed record KafkaSettings(
    string BootstrapServers,
    string GroupId
)
{
    internal const int RecordMaxBytes = 8 * 1024 * 1024;
}