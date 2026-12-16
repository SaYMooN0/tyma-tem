## Endpoints
###### Get: /sessions

Фильтры `testVersionId`, `from`, `to`. Студенту доступны назначения его группы или назначения, где его ID указан явно. Для преподавателя возвращаются сессии, которые он проводит. Карточка расписания содержит ID сессии и версии теста, название, окно прохождения и отметку об отмене. Текущее состояние прохождения показывает `TestTakingService`.

###### Get: /sessions/{sessionId}

Настройки выбранной сессии, выбранные группы, ID отдельно добавленных студентов и расписание для карточки и формы редактирования.

###### Post: /sessions

```text
testVersionId
name: string
groupIds: Set<GroupId>
studentIds: Set<StudentId>
start: Scheduled(At) | Manual
end: Scheduled(At) | Manual
maxAttempts: int? // null — без ограничения
```

Создаёт сессию для выбранной опубликованной версии, копирует из неё `ResultVisibility` вместе с датой показа, если она задана, и ставит `SessionScheduled` в outbox. `SupervisorId` берётся из JWT организатора. Настройка версии доступна локально после `TestCreated`.

###### Patch: /sessions/{sessionId}

```text
name?: string
groupIds?: Set<GroupId>
studentIds?: Set<StudentId>
start?: Scheduled(At) | Manual
end?: Scheduled(At) | Manual
```

Сохраняет изменения расписания и назначений, увеличивает `Revision`. Новое расписание передаёт через `SessionTimeChanged`. После добавления группы или студента в уже открытую сессию публикует `SessionPreparationRequested` с актуальными `GroupIds` и `StudentIds` для обновления допуска.

###### Post: /sessions/{sessionId}/start

Запрашивает подготовку и запуск сессии в режиме `Manual`. Команда ставит `SessionPreparationRequested` в outbox и возвращает подтверждение приёма. Готовность прохождения видна в `TestTakingService`.

###### Post: /sessions/{sessionId}/cancel

Фиксирует отмену преподавателем и публикует `SessionCancelled`.

###### Post: /sessions/{sessionId}/finish

Принимает команду проводящего преподавателя. Сохраняет запрос на закрытие и ставит `SessionFinishRequested` в outbox. Повторный запрос возвращает состояние ранее принятой команды.

## BackgroundJobs
###### ApplyPublishedTest: при TestCreated

Сохраняет настройку показа результатов опубликованной версии, чтобы копировать её при назначении сессии.

###### RequestScheduledPreparation: за 2 минуты до запланированного старта

Выбирает актуальные неотменённые сессии, сохраняет `PreparationRequestedRevision` вместе с записью `SessionPreparationRequested` в outbox. В сообщение входит сохранённый `ResultVisibility`. Если перенос приблизил старт и до него осталось меньше двух минут, запрос подготовки ставится в outbox сразу. При ручном запуске `SessionPreparationRequested` создаётся по команде преподавателя.

###### PublishOutbox: пока есть события на отправку

Публикует события расписания в `SessionUpdated`, команды закрытия в `SessionFinished` и отмечает записи outbox после подтверждения Kafka.

###### RequestScheduledFinish: при наступлении запланированного окончания

Ставит `SessionFinishRequested` в outbox для актуальной неотменённой сессии. В одной транзакции проверяет действующее расписание и переводит сессию в состояние `FinishRequested`. После принятия команды сессия закрывается по зафиксированному дедлайну. Ручная команда использует то же событие.

###### ApplySessionFinished: при SessionFinished

Сохраняет подтверждённое время закрытия в расписании.

## Entities

```fsharp
type Session = {
  SessionId
  TestVersionId
  Supervisor : UserId
  SessionName
  GroupIds : Set<GroupId>
  StudentIds : Set<StudentId>
  Start : SessionTime
  End : SessionTime
  MaxAttempts : Option<AttemptLimit>
  ResultVisibility : ResultVisibility
  Revision : SessionRevision
  PreparationRequestedRevision : Option<SessionRevision>
  Closure : SessionClosure
}

type SessionClosure =
  | Open
  | FinishRequested(Instant)
  | Finished(Instant)
  | Cancelled(Instant)

type SessionTime =
  | Scheduled(Instant)
  | Manual

type ResultVisibility =
  | Visible
  | Hidden
  | VisibleAfterDate(Instant)

type PublishedTestSettings = {
  TestVersionId
  ResultVisibility : ResultVisibility
}
```

`Start` и `End` можно хранить как составные поля с режимом и временем. Outbox использует общую схему из [описания Kafka](../kafka%20topics.md).
