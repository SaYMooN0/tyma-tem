namespace Shared.Domain.Tests.Rules;

public sealed record PublicationIssue(
    string Path,
    string Message,
    Guid? QuestionId = null
);