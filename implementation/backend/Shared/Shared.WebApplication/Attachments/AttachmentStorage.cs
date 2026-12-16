using HttpResults = Microsoft.AspNetCore.Http.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Minio.DataModel.Args;
using Minio.Exceptions;
using Minio;
using Shared.Domain.Errors;
using Shared.Domain.Tests.Rules;
using Shared.Domain.Tests;
using Shared.WebApplication.Results;

namespace Shared.WebApplication.Attachments;

public static class AttachmentStorage
{
    private const string Bucket = "question-files";

    public static IServiceCollection AddAttachmentStorage(this IServiceCollection services) =>
        services.AddSingleton<IMinioClient>(provider => {
            var config = provider.GetRequiredService<IConfiguration>();
            return new MinioClient().WithEndpoint(config["Minio:Endpoint"] ?? "minio:9000")
                .WithCredentials(config["Minio:AccessKey"] ?? throw new InvalidOperationException("Set Minio__AccessKey."),
                    config["Minio:SecretKey"] ?? throw new InvalidOperationException("Set Minio__SecretKey."))
                .WithSSL(config.GetValue<bool>("Minio:UseTls")).Build();
        });

    public static async Task EnsureBucket(this IMinioClient client, CancellationToken ct) {
        if (!await client.BucketExistsAsync(new BucketExistsArgs().WithBucket(Bucket), ct))
            await client.MakeBucketAsync(new MakeBucketArgs().WithBucket(Bucket), ct);
    }

    public static async Task<ErrOrNothing> Upload(this IMinioClient client, FileReference file, Stream data, CancellationToken ct) {
        try {
            await client.PutObjectAsync(new PutObjectArgs().WithBucket(Bucket).WithObject(file.ObjectKey.ToString())
                .WithStreamData(data).WithObjectSize(file.Size).WithContentType("application/octet-stream"), ct);
            return new Ok();
        }
        catch (Exception ex) when (Unavailable(ex, ct)) {
            return StorageUnavailable;
        }
    }

    public static async Task<IResult> Download(this IMinioClient client, HttpContext http, FileReference file, CancellationToken ct) {
        try {
            using var output = new MemoryStream(checked((int)file.Size));
            await client.GetObjectAsync(new GetObjectArgs().WithBucket(Bucket).WithObject(file.ObjectKey.ToString())
                .WithCallbackStream((stream, token) => stream.CopyToAsync(output, token)), ct);
            if (output.Length != file.Size) return ApiError.Result(StorageUnavailable);
            http.Response.Headers.XContentTypeOptions = "nosniff";
            http.Response.Headers.CacheControl = "private, no-store";
            http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            var mime = ContentRules.ValidFile(file, "image") || ContentRules.ValidFile(file, "audio")
                ? file.MimeType : "application/octet-stream";
            return HttpResults.File(output.GetBuffer(), mime, file.FileName, enableRangeProcessing: true);
        }
        catch (Exception ex) when (Unavailable(ex, ct)) {
            return ApiError.Result(StorageUnavailable);
        }
    }

    private static bool Unavailable(Exception exception, CancellationToken ct) =>
        !ct.IsCancellationRequested && exception is MinioException or HttpRequestException or TaskCanceledException;

    private static Err StorageUnavailable =>
        new(ErrKind.Unavailable, "storage_unavailable", "Хранилище файлов временно недоступно.");
}