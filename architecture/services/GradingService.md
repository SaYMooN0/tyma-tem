## Endpoints

###### Get: /attempts/{attemptId}/grading

Карточка сданной работы для преподавателя, который проводит сессию. Возвращает фактически выданные вопросы, ответы студента, эталоны, комментарии к вопросам, начисленные и максимальные баллы, состояние проверки и ссылку на журнал мониторинга, когда он собран.

###### Put: /attempts/{attemptId}/grades

Преподаватель сохраняет или исправляет ручные баллы за вопросы. Балл по вопросу лежит в диапазоне от нуля до его максимума. В ответе возвращается обновлённое состояние проверки.

```
questionGrades: [{ questionId, score: decimal }]
```

## BackgroundJobs

###### GradeSubmittedAttempt: on AttemptFinished

Сохраняет снимок `AttemptFinished` в работе по `AttemptId`. Автоматически начисляет баллы там, где это предусмотрено правилом вопроса. Пропущенный вопрос получает ноль. Вопрос со сданным ответом и ручным правилом ждёт преподавателя. Повторная доставка сдачи сохраняет уже выставленные баллы.

###### AttachMonitoringSummary: on MonitoringLogsGathered

Сохраняет сведения о журнале по `AttemptId` для карточки работы, в том числе при поступлении сигнала раньше `AttemptFinished`. Автоматическая и ручная проверка доступны в процессе сбора журнала.

###### PublishOutbox: while events are pending

Когда оценены все вопросы, сервис сохраняет оценку работы и `AttemptGraded` в outbox одной транзакцией. При исправлении опубликованной оценки увеличивает `GradeVersion` и ставит новый `AttemptGraded` в outbox для той же попытки. Джоба публикует события из outbox с их исходными `EventId`.

## Entities

```fsharp
type AttemptGrading = {
  AttemptId
  SessionId
  StudentId
  Submission : Option<SubmissionSnapshot>
  Monitoring : Option<MonitoringSummary>
  Grade : Option<PublishedGrade>
}

type SubmissionSnapshot = {
  TestVersionId
  Supervisor : UserId
  AttemptNumber
  FinishedAt : Instant
  Questions : List<GradingQuestion> // порядок выданного варианта
}

type GradingQuestion = {
  QuestionId
  Content : QuestionContent
  Explanation : Option<QuestionExplanation>
  AnswerPresentation : VariantAnswerPresentation
  StudentAnswer : Option<Answer>
  Rule : GradingRule
  ExpectedAnswer : Option<AnswerKey>
  MaxScore : decimal
  Score : QuestionScore
}

type QuestionScore =
  | PendingManual
  | Scored(points of decimal, source of Automatic | Manual)

type MonitoringSummary = {
  LogId
  Status : Ready | Incomplete
  EventCount : int
  GatheredAt : Instant
}

type PublishedGrade = {
  Version : GradeVersion
  Score : decimal
  MaxScore : decimal
  GradedAt : Instant
}
```

`SubmissionSnapshot`, `GradingQuestion`, `MonitoringSummary` и `PublishedGrade` — части записи работы. Карточка доступна после записи снимка сдачи. `Outbox` и `HandledEvents` описаны в [топиках Kafka](../kafka%20topics.md).
