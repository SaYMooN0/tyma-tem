using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace TestsStorageService.Core;

public sealed record TestCard(
    TestId TestId,
    Guid AuthorId,
    string Name,
    DateTimeOffset PublishedAt,
    bool Archived,
    NavigationMode Navigation,
    bool AllowAnswerEditing,
    AnswerOrder QuestionOrder,
    int? AttemptDurationSeconds,
    DateTimeOffset? ArchivedAt,
    TestCover? Cover,
    int BankQuestionCount,
    int VariantQuestionCount
);