using System.Text.Json.Serialization;

namespace Shared.IntegrationEvents;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "eventType")]
[JsonDerivedType(typeof(NewUserAdded), nameof(NewUserAdded))]
[JsonDerivedType(typeof(TestPublicationRequested), nameof(TestPublicationRequested))]
[JsonDerivedType(typeof(TestCreated), nameof(TestCreated))]
[JsonDerivedType(typeof(SessionScheduled), nameof(SessionScheduled))]
[JsonDerivedType(typeof(SessionPreparationRequested), nameof(SessionPreparationRequested))]
[JsonDerivedType(typeof(SessionTimeChanged), nameof(SessionTimeChanged))]
[JsonDerivedType(typeof(SessionCancelled), nameof(SessionCancelled))]
[JsonDerivedType(typeof(SessionParticipantsListChanged), nameof(SessionParticipantsListChanged))]
[JsonDerivedType(typeof(SessionFinishRequested), nameof(SessionFinishRequested))]
[JsonDerivedType(typeof(SessionFinished), nameof(SessionFinished))]
[JsonDerivedType(typeof(AttemptFinished), nameof(AttemptFinished))]
[JsonDerivedType(typeof(MonitoringLogsGathered), nameof(MonitoringLogsGathered))]
[JsonDerivedType(typeof(AttemptGraded), nameof(AttemptGraded))]
public closed record IntegrationEvent;