namespace Shared.WebApplication.TestStorage;

public sealed record VariantBatchRequest(
    Guid BatchId,
    int Count
);