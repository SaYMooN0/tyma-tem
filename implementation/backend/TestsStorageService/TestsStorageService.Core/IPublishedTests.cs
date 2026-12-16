using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace TestsStorageService.Core;

public interface IPublishedTests
{
    Task<IReadOnlyList<TestCard>> List(bool archived, CancellationToken ct);
    Task<ErrOr<TestDetails>> Find(TestId testId, CancellationToken ct);
    Task<ErrOrNothing> SetArchived(TestId testId, UserId author, bool archived, Func<Task<bool>> hasSessions, CancellationToken ct);
    Task<ErrOrNothing> Delete(TestId testId, UserId author, Func<Task<bool>> hasSessions, CancellationToken ct);
    Task<IReadOnlyList<BankQuestion>> SearchBank(string? search, int offset, int limit, CancellationToken ct);
    Task<ErrOr<GeneratedVariants>> Variants(TestId testId, Guid batchId, int count, CancellationToken ct);
}