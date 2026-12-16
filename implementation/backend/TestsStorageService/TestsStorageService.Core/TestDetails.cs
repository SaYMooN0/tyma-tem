using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace TestsStorageService.Core;

public sealed record TestDetails(
    TestId TestId,
    Guid AuthorId,
    DateTimeOffset PublishedAt,
    bool Archived,
    TestContent Content
);