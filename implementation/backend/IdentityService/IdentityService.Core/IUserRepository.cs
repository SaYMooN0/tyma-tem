using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace IdentityService.Core;

public interface IUserRepository
{
    Task<ErrOrNothing> Register(UserAccount account, CancellationToken ct);
    Task<bool> LoginExists(LoginName login, CancellationToken ct);
    Task<ErrOr<UserAccount>> FindByLogin(LoginName login, CancellationToken ct);
    Task<ErrOr<UserProfile>> FindById(UserId userId, CancellationToken ct);
    Task<DirectoryPage<UserProfile>> Search(DirectoryQuery query, CancellationToken ct);
    Task<DirectoryPage<GroupSummary>> SearchGroups(string search, int page, int pageSize, CancellationToken ct);
    Task<IReadOnlyList<UserProfile>> FindUsers(IReadOnlyCollection<UserId> ids, CancellationToken ct);
    Task<IReadOnlyList<GroupSummary>> FindGroups(IReadOnlyCollection<GroupId> ids, CancellationToken ct);
}