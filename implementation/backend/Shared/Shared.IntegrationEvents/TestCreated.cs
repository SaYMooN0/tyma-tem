using Shared.Domain.Ids;
using Shared.Domain.Tests;
using Shared.Domain;

namespace Shared.IntegrationEvents;

public sealed record TestCreated(
    TestId TestId,
    Guid PublicationId,
    DraftTestId DraftTestId,
    Guid AuthorId,
    string Name,
    DateTimeOffset PublishedAt,
    TestSettings Settings
) : IntegrationEvent;