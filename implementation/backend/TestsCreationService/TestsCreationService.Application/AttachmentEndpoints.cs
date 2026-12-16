using Microsoft.AspNetCore.Mvc;
using Minio;
using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Tests.Rules;
using Shared.Domain.Tests;
using Shared.Domain.Users;
using Shared.WebApplication.Attachments;
using Shared.WebApplication.Results;
using TestsCreationService.Core;

namespace TestsCreationService.Application;

internal static class AttachmentEndpoints
{
    internal static void MapAttachments(this WebApplication app) {
        var files = app.MapGroup("/attachments").RequireAuthorization("Teacher");
        files.MapPost("", Upload).WithMetadata(new RequestSizeLimitAttribute(ContentRules.MaxFileBytes));
        files.MapGet("/{objectKey:guid}", Get);
    }

    private static async Task<IResult> Upload(string fileName, string kind, HttpContext http, IAttachments files,
        IMinioClient storage, CancellationToken ct) {
        if (http.GetUserCtx() is not TeacherUserCtx teacher) return TypedResults.Forbid();
        if (http.Request.ContentLength > ContentRules.MaxFileBytes)
            return ApiError.Result(413, "payload_too_large", "Размер файла ограничен 16 МиБ.");
        var mime = http.Request.ContentType?.Split(';')[0].Trim().ToLowerInvariant() ?? "application/octet-stream";
        using var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];
        while (await http.Request.Body.ReadAsync(chunk, ct) is var length && length > 0) {
            if (buffer.Length + length > ContentRules.MaxFileBytes)
                return ApiError.Result(413, "payload_too_large", "Размер файла ограничен 16 МиБ.");
            buffer.Write(chunk, 0, length);
        }
        var file = new FileReference(Guid.NewGuid(), fileName, mime, buffer.Length);
        if (!ContentRules.ValidFile(file, kind))
            return ApiError.Result(new Err(ErrKind.Validation, "invalid_attachment", "Проверьте файл.",
                new Dictionary<string, string[]> { ["file"] = ["Проверьте имя, размер и формат файла."] }));
        buffer.Position = 0;
        if (await storage.Upload(file, buffer, ct) is Err error) return ApiError.Result(error);
        await files.Register(teacher.UserId, file, kind, ct);
        return ApiSuccess.Ok(file);
    }

    private static async Task<IResult> Get(Guid objectKey, HttpContext http, IAttachments files,
        IMinioClient storage, CancellationToken ct) {
        if (http.GetUserCtx() is not TeacherUserCtx teacher) return TypedResults.Forbid();
        var file = await files.Find(teacher.UserId, objectKey, ct);
        return file is null ? ApiError.Result(404, "attachment_not_found", "Вложение не найдено.")
            : await storage.Download(http, file, ct);
    }
}