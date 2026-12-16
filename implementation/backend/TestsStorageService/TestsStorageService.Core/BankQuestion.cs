using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace TestsStorageService.Core;

public sealed record BankQuestion(
    TestId TestId,
    string TestName,
    Question Question
);