using System.Xml.Linq;
using System.Xml;
using Shared.Domain.Errors;
using Shared.Domain.Serialization;

namespace Shared.Domain.Tests.Rules;

public static class ContentRules
{
    public const int MaxFileBytes = 16 * 1024 * 1024;

    public static bool ValidFile(FileReference file, string kind) =>
        file.ObjectKey != Guid.Empty && file.Size is > 0 and <= MaxFileBytes &&
        file.FileName is { Length: > 0 and <= 255 } && !string.IsNullOrWhiteSpace(file.FileName) &&
        !file.FileName.Any(c => char.IsControl(c) || c is '/' or '\\') &&
        file.MimeType is { Length: > 0 and <= 128 } && !file.MimeType.Any(char.IsControl) &&
        System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(file.MimeType, out _) &&
        kind switch {
            "image" => file.MimeType is "image/png" or "image/jpeg" or "image/webp" or "image/gif" or "image/avif",
            "audio" => file.MimeType is "audio/mpeg" or "audio/mp4" or "audio/ogg" or "audio/wav" or "audio/webm"
                or "audio/aac" or "audio/flac" or "audio/x-m4a" or "audio/x-wav",
            "file" => true,
            _ => false
        };

    public static string Kind(AttachmentItem item) => item switch {
        ImageItem => "image",
        AudioItem => "audio",
        FileItem => "file",
        _ => throw new InvalidDataException("Invalid attachment kind.")
    };

    public static ErrOrNothing CheckDraft(TestContent test) {
        List<PublicationIssue> issues = [];
        if (string.IsNullOrWhiteSpace(test.Name) || test.Name.Trim().Length > 200)
            issues.Add(new("name", "Укажите название от 1 до 200 символов."));
        ValidateCover(test, issues);
        var questions = test.Questions ?? [];
        for (var index = 0; index < questions.Length; index++) {
            if (questions[index] is not { } question) issues.Add(new($"questions[{index}]", "Заполните вопрос."));
            else Validate(question, $"questions[{index}]", false, issues);
        }
        var json = AppJson.Write(test);
        if (json.Replace("\\\\", "").Contains("\\u0000", StringComparison.Ordinal))
            issues.Add(new("content", "Удалите нулевой символ из текста."));
        if (System.Text.Encoding.UTF8.GetByteCount(json) > PublicationRules.MaxSnapshotBytes)
            issues.Add(new("content", "Общий размер теста превышает 2 МиБ."));
        if (issues.Count == 0) return new Ok();
        return new Err(ErrKind.Validation, "validation_failed", "Проверьте содержимое вопросов.",
            issues.GroupBy(issue => issue.Path).ToDictionary(group => group.Key, group => group.Select(i => i.Message).ToArray()));
    }

    public static void RequireValid(ContentItem[]? items, bool published) {
        if (items is null) return;
        List<PublicationIssue> errors = [];
        ValidateItems(items, "question", published, errors);
        if (errors.Count != 0) throw new InvalidDataException("Invalid stored question content.");
    }

    internal static void ValidateCover(TestContent test, List<PublicationIssue> issues) {
        if (test.Cover is null or {
            Preset: "hills" or "orbit" or "waves" or "steps" or "arches" or "prism" or "diamonds",
            File: null
        }) return;
        if (test.Cover is { Preset: null, File: { } file } && ValidFile(file, "image")) return;
        issues.Add(new("cover", "Выберите обложку из галереи или загрузите изображение."));
    }

    public static IEnumerable<ContentItem> Blocks(VariantAnswerPresentation presentation) =>
        presentation.Choices.Concat(presentation.Items).Concat(presentation.Categories)
            .Select(choice => choice?.Block).OfType<ContentItem>();

    public static IEnumerable<(AttachmentItem attachment, string path)> Attachments(TestContent test) {
        if (test.Cover?.File is { } cover) yield return (new ImageItem("cover", new(cover)), "cover");
        var index = 0;
        foreach (var question in test.Questions ?? []) {
            var path = $"questions[{index++}]";
            var blocks = question.ContentItems ?? [];
            for (var i = 0; i < blocks.Length; i++)
                if (blocks[i] is AttachmentItem { Data.File: not null } file)
                    yield return (file, $"{path}.contentItems[{i}]");
            foreach (var item in Blocks(AnswerRules.Presentation(question)))
                if (item is ImageItem { Data.File: not null } image) yield return (image, $"{path}.choices");
        }
    }

    internal static void Validate(Question question, string path, bool publishing, List<PublicationIssue> issues) {
        if (question.ContentItems is { } items) ValidateItems(items, path, publishing, issues, question.QuestionId);
        foreach (var block in Blocks(AnswerRules.Presentation(question))) {
            if (block is AudioItem or FileItem)
                issues.Add(new($"{path}.choices", "Аудио и файлы недоступны в ответах.", question.QuestionId));
            else ValidateItems([block], $"{path}.choices", publishing, issues, question.QuestionId);
        }
    }

    private static void ValidateItems(ContentItem[] items, string path, bool publishing,
        List<PublicationIssue> issues, Guid? questionId = null) {
        if (items.Length > 100 || (publishing && items.Length == 0))
            issues.Add(new($"{path}.contentItems", "Добавьте от 1 до 100 блоков.", questionId));
        HashSet<string> ids = [];
        for (var i = 0; i < items.Length; i++) {
            var item = items[i];
            var key = $"{path}.contentItems[{i}]";
            if (item is null || string.IsNullOrWhiteSpace(item.Id) || item.Id.Length > 128 || !ids.Add(item.Id)) {
                issues.Add(new(key, "Укажите уникальный идентификатор блока.", questionId));
                continue;
            }

            var valid = item switch {
                TextItem { Data.Html: { } html } => SafeHtml(html, publishing),
                FormulaItem { Data.Latex: { } latex } => ValidSource(latex, publishing),
                MermaidItem { Data.Source: { } source } => ValidSource(source, publishing),
                CodeItem { Data.Code: { } code } codeItem => ValidSource(code, publishing) &&
                    codeItem.Data.Language is "python" or "javascript" or "typescript" or "java" or "c" or "cpp"
                        or "csharp" or "fsharp" or "haskell" or "sql" or "json",
                AttachmentItem { Data: not null } attachment => attachment.Data.File is { } file
                    ? ValidFile(file, Kind(attachment)) : !publishing,
                _ => false
            };
            if (!valid) issues.Add(new(key, "Проверьте формат и содержимое блока.", questionId));
        }
    }

    private static bool ValidSource(string value, bool publishing) =>
        value.Length <= 128_000 && (!publishing || !string.IsNullOrWhiteSpace(value)) && !value.Contains('\0');

    private static bool SafeHtml(string html, bool publishing) {
        if (!ValidSource(html, publishing) || html.Contains("<!") || html.Contains("<?")) return false;
        // Only accept the canonical markup produced by the editor. Do not repair malformed input as a browser would.
        var fragment = html.Replace("<br>", "<br/>").Replace("&nbsp;", "&#160;");
        try {
            var root = XElement.Parse($"<root>{fragment}</root>", LoadOptions.PreserveWhitespace);
            if (publishing && string.IsNullOrWhiteSpace(root.Value)) return false;
            foreach (var tag in root.Descendants()) {
                if (tag.Name == "a") {
                    foreach (var attribute in tag.Attributes()) {
                        if (attribute.Name == "href" &&
                            (attribute.Value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                            attribute.Value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                            attribute.Value.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) &&
                            Uri.TryCreate(attribute.Value, UriKind.Absolute, out var uri)
                            && uri.Scheme is "http" or "https" or "mailto") continue;
                        if (attribute.Name == "target" && attribute.Value == "_blank") continue;
                        if (attribute.Name == "rel" && attribute.Value == "noopener noreferrer") continue;
                        return false;
                    }
                    if (tag.Attribute("target") is not null && tag.Attribute("rel") is null) return false;
                    continue;
                }
                if (tag.Name == "ol" && tag.Attributes().Count() == 1 && int.TryParse((string?)tag.Attribute("start"), out _))
                    continue;
                if (tag.HasAttributes || tag.Name.Namespace != XNamespace.None || tag.Name.LocalName is not
                    ("p" or "h1" or "h2" or "h3" or "br" or "strong" or "em" or "u" or "sup" or "sub" or "ul" or "ol" or "li"))
                    return false;
            }
            return true;
        }
        catch (XmlException) {
            return false;
        }
    }
}