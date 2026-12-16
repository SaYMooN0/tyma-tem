using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace TestsCreationService.Core;

public sealed record DraftMain(string? Name, TestCover? Cover, TestSettings Settings);

public interface IDrafts
{
    Task<IReadOnlyList<DraftCard>> List(UserId author, CancellationToken ct);
    Task<DraftTestId> Create(UserId author, string name, CancellationToken ct);
    Task<ErrOrNothing> Delete(DraftTestId draft, UserId author, CancellationToken ct);
    Task<ErrOr<DraftDetails>> Find(DraftTestId draft, UserId author, CancellationToken ct);
    Task<ErrOr<DraftDetails>> Save(DraftTestId draft, UserId author, TestContent content, int revision, CancellationToken ct);
    Task<ErrOr<DraftDetails>> SaveMain(DraftTestId draft, UserId author, DraftMain main, CancellationToken ct);
    Task<ErrOr<Guid>> Publish(DraftTestId draft, UserId author, int revision, CancellationToken ct);
}