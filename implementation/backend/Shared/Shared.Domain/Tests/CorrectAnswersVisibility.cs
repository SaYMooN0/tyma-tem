namespace Shared.Domain.Tests;

public sealed record CorrectAnswersVisibility(
    CorrectAnswersVisibilityMode Mode,
    DateTimeOffset? At = null
);