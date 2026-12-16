## Endpoints

###### Get: /sessions/{sessionId}/results

Таблица для преподавателя, который проводит сессию. Возвращает список назначенных студентов, число сданных попыток, состояние проверки каждой сдачи и выбранный итог. Для студента без сдач показывает «Не пройдено».

###### Get: /me/results

История результатов студента из JWT. Возвращает сессию и тест, сведения о сданных попытках, состояние проверки и итог с учётом настроек видимости.

###### Put: /sessions/{sessionId}/results/{studentId}/selected-attempt

Преподаватель, который проводит сессию, выбирает оценённую попытку этого студента для итога. Возвращает обновлённый итог.

```
attemptId
```

## BackgroundJobs

###### UpdateStudentIndex: on NewUserAdded

Пополняет локальный справочник студентов и групп.

###### ApplyResultVisibility: on SessionPreparationRequested

Сохраняет настройку показа результатов сессии, включая дату отложенного показа. Настройка применима после получения события, даже если список участников придёт позже. Пока настройка отсутствует, результаты студентам скрыты.

###### UpdateSessionRoster: on SessionParticipantsListChanged

Применяет переданный `TestTakingService` список участников по его ревизии. Строки таблицы преподавателя формируются из этого списка и сохранённых сдач, включая строки студентов, у которых ещё нет попыток.

###### UpdateSessionSchedule: on SessionTimeChanged / SessionCancelled

Обновляет время и отметку об отмене в истории результатов. Версия расписания учитывается отдельно от версии списка участников. Расписание можно сохранить до прихода списка.

###### UpdateAttemptResults: on AttemptFinished / AttemptGraded

По `AttemptFinished` добавляет сдачу. Пока у неё нет оценки, показывает «На проверке». По `AttemptGraded` добавляет или обновляет баллы по `AttemptId` и `GradeVersion`. При любом порядке доставки сходится к одному состоянию и считает каждую сдачу один раз. Автоматически выбирает лучшую оценённую попытку по доле набранных баллов. Выбор преподавателя сохраняет при поступлении новых оценок.

###### ApplySessionFinished: on SessionFinished

Сохраняет время закрытия и итоговое число сдач. Различает финальное «Не пройдено» и «На проверке» после получения всех уникальных `AttemptFinished`, указанных итоговым количеством. События из разных топиков могут дойти в разном порядке. `AttemptGraded` продолжает обновлять ведомость после закрытия.

## Entities

```fsharp
type ResultStudent = { StudentId; GroupId }

type ResultsSession = {
  SessionId
  Roster : Option<SessionRoster>
  ResultVisibility : Option<ResultVisibility>
  Schedule : Option<SessionSchedule>
  Closure : SessionClosure
}

type SessionRoster = {
  Revision : SessionRevision
  TestVersionId
  Supervisor : UserId
  SessionName
  TestName : Option<TestName>
  ParticipantIds : Set<StudentId>
}

type SessionSchedule = {
  Revision : SessionRevision
  StartsAt : Option<Instant>
  EndsAt : Option<Instant>
}

type SessionClosure =
  | Open
  | Cancelled(Instant)
  | Finished(at of Instant, submittedAttemptCount of int)

type ParticipantResult = {
  SessionId // составной ключ вместе со StudentId
  StudentId
  Attempts : Map<AttemptId, AttemptResult>
  Override : Option<ResultOverride>
}

type AttemptResult = {
  AttemptNumber : Option<AttemptNumber>
  FinishedAt : Option<Instant>
  Grade : Option<PublishedGrade>
}

type PublishedGrade = {
  Version : GradeVersion
  Score : decimal
  MaxScore : decimal
  GradedAt : Instant
}

type ResultOverride = {
  AttemptId
  ChangedBy : UserId
  ChangedAt : Instant
}
```

`AttemptResult` и `ResultOverride` — поля строки студента. Количество сдач и автоматический выбор итоговой попытки вычисляются из `Attempts`. Просмотр ведомости и публикация оценок студенту проверяют данные сохранённой сессии.
