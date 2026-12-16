using Shared.Domain.Ids;

namespace IdentityService.Core;

public sealed record DirectoryPage<T>(
    IReadOnlyList<T> Items,
    long Total
);

public sealed record GroupSummary(GroupId GroupId, long StudentCount);