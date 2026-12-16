using Shared.Domain.Tests;

namespace Shared.WebApplication.TestStorage;

public sealed record VariantBatchResponse(
    bool IsOk,
    string TestName,
    TestSettings Settings,
    VariantSnapshot[] Variants
);