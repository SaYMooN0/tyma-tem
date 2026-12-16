using Shared.Domain.Ids;

namespace TestsCreationService.Core;

public sealed record DraftPublication(
    Guid PublicationId,
    int DraftRevision,
    DateTimeOffset RequestedAt,
    TestId? PublishedVersion
);