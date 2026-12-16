using Dapper;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Tests.Rules;
using Shared.Domain.Tests;
using Shared.Infrastructure.Postgres;
using TestsCreationService.Core;

namespace TestsCreationService.Database;

internal sealed class PostgresAttachments(PlatformDatabase store) : IAttachments
{
    private sealed record Attachment(Guid ObjectKey, string FileName, string MimeType, long Size, string Kind)
    {
        public FileReference Reference() {
            var file = new FileReference(ObjectKey, FileName, MimeType, Size);
            return ContentRules.ValidFile(file, Kind) ? file : throw new InvalidDataException("Invalid attachment.");
        }
    }

    public async Task Register(UserId author, FileReference file, string kind, CancellationToken ct) {
        await using var db = await store.Open(ct);
        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO attachments(object_key,author_id,kind,file_name,mime_type,size)
            VALUES(@ObjectKey,@Author,@Kind,@FileName,@MimeType,@Size)
            """, new { file.ObjectKey, Author = author.Value, Kind = kind, file.FileName, file.MimeType, file.Size },
            cancellationToken: ct));
    }

    public async Task<FileReference?> Find(UserId author, Guid objectKey, CancellationToken ct) {
        await using var db = await store.Open(ct);
        var row = await db.QuerySingleOrDefaultAsync<Attachment>(new CommandDefinition("""
            SELECT object_key,file_name,mime_type,size,kind FROM attachments
            WHERE object_key=@ObjectKey AND (author_id=@Author OR published)
            """, new { ObjectKey = objectKey, Author = author.Value }, cancellationToken: ct));
        return row?.Reference();
    }

    internal static async Task<ErrOrNothing> Check(NpgsqlConnection db, NpgsqlTransaction tx, UserId author,
        TestContent content, CancellationToken ct) {
        var items = ContentRules.Attachments(content).ToArray();
        if (items.Length == 0) return new Ok();
        var rows = await db.QueryAsync<Attachment>(new CommandDefinition("""
            SELECT object_key,file_name,mime_type,size,kind FROM attachments
            WHERE object_key=ANY(@Keys) AND (author_id=@Author OR published)
            """, new { Keys = items.Select(x => x.attachment.Data.File!.ObjectKey).ToArray(), Author = author.Value },
            tx, cancellationToken: ct));
        var stored = rows.ToDictionary(row => row.ObjectKey);
        Dictionary<string, string[]> fields = [];
        foreach (var (attachment, path) in items) {
            var file = attachment.Data.File!;
            if (!stored.TryGetValue(file.ObjectKey, out var row) || row.Kind != ContentRules.Kind(attachment)
                || row.Reference() != file)
                fields[path] = ["Файл недоступен или его описание изменено."];
        }
        if (fields.Count != 0) return new Err(ErrKind.Validation, "invalid_attachment", "Проверьте вложения.", fields);
        return new Ok();
    }
}