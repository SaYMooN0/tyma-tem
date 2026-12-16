using System.Security.Claims;
using Shared.Auth;
using Shared.Domain.Users;
using Shared.Domain;

namespace IdentityService.Tests;

public sealed class UserContextTests
{
    [Test]
    [Arguments(true, "Student", "ЭФБО-01-24", typeof(StudentUserCtx))]
    [Arguments(true, "Teacher", null, typeof(TeacherUserCtx))]
    [Arguments(true, "Student", null, typeof(UnauthenticatedUserCtx))]
    [Arguments(false, "Teacher", null, typeof(UnauthenticatedUserCtx))]
    public async Task ClaimsProduceTheExpectedUserContext(bool authenticated, string role, string? group, Type expected) {
        var id = Guid.NewGuid();
        var identity = new ClaimsIdentity([new("sub", id.ToString()), new("role", role)],
            authenticated ? "test" : null);
        if (group is not null)
            identity.AddClaim(new("groupId", group));

        var context = new ClaimsPrincipal(identity).GetUserCtx();
        await Assert.That(context.Value.GetType()).IsEqualTo(expected);

        if (context is StudentUserCtx student) {
            await Assert.That(student.UserId.Value).IsEqualTo(id);
            await Assert.That(student.GroupId.Value).IsEqualTo(group);
        }
    }
}