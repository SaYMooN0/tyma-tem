using Microsoft.Extensions.Logging;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Infrastructure.Kafka;
using Shared.IntegrationEvents;
using TestsStorageService.Database;

namespace TestsStorageService.Messaging;

internal sealed class ApplyTestPublication(ITestPublicationStore store, ILogger<ApplyTestPublication> logger) : IKafkaEventHandler
{
    public IReadOnlyCollection<string> Topics { get; } = [TopicNames.TestPublicationRequested];

    public async Task Handle(EventEnvelope e, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct) {
        if (e.Body is not TestPublicationRequested request) return;
        if (await store.Apply(db, tx, request, ct) is Err error)
            logger.LogError("Publication {PublicationId} was refused ({Code}).", request.PublicationId, error.Code);
    }
}