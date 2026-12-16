using IdentityService.Application.Accounts;
using IdentityService.Core;
using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Users;
using Shared.WebApplication.Results;
using Shared.WebApplication.Validation;

namespace IdentityService.Application.Directory;

internal static class DirectoryEndpoints
{
    public static void MapDirectoryEndpoints(this WebApplication app) {
        app.MapPost("/internal/participants/check", CheckParticipants);
        var directory = app.MapGroup("/users").RequireAuthorization();
        directory.MapGet("", ListUsers);
        directory.MapGet("/{userId:guid}", GetUser);
        directory.MapPost("/by-ids", FindUsers).RequireAuthorization("Teacher");

        var groups = app.MapGroup("/groups").RequireAuthorization("Teacher");
        groups.MapGet("", ListGroups);
        groups.MapPost("/by-ids", FindGroups);
    }

    internal sealed record ParticipantIds(string[] GroupIds, Guid[] StudentIds);

    private static async Task<IResult> CheckParticipants(ParticipantIds request, HttpContext http,
        IConfiguration config, IUserRepository users, CancellationToken ct) {
        if (!http.HasInternalAccess(config))
            return ApiError.Result(403, "internal_only", "Служебный маршрут.");
        if (request.GroupIds is not { Length: <= 500 } || request.StudentIds is not { Length: <= 15000 } ||
            request.StudentIds.Contains(Guid.Empty))
            return ApiError.Result(422, "invalid_participants", "Проверьте состав участников.");

        var groups = new HashSet<GroupId>();
        foreach (var code in request.GroupIds) {
            if (!GroupId.TryCreate(code, out var group))
                return ApiError.Result(422, "invalid_participants", "Проверьте коды групп.");
            groups.Add(group);
        }
        var students = request.StudentIds.Distinct().Select(UserId.Create).ToArray();
        var groupsFound = groups.Count == 0 || (await users.FindGroups(groups, ct)).Count == groups.Count;
        var studentsFound = students.Length == 0 || (await users.FindUsers(students, ct))
            .Count(profile => profile.Role == UserRole.Student) == students.Length;
        return ApiSuccess.Ok(new { GroupsFound = groupsFound, StudentsFound = studentsFound });
    }

    private static async Task<IResult> GetUser(
        Guid userId, IUserRepository users, CancellationToken ct) {
        if (userId == Guid.Empty) {
            return ApiError.Result(IdentityErrors.UserNotFound);
        }

        return await users.FindById(UserId.Create(userId), ct) switch {
            Err error => ApiError.Result(error),
            Ok<UserProfile> profile => ApiSuccess.Ok(UserDto.From(profile.Value))
        };
    }

    private static async Task<IResult> ListUsers(
        string? q, string? role, string? groupId, int? page, int? pageSize,
        IUserRepository users, CancellationToken ct) {
        var errors = new Dictionary<string, string[]>();
        var selectedRole = ParseRole(role);
        if (!string.IsNullOrEmpty(role) && selectedRole is null)
            errors["role"] = ["Укажите Student или Teacher."];

        GroupId? group = null;
        if (!string.IsNullOrEmpty(groupId) && !GroupId.TryCreate(groupId, out group))
            errors["groupId"] = ["Укажите код группы в формате ЭФБО-01-24."];

        var (number, size) = ValidateSearch(q, page, pageSize, errors);
        if (RequestValidator.ValidateFields(errors, "Проверьте параметры поиска.") is Err validationError)
            return ApiError.Result(validationError);

        var terms = q?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
        var directory = await users.Search(new DirectoryQuery(terms, selectedRole, group, number, size), ct);

        return ApiSuccess.Ok(new DirectoryResponse<UserDto>(
            directory.Items.Select(UserDto.From).ToArray(), directory.Total, number, size));
    }

    private static async Task<IResult> ListGroups(
        string? q, int? page, int? pageSize, IUserRepository users, CancellationToken ct) {
        var errors = new Dictionary<string, string[]>();
        var (number, size) = ValidateSearch(q, page, pageSize, errors);
        if (RequestValidator.ValidateFields(errors, "Проверьте параметры поиска.") is Err validationError)
            return ApiError.Result(validationError);

        var directory = await users.SearchGroups(q?.Trim() ?? "", number, size, ct);
        return ApiSuccess.Ok(new DirectoryResponse<GroupDto>(
            directory.Items.Select(GroupDto.From).ToArray(), directory.Total, number, size));
    }

    private static (int Number, int Size) ValidateSearch(
        string? q, int? page, int? pageSize, Dictionary<string, string[]> errors) {
        if (q is { Length: > 300 } || q?.Contains('\0') == true)
            errors["q"] = ["Укажите поисковый запрос длиной до 300 символов."];
        if (page is < 1)
            errors["page"] = ["Укажите номер страницы от 1."];
        if (pageSize is < 1 or > 100)
            errors["pageSize"] = ["Укажите размер страницы от 1 до 100."];

        return (page ?? 1, pageSize ?? 50);
    }

    private static async Task<IResult> FindUsers(
        DirectoryLookup<Guid> request, IUserRepository users, CancellationToken ct) {
        if (request.Ids is not { Length: >= 1 and <= 500 } || request.Ids.Contains(Guid.Empty))
            return ApiError.Result(Err.Field("invalid_user_ids", "ids", "Укажите от 1 до 500 ID пользователей."));

        var ids = request.Ids.Distinct().Select(UserId.Create).ToArray();
        return ApiSuccess.Items((await users.FindUsers(ids, ct)).Select(UserDto.From));
    }

    private static async Task<IResult> FindGroups(
        DirectoryLookup<string> request, IUserRepository users, CancellationToken ct) {
        if (request.Ids is not { Length: >= 1 and <= 500 })
            return ApiError.Result(Err.Field("invalid_group_ids", "ids", "Укажите от 1 до 500 кодов групп."));

        var groups = new HashSet<GroupId>();
        foreach (var id in request.Ids) {
            if (!GroupId.TryCreate(id, out var group))
                return ApiError.Result(Err.Field("invalid_group_ids", "ids", "Проверьте коды групп."));
            groups.Add(group);
        }

        return ApiSuccess.Items((await users.FindGroups(groups, ct)).Select(GroupDto.From));
    }

    private static UserRole? ParseRole(string? role) {
        if (string.Equals(role, nameof(UserRole.Student), StringComparison.OrdinalIgnoreCase))
            return UserRole.Student;
        if (string.Equals(role, nameof(UserRole.Teacher), StringComparison.OrdinalIgnoreCase))
            return UserRole.Teacher;

        return null;
    }
}