Общие поля сообщения
```
eventId
eventType
occurredAt
```
Производитель сохраняет событие в `outbox` в одной транзакции с изменением данных. Потребитель применяет изменение и добавляет `eventId`, `eventType` и `handledAt` в `handled_events` в одной транзакции. Уже обработанные события пропускаются. Отдельный DLQ не предусмотрен.

#### NewUserAdded
###### Producers:
- Identity
###### Consumers:
- ResultsService
- TestTakingService
###### Key: UserId
###### Body
```fsharp
type NewUserAdded = {
  UserId
  Role : Teacher | Student
  GroupId : Option<GroupId> // для Teacher — None
}
```

#### TestPublicationRequested
###### Producers:
- TestsCreationService
###### Consumers:
- TestsStorageService
###### Key:
`DraftId`
###### Body
```fsharp
type TestPublicationRequested = {
  PublicationId
  DraftId
  DraftRevision
  AuthorId
  Content : TestContent
}
```

`TestsCreationService` проверяет редакцию до отправки и сразу возвращает ошибки редактору. Из события читается снимок прошедшей проверку редакции со ссылками на версии вложений. Обработка повторной доставки по `PublicationId` сохраняет ту же опубликованную версию.

#### TestCreated
###### Producers:
- TestsStorageService
###### Consumers:
- TestsCreationService обновляет состояние запроса публикации.
- SessionsService сохраняет настройку показа результатов для создания сессий.
- TestTakingService сохраняет настройки для подготовки пула версии.
###### Key:
`TestVersionId`
###### Body
```fsharp
type TestCreated = {
  TestVersionId
  PublicationId
  DraftId
  AuthorId
  Name
  PublishedAt : Instant
  Settings : TestSettings
}
```

Публикуется после сохранения неизменяемой версии теста.

#### SessionUpdated
###### Producers:
- SessionsService публикует назначения, команды подготовки и изменения расписания.
- TestTakingService публикует рассчитанный список участников.
###### Consumers:
- TestTakingService читает `SessionScheduled`, `SessionPreparationRequested`, `SessionTimeChanged` и `SessionCancelled`.
- ResultsService читает `SessionPreparationRequested` для настройки показа результата, `SessionParticipantsListChanged` для ведомости, `SessionTimeChanged` и `SessionCancelled` для истории.
- MonitoringService читает `SessionParticipantsListChanged` для списка сессий и проверки доступа проводящего преподавателя к журналу.
###### Key:
`SessionId`
###### Body
```fsharp
type SessionScheduled = {
  SessionId
  SessionRevision
  TestVersionId
  SupervisorId
  SessionName
  GroupIds : Set<GroupId>
  StudentIds : Set<StudentId>
  StartsAt : Option<Instant>
  EndsAt : Option<Instant>
  MaxAttempts : Option<AttemptLimit>
}

type SessionPreparationRequested = {
  SessionId
  SessionRevision
  TestVersionId
  SupervisorId
  SessionName
  GroupIds : Set<GroupId>
  StudentIds : Set<StudentId>
  StartsAt : Option<Instant>
  EndsAt : Option<Instant>
  MaxAttempts : Option<AttemptLimit>
  ResultVisibility : ResultVisibility
}

type SessionTimeChanged = {
  SessionId
  SessionRevision
  StartsAt : Option<Instant>
  EndsAt : Option<Instant>
}

type SessionCancelled = {
  SessionId
  SessionRevision
  CancelledAt : Instant
}

type SessionParticipantsListChanged = {
  SessionId
  SessionRevision
  TestVersionId
  SupervisorId
  SessionName
  TestName : Option<TestName>
  GroupIds : Set<GroupId>
  ParticipantIds : Set<StudentId>
  StartsAt : Option<Instant>
  EndsAt : Option<Instant>
}
```

`SessionScheduled` позволяет `TestTakingService` учитывать будущие сессии до начала подготовки. `SessionsService` публикует `SessionPreparationRequested` за две минуты до запланированного старта или сразу по команде ручного запуска. В `ResultVisibility` передаётся настройка, которую скопировали из теста при создании сессии. `TestTakingService` объединяет `StudentIds` и студентов из `GroupIds` и публикует `SessionParticipantsListChanged` после сохранения состава. Для пустого списка `TestName` может отсутствовать. Потребители сравнивают `SessionRevision` отдельно для расписания и состава участников. После отмены результат незавершённой подготовки не открывает сессию.

#### SessionFinished
###### Producers:
- SessionsService публикует `SessionFinishRequested` по расписанию или команде преподавателя.
- TestTakingService публикует `SessionFinished` после закрытия приёма и фиксации всех сдач.
###### Consumers:
- TestTakingService читает `SessionFinishRequested` и завершает открытые попытки.
- SessionsService читает `SessionFinished` и обновляет расписание.
- ResultsService читает `SessionFinished` и фиксирует завершение сессии в ведомости.
###### Key:
`SessionId`
###### Body
```fsharp
type SessionFinishRequested = {
  SessionId
  SessionRevision
  CutoffAt : Instant
  Reason : Scheduled | Manual
}

type SessionFinished = {
  SessionId
  FinishedAt : Instant
  SubmittedAttemptCount : int
}
```

`TestTakingService` записывает `SessionFinished` после сохранения всех сдач и соответствующих `AttemptFinished` в outbox. В `SubmittedAttemptCount` входят предыдущие и принудительно завершённые сдачи. `ResultsService` дожидается этого количества уникальных `AttemptFinished` перед окончательным статусом «Не пройдено». Доставка событий из разных топиков может происходить в разном порядке.

#### AttemptFinished
###### Producers:
- TestTakingService
###### Consumers:
- GradingService
- MonitoringService
- ResultsService
###### Key:
`AttemptId`
###### Body
```fsharp
type AttemptFinished = {
  AttemptId
  SessionId
  TestVersionId
  StudentId
  SupervisorId
  AttemptNumber
  StartedAt : Instant
  FinishedAt : Instant
  Reason : SubmissionReason
  Questions : List<SubmittedQuestion>
}

type SubmissionReason = Manual | AttemptTimeout | SessionEnded

type SubmittedQuestion = {
  QuestionId
  Content : QuestionContent
  MaxScore : decimal
  AnswerPresentation : VariantAnswerPresentation
  Answer : Option<StudentAnswer>
  GradingRule : QuestionGradingRule
  ExpectedAnswer : Option<AnswerKey>
  Explanation : Option<QuestionExplanation>
}
```

Порядок списка `Questions` совпадает с выданным студенту вариантом. `VariantAnswerPresentation` сохраняет тип задания, видимые варианты, элементы или категории и их порядок. `QuestionContent` включает ссылки на версии вложений. Ручная проверка использует содержимое задания и ответ, автоматическая — сохранённые эталоны и правила. `GradingService` получает все данные для проверки из события. `MonitoringService` и `ResultsService` сохраняют нужные им поля попытки.

#### MonitoringLogsGathered
###### Producers:
- MonitoringService
###### Consumers:
- GradingService
###### Key:
`AttemptId`
###### Body
```fsharp
type MonitoringLogsGathered = {
  AttemptId
  SessionId
  StudentId
  LogId
  Status : Ready | Incomplete
  EventCount : int
  GatheredAt : Instant
}
```

Публикуется после сборки журнала по `AttemptFinished`. Отсутствие зарегистрированных сигналов отражается через `EventCount = 0`. Сервис проверки сохраняет ссылку и сводку, а кабинет преподавателя запрашивает содержимое журнала у `MonitoringService`.

#### AttemptGraded
###### Producers:
- GradingService
###### Consumers:
- ResultsService
###### Key:
`AttemptId`
###### Body
```fsharp
type AttemptGraded = {
  AttemptId
  SessionId
  StudentId
  GradeVersion
  Score : decimal
  MaxScore : decimal
  GradedAt : Instant
}
```

Публикуется после оценивания всех вопросов. После корректировки оценки отправляется новая версия с тем же `AttemptId` и большим `GradeVersion`.
