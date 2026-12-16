using Shared.Domain.Errors;

namespace TestsCreationService.Core;

public static class DraftErrors
{
    public static Err NotFound { get; } = new(ErrKind.NotFound, "draft_not_found", "Черновик недоступен.");
    public static Err RevisionChanged { get; } = new(ErrKind.Conflict, "draft_revision_changed", "Черновик изменился. Откройте свежую редакцию.");
    public static Err RevisionRequired { get; } = Err.Field("missing_draft_revision", "revision", "Укажите редакцию черновика.");
}