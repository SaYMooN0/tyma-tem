using System.Text.Json.Nodes;
using System.Text.Json;
using Shared.Domain.Ids;
using Shared.Domain.Users;
using Shared.Domain;
using Shared.IntegrationEvents;

namespace IdentityService.Tests;

public sealed class KafkaEventSerializationTests
{
    [Test]
    public async Task IdentityEventRemainsFlatAndRoundTripsThroughTheClosedHierarchy() {
        var original = new NewUserAdded(Guid.NewGuid(), UserRole.Student, "ЭФБО-01-24");
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var json = EventEnvelope.Write(id, now, original);
        var parsed = EventEnvelope.Parse(json);

        using var document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.GetProperty("eventType").GetString()).IsEqualTo(nameof(NewUserAdded));
        await Assert.That(document.RootElement.GetProperty("userId").GetGuid()).IsEqualTo(original.UserId);
        await Assert.That((await Assert.That(parsed.Body).IsTypeOf<NewUserAdded>())).IsEqualTo(original);
        await Assert.That(parsed.EventId).IsEqualTo(id);
        await Assert.That(parsed.OccurredAt).IsEqualTo(now);
    }

    [Test]
    public async Task TestEventCanBeReadWithTheDiscriminatorAfterThePayload() {
        var original = new TestCreated(TestId.Create(Guid.NewGuid()), Guid.NewGuid(), DraftTestId.Create(Guid.NewGuid()),
            Guid.NewGuid(), "Example", DateTimeOffset.UtcNow, new());
        var json = JsonNode.Parse(EventEnvelope.Write(Guid.NewGuid(), DateTimeOffset.UtcNow, original))!.AsObject();
        await Assert.That(json["testId"]!.GetValue<Guid>()).IsEqualTo(original.TestId.Value);
        await Assert.That(json["draftTestId"]!.GetValue<Guid>()).IsEqualTo(original.DraftTestId.Value);
        await Assert.That(json.ContainsKey("testVersionId")).IsFalse();
        await Assert.That(json.ContainsKey("draftId")).IsFalse();

        var discriminator = json["eventType"]!.DeepClone();
        json.Remove("eventType");
        json.Add("eventType", discriminator);

        await Assert.That((await Assert.That(EventEnvelope.Parse(json.ToJsonString()).Body).IsTypeOf<TestCreated>())).IsEqualTo(original);
    }
}