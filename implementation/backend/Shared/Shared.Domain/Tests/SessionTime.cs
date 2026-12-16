namespace Shared.Domain.Tests;

public sealed record SessionTime(
    SessionTimeMode Mode,
    DateTimeOffset? At = null
);