using Shared.Domain.Ids;

namespace Shared.Domain.Tests;

public sealed record VariantSnapshot(
    Guid VariantId,
    TestId TestId,
    VariantQuestion[] Questions
);