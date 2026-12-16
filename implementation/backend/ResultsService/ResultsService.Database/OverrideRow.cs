namespace ResultsService.Database;

internal sealed class OverrideRow
{
    public Guid SessionId { get; init; }
    public Guid StudentId { get; init; }
    public Guid AttemptId { get; init; }
}