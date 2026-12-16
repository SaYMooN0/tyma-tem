namespace Shared.Domain.Users;

public union UserCtx(UnauthenticatedUserCtx, StudentUserCtx, TeacherUserCtx);