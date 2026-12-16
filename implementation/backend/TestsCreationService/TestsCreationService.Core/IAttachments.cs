using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace TestsCreationService.Core;

public interface IAttachments
{
    Task Register(UserId author, FileReference file, string kind, CancellationToken ct);
    Task<FileReference?> Find(UserId author, Guid objectKey, CancellationToken ct);
}