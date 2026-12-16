using Shared.Domain.Tests;

namespace TestsStorageService.Core;

public sealed record GeneratedVariants(
    string TestName,
    TestSettings Settings,
    VariantSnapshot[] Variants
);