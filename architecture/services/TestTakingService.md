## Endpoints
###### Get: /sessions/{sessionId}/runtime

Возвращает состояние прохождения и его версию для SSE. Преподавателю возвращает список ожидаемых участников и число уникальных подключившихся студентов. Студенту возвращает состояние допуска, оставшееся число попыток, активную попытку и доступный вопрос. Вопрос управляемого запуска доступен студенту после допуска и выхода из ожидания. Показ эталона определяется состоянием показа и настройками видимости.

###### Get: /sessions/{sessionId}/events

Поток SSE по сессии. Обновления преподавателя включают присутствие участников. При переподключении клиент может восстановить актуальное состояние через `/runtime`.

###### Post: /sessions/{sessionId}/runs

Запускает новое управляемое прохождение подготовленной сессии по команде преподавателя. Запуск начинает работу в состоянии ожидания («нулевой вопрос»), использует общий вариант и получает свой шестизначный код. Преподаватель видит код и QR входа. На экране ожидания показывается счётчик подключившихся, вопрос ещё скрыт.

###### Post: /sessions/{sessionId}/runs/{runId}/join

Принимает шестизначный код. Ручной ввод и переход по QR используют одну проверку. Сервис сверяет учётную запись студента, состав участников, состояние запуска и код, ограничивает частоту неверных попыток и сохраняет допуск для пары «студент и запуск». Повторный вход в тот же запуск восстанавливает допуск. После завершения запуска его код недействителен.

###### Post: /sessions/{sessionId}/runs/{runId}/finish

Завершает текущий управляемый запуск и фиксирует его открытые попытки. Сессия остаётся доступной для следующего запуска.

###### Put: /sessions/{sessionId}/current-question

```text
position: int
```

Открывает первый вопрос из состояния ожидания или переключает текущий вопрос. При наличии лимита времени сервер фиксирует дедлайн вопроса. Изменение сохраняется до отправки SSE. Истечение таймера закрывает приём на текущий вопрос, переходом управляет преподаватель.

###### Put: /sessions/{sessionId}/answers-acceptance

```text
accepting: bool
```

Открывает или закрывает приём ответов на текущий вопрос управляемого прохождения.

###### Post: /sessions/{sessionId}/reveal-current-answer

Открывает студентам разбор текущего вопроса по команде преподавателя.

###### Post: /sessions/{sessionId}/pause

Приостанавливает прохождение, приём ответов и таймер текущего вопроса.

###### Post: /sessions/{sessionId}/resume

Возобновляет прохождение и продолжает таймер с оставшегося времени.

###### Post: /attempts/start

```text
sessionId
```

Проверяет доступ студента, окно прохождения и лимит попыток. В самостоятельном режиме берёт свободный вариант из пула опубликованного теста. При пустом пуле синхронно запрашивает три варианта у `TestsStorageService`, выдаёт один и добавляет два в пул. В управляемом режиме использует общий вариант текущего запуска после допуска по коду или QR. Назначение варианта и создание попытки выполняются атомарно. Повторный запрос возвращает существующую активную попытку. Для активной попытки сервис выдаёт короткоживущий подписанный токен мониторинга с `AttemptId`, `SessionId` и `StudentId`.

###### Get: /attempts/{attemptId}

Возвращает вопросы и порядок выданного варианта, сохранённые ответы, текущую позицию и дедлайн для восстановления страницы. Для активной попытки обновляет токен мониторинга. В управляемом режиме студент видит только разрешённые вопросы. При режиме `AfterSession` эталоны выдаются после фактического закрытия сессии.

###### Put: /attempts/{attemptId}/answers/{questionId}

```text
answer: Answer
```

Проверяет принадлежность вопроса к варианту, навигацию, право изменения ответа, состояние приёма и дедлайн вопроса. В состоянии ожидания ответ принять нельзя. Подтверждает запись после сохранения.

###### Put: /attempts/{attemptId}/position

```text
position: int
```

Проверяет правила навигации в самостоятельном режиме и сохраняет позицию для восстановления попытки.

###### Post: /attempts/{attemptId}/submit

Фиксирует сохранённые ответы и причину `Manual`. Записывает `AttemptFinished` в outbox одной транзакцией со сдачей.

## BackgroundJobs
###### UpdateStudentIndex: при NewUserAdded

Сохраняет ID и группу для студентов. Локальный индекс используется при подготовке сессии.

###### ApplyPublishedTest: при TestCreated

Сохраняет название и настройки опубликованной версии для определения режима и расчёта запаса. Эту же информацию можно восстановить из ответа генератора вариантов.

###### PrepareSession: при SessionPreparationRequested

Объединяет переданные `StudentIds` и студентов найденных `GroupIds` и сохраняет список для допуска. Если сессия уже открыта, добавляет новых участников с сохранением текущего запуска и начатых попыток. После сохранения состава ставит `SessionParticipantsListChanged` в outbox. Для самостоятельного прохождения учитывает по одному варианту на участника при расчёте потребности пула, для управляемого — один на общий запуск. При ручном запуске сессия открывается по команде `SessionsService` после подготовки состава.

###### ApplyScheduleUpdates: при SessionScheduled, SessionTimeChanged и SessionCancelled

Поддерживает локальное расписание по опубликованным версиям тестов. При отмене закрывает допуск к прохождению.

###### RefillVariantPool: при подготовке и периодически

Сначала использует свободные варианты из пула версии. Если не хватает `N > 0` вариантов на ближайшие запуски или повторные попытки, запрашивает `N + 1 + ceil(N × 0,05)` через `POST /internal/tests/{testVersionId}/variants`, разбивая итоговое количество на пачки до 100. Пачки записываются со стабильным `BatchId`, чтобы фоновая задача могла повторить сбойный запрос. Сервис сохраняет варианты и помечает пачку применённой одной транзакцией. Повтор уже применённой пачки не возвращает выданный вариант в пул. Сессии, которым варианты нужны раньше, учитываются первыми. Свободные варианты остаются доступными остальным сессиям этой версии.

###### DeleteUnusedVariantPools: периодически

Удаляет свободные варианты версии, если по локальному расписанию для неё нет запланированных запусков. Выданные варианты остаются в попытках и активных управляемых запусках.

###### OpenScheduledSessions: при наступлении запланированного старта

Открывает сессию с сохранённым составом в момент запланированного старта.

###### CloseSession: при SessionFinishRequested

Закрывает допуск к началу попыток и приём ответов. Фиксирует оставшиеся открытые попытки с причиной `SessionEnded` и записывает для каждой `AttemptFinished` в outbox. После фиксации всех сдач ставит туда `SessionFinished` с количеством сданных попыток. Закрытие повторяемо, в том числе после сбоя посреди обработки. При проверке доступа к попытке сервер также учитывает запланированный дедлайн, если команда закрытия ещё в пути.

###### FinishExpiredAttempts: при наступлении дедлайна

Фиксирует ответы в незавершённых попытках с истёкшим дедлайном и записывает `AttemptFinished` с причиной `AttemptTimeout` в outbox. При любом способе сдачи счётчик завершённых попыток увеличивается один раз вместе с фиксацией сдачи.

###### PublishOutbox: пока есть события на отправку

Публикует события в Kafka. После подтверждения публикации `AttemptFinished` ставит `Sent` у попытки. Повторная отправка использует ID исходного события.

###### DeleteSentAttempts: периодически

Удаляет завершённые попытки с `Sent`, если с завершения прошли сутки. Счётчик `AttemptsUsed` хранится у участника и сохраняет лимит и нумерацию после очистки.

###### ExpirePresence: при истечении времени подключения

Обновляет краткоживущее состояние присутствия для подключений к SSE. Студент считается подключённым, пока у него есть хотя бы одно живое соединение.

## Entities

```fsharp
type Student = { StudentId; GroupId }

type SessionRuntime = {
  SessionId
  TestVersionId
  Supervisor : UserId
  SessionName
  TestName : Option<TestName>
  GroupIds : Set<GroupId>
  StudentIds : Set<StudentId>
  Revision : SessionRevision
  StateVersion
  Start : SessionTime
  End : SessionTime
  MaxAttempts : Option<AttemptLimit>
  Settings : Option<RuntimeTestSettings>
  Status : RuntimeStatus
  ActiveRun : Option<ControlledRun>
}

type RuntimeStatus =
  | Scheduled
  | Preparing
  | Ready
  | Running
  | Paused(since of Instant)
  | Closing(cutoff of Instant)
  | Finished(at of Instant)
  | Cancelled

type ControlledRun = {
  RunId
  CurrentPosition : Option<int> // None — экран ожидания
  QuestionDeadline : Option<Instant>
  QuestionTimeRemainingWhilePaused : Option<Duration>
  AcceptingAnswers : bool
  RevealedPositions : Set<int>
  Variant : VariantSnapshot
}

type SessionParticipant = {
  SessionId
  StudentId
  AttemptsUsed : int
  SubmittedAttempts : int
}

type VariantPool = {
  TestVersionId
  TestName : Option<TestName>
  Settings : Option<RuntimeTestSettings>
  Batches : Map<BatchId, VariantBatch>
}

type VariantBatch = { Count : int; State : Pending | Applied }

type PooledVariant = {
  VariantId
  TestVersionId
  Questions : List<QuestionSnapshot>
}

type TestTakingAttempt = {
  AttemptId
  SessionId
  StudentId
  Run : Option<RunId>
  AttemptNumber
  Variant : VariantSnapshot
  Answers : Map<QuestionId, Answer>
  CurrentPosition : int
  StartedAt : Instant
  Deadline : Option<Instant> // Дедлайн самостоятельной попытки
  State : AttemptState
}

type AttemptState =
  | InProgress
  | Finished(at of Instant, reason of SubmissionReason, sent of bool)

type SubmissionReason = Manual | AttemptTimeout | SessionEnded

type VariantSnapshot = {
  VariantId
  TestVersionId
  Questions : List<QuestionSnapshot>
}

type RuntimeTestSettings = {
  Navigation : FreeNavigation | OnlyForward | SharedAndControlled
  AllowAnswerEditing : bool
  AttemptDuration : Option<Duration> // Лимит самостоятельного прохождения
  CorrectAnswersVisibility : CorrectAnswersVisibility
}
```

У `SessionParticipant` составной ключ `(SessionId, StudentId)`. `PooledVariant` хранит свободные варианты по `TestVersionId`. При выдаче сервис удаляет строку пула одновременно с сохранением снимка у попытки или общего запуска. `QuestionSnapshot` содержит текст и материалы вопроса, порядок вариантов ответа, эталон и правила оценивания. Снимок варианта, ответы и поля `ActiveRun` хранятся внутри соответствующих записей. Подключения SSE живут отдельно от таблиц. Outbox и журнал обработанных событий используют общую схему из [описания Kafka](../kafka%20topics.md).
