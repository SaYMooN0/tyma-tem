namespace Shared.Domain.Tests;

public sealed record ResultVisibility(
    ResultVisibilityMode Mode,
    DateTimeOffset? At = null
);