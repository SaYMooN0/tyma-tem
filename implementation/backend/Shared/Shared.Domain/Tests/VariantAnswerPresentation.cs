namespace Shared.Domain.Tests;

public sealed record VariantAnswerPresentation(
    QuestionType Kind,
    Choice[] Choices,
    Choice[] Items,
    Choice[] Categories
);