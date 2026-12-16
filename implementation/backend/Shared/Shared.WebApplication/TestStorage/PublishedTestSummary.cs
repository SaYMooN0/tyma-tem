using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace Shared.WebApplication.TestStorage;

public sealed record PublishedTestSummary(
    bool IsOk,
    TestId TestId,
    string Name,
    TestSettings Settings,
    bool Archived
);