using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace TestsCreationService.Core;

public sealed record DraftDetails(
    DraftTestId DraftTestId,
    int Revision,
    TestContent Content,
    DraftPublication? Publication
);