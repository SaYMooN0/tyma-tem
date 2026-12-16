using Microsoft.AspNetCore.Http;
using Shared.Domain.Errors;
using Shared.Domain.Serialization;

namespace Shared.WebApplication.Results;

public static class ApiError
{
    public static IResult Result(Err error) =>
        Result(error.Kind switch {
            ErrKind.InvalidRequest => StatusCodes.Status400BadRequest,
            ErrKind.Validation => StatusCodes.Status422UnprocessableEntity,
            ErrKind.Unauthenticated => StatusCodes.Status401Unauthorized,
            ErrKind.Forbidden => StatusCodes.Status403Forbidden,
            ErrKind.NotFound => StatusCodes.Status404NotFound,
            ErrKind.Conflict => StatusCodes.Status409Conflict,
            ErrKind.Unavailable => StatusCodes.Status503ServiceUnavailable,
            ErrKind.Gone => StatusCodes.Status410Gone,
            ErrKind.Throttled => StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status500InternalServerError
        }, error.Code, error.Message, error.Details);

    public static IResult Result(int status, string code, string message, object? fields = null) {
        var errKey = string.Concat(code.Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
        object response = fields is null ? new { isOk = false, errKey, message }
            : new { isOk = false, errKey, fields, message };
        return Microsoft.AspNetCore.Http.Results.Json(response, AppJson.Options, statusCode: status);
    }
}