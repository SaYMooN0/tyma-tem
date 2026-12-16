using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Users;
using Shared.Domain;

namespace Shared.Auth;

public static class UserContext
{
    public static UserCtx GetUserCtx(this HttpContext context) => context.User.GetUserCtx();

    public static UserCtx GetUserCtx(this ClaimsPrincipal principal) {
        if (principal.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(principal.FindFirstValue("sub"), out var id) || id == Guid.Empty)
            return Unauthenticated();

        var userId = UserId.Create(id);
        return principal.FindFirstValue("role") switch {
            nameof(UserRole.Teacher) => new TeacherUserCtx(userId),
            nameof(UserRole.Student) when GroupId.TryCreate(principal.FindFirstValue("groupId"), out var group)
                => new StudentUserCtx(userId, group),
            _ => Unauthenticated()
        };
    }

    private static UnauthenticatedUserCtx Unauthenticated() =>
        new(new Err(ErrKind.Unauthenticated, "unauthenticated", "Требуется вход в систему."));
}