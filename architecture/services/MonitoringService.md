## Endpoints

###### Post: /attempts/{attemptId}/monitoring-events

Принимает пачку браузерных сигналов и возвращает ID событий, принятых или уже сохранённых ранее. Браузер передаёт токен мониторинга как Bearer-токен. `MonitoringService` проверяет его открытым ключом `TestTakingService` и проверяет срок, адресата `MonitoringService` и совпадение `AttemptId` с маршрутом. Студента и сессию определяет по подписанным полям. Эндпоинт подтверждает событие после сохранения.

```fsharp
type MonitoringEventInput = {
  EventId
  PageInstanceId
  Sequence : int64
  OccurredAt : Instant
  Question : Option<QuestionId>
  Signal : MonitoringSignal
}
```

###### Get: /sessions/{sessionId}/monitoring-events

Журнал для преподавателя, который проводит сессию. Возвращает принятые сигналы с временем, ID студента и попытки и контекстом вопроса. В общем журнале клиент может передать `after` по времени приёма сервером и число известных сигналов `known`. При совпадении количества возвращаются только новые сигналы с `delta=true`. Если изменилась более ранняя часть журнала, клиент заново получает снимок. События браузера и [действия на сервере](TestTakingService.md) объединяются по попытке и вопросу. Сами сигналы не участвуют в оценивании.

###### Get: /attempts/{attemptId}/monitoring-events

Журнал конкретной попытки для преподавателя, который проводит сессию. Возвращает сигналы и состояние сбора журнала.

## BackgroundJobs

###### UpdateSessionAccess: on SessionParticipantsListChanged

Запоминает проводящего преподавателя по актуальной ревизии сессии для проверки доступа к журналу.

###### ScheduleLogGathering: on AttemptFinished

По `AttemptId` фиксирует время завершения попытки и ставит журнал на сбор. Окно после сдачи позволяет принять события, которые браузер успел записать до завершения, но отправил позднее.

###### GatherAttemptLogs: periodically

После окончания окна собирает принятые события попытки и публикует `MonitoringLogsGathered` через outbox. Пустой журнал тоже получает ID. Сигналы описывают действия, наблюдаемые браузером, например потерю фокуса или перезагрузку страницы.

###### PublishOutbox: while events are pending

Отправляет `MonitoringLogsGathered` с исходным `EventId` записи outbox.

## Entities

```fsharp
type MonitoredSession = {
  SessionId
  Supervisor : UserId
  ParticipantsRevision : SessionRevision
}

type AttemptMonitoring = {
  AttemptId // также идентификатор журнала
  SessionId
  StudentId
  State : MonitoringState
}

type MonitoringState =
  | Collecting
  | WaitingForBufferedEvents(finishedAt of Instant, gatherAfter of Instant)
  | Gathered(at of Instant, eventCount of int, status of Ready | Incomplete)

type MonitoringEvent = {
  EventId // сохраняется при повторной отправке
  AttemptId
  PageInstanceId
  Sequence : int64
  OccurredAt : Instant
  ReceivedAt : Instant
  Question : Option<QuestionId>
  Signal : MonitoringSignal
}

type MonitoringRegion = Test | Other

type MonitoringSignal =
  | VisibilityChanged(visible of bool, duration of Option<Duration>)
  | FocusChanged(focused of bool, duration of Option<Duration>)
  | PageReloaded
  | TextSelected(MonitoringRegion, characterCount of int)
  | ContextMenuOpened(MonitoringRegion)
  | TextCopied(MonitoringRegion, characterCount of int)
  | TextCut(MonitoringRegion, characterCount of int)
  | TextPasted(MonitoringRegion, text of string)
  | SuspectedScreenshot(Shortcut)
  | SuspectedDevTools(Shortcut | Geometry)

// В событии браузера Duration передаётся в миллисекундах.
```

`State` и `Signal` — поля соответствующих таблиц. Сервер подтверждает браузерное событие после сохранения и дедуплицирует повторы по `EventId`.
