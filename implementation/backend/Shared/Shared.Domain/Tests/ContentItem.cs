using System.Text.Json.Serialization;

namespace Shared.Domain.Tests;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TextItem), "text")]
[JsonDerivedType(typeof(FormulaItem), "formula")]
[JsonDerivedType(typeof(MermaidItem), "mermaid")]
[JsonDerivedType(typeof(CodeItem), "code")]
[JsonDerivedType(typeof(ImageItem), "image")]
[JsonDerivedType(typeof(AudioItem), "audio")]
[JsonDerivedType(typeof(FileItem), "file")]
public abstract record ContentItem(string Id);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TextItem(string Id, TextData Data) : ContentItem(Id);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FormulaItem(string Id, FormulaData Data) : ContentItem(Id);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MermaidItem(string Id, MermaidData Data) : ContentItem(Id);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CodeItem(string Id, CodeData Data) : ContentItem(Id);
public abstract record AttachmentItem(string Id, FileData Data) : ContentItem(Id);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ImageItem(string Id, FileData Data) : AttachmentItem(Id, Data);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AudioItem(string Id, FileData Data) : AttachmentItem(Id, Data);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FileItem(string Id, FileData Data) : AttachmentItem(Id, Data);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TextData(string Html);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FormulaData(string Latex);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MermaidData(string Source);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CodeData(string Code, string Language);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FileData([property: JsonRequired] FileReference? File);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FileReference(Guid ObjectKey, string FileName, string MimeType, long Size);