using Shared.Domain.Ids;
using Shared.Domain.Tests;
using Shared.Domain;

namespace Shared.IntegrationEvents;

public sealed record TestPublicationRequested(
    Guid PublicationId,
    DraftTestId DraftTestId,
    int DraftRevision,
    Guid AuthorId,
    TestContent Content,
    DateTimeOffset? DraftCreatedAt = null
) : IntegrationEvent;