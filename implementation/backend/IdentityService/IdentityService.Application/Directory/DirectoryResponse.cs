using IdentityService.Core;

namespace IdentityService.Application.Directory;

internal sealed record DirectoryResponse<T>(
    IReadOnlyList<T> Items,
    long Total,
    int Page,
    int PageSize
);

internal sealed record GroupDto(string GroupId, long StudentCount)
{
    internal static GroupDto From(GroupSummary group) => new(group.GroupId.Value, group.StudentCount);
}

internal sealed record DirectoryLookup<T>(T[]? Ids);