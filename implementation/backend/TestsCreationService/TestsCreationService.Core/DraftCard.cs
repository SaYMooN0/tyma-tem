using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace TestsCreationService.Core;

public sealed record DraftCard(
    DraftTestId DraftTestId,
    string? Name,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    TestCover? Cover,
    int BankQuestionCount,
    int VariantQuestionCount,
    NavigationMode Navigation,
    int? AttemptDurationSeconds
);