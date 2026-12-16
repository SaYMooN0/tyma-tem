namespace Shared.IntegrationEvents;

public static class TopicNames
{
    public const string NewUserAdded = nameof(NewUserAdded);
    public const string TestPublicationRequested = nameof(TestPublicationRequested);
    public const string TestCreated = nameof(TestCreated);
    public const string SessionUpdated = nameof(SessionUpdated);
    public const string SessionFinished = nameof(SessionFinished);
    public const string AttemptFinished = nameof(AttemptFinished);
    public const string MonitoringLogsGathered = nameof(MonitoringLogsGathered);
    public const string AttemptGraded = nameof(AttemptGraded);
}