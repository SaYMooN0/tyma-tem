## Endpoints

###### Get: /drafts

Возвращает черновики преподавателя для списка «Мои тесты». Карточка содержит ID, название, цвет, обложку и время последнего изменения.

###### Post: /drafts

Создаёт пустой черновик и возвращает его ID.

###### Get: /drafts/{draftId}

Возвращает черновик преподавателя целиком для редактора, включая вопросы, слоты и настройки.

###### Put: /drafts/{draftId}

Принимает содержимое черновика целиком. При сохранении допускаются пустые поля, незаполненные слоты и вопросы с незавершёнными вариантами ответа.

###### Post: /drafts/{draftId}/publish

Проверяет снимок редакции локально по общим правилам публикации. Если есть ошибки, сразу возвращает `422` со списком ошибок, привязанных к полям или вопросам. Для валидного снимка сохраняет `TestPublicationRequested` в outbox и возвращает `202 Accepted` с `publicationId`. `GET /drafts/{draftId}` показывает состояние запроса публикации и ID версии после получения `TestCreated`.

Правила проверки публикации и тесты к ним размещаются в общем .NET-проекте, на который ссылаются `TestsCreationService` и `TestsStorageService`. Сохранение черновиков допускает незаполненные поля и временно несогласованные данные.

Длительность всей попытки задаётся для самостоятельного теста. Для `SharedAndControlled` редактор скрывает общий лимит, а правила публикации не принимают его. У каждого вопроса управляемого теста можно задать свой лимит. При публикации он входит в неизменяемый снимок вопроса и передаётся в выданный вариант.

## BackgroundJobs

###### PublishOutbox: пока есть события на отправку

Отправляет `TestPublicationRequested` с исходным `EventId`.

###### ApplyPublicationResult: on TestCreated

Сохраняет ID опубликованной версии по `PublicationId`. Результат более раннего запроса не перезаписывает новый запрос публикации черновика.

## Entities

```fsharp
type TestDraft = {
  DraftId
  Author : UserId
  CreatedAt : Instant
  UpdatedAt : Instant
  Revision : DraftRevision
  Content : TestContent
  Publication : Option<DraftPublication>
}

type DraftPublication = {
  PublicationId
  DraftRevision
  RequestedAt : Instant
  PublishedVersion : Option<TestVersionId>
}
```

`TestContent` и его вложенные значения входят в строку черновика. Та же структура содержимого используется при публикации, после проверки полноты и согласованности.

```fsharp
type TestContent = {
  TestName
  Description
  Color
  Cover : Option<FileVersionId>
  Questions : List<Question>
  Structure : List<QuestionSlot>
  Settings : TestSettings
}

type Question = {
  QuestionId
  Content : List<ContentBlock>
  MaxPoints : decimal
  TimeLimit : Option<Duration>
  Explanation : QuestionExplanation
  Kind : QuestionKind
}

type QuestionKind =
  | SingleChoice(List<Choice>, correct of Option<ChoiceId>, AnswerOrder)
  | MultipleChoice(List<Choice>, correct of Set<ChoiceId>, AnswerOrder, Scoring)
  | Matching(items of List<Choice>, options of List<Choice>, matches of Map<ChoiceId, ChoiceId>, AnswerOrder)
  | Classification(items of List<Choice>, categories of List<Choice>, assignments of Map<ChoiceId, ChoiceId>, AnswerOrder)
  | Ordering(List<Choice>, correctOrder of List<ChoiceId>, AnswerOrder)
  | FreeInput(InputCheck)

type Choice = { ChoiceId; Text }
type AnswerOrder = Preserve | Random
type Scoring = FullOrZero | Proportional
type InputCheck = Manual | Regex(RegexExpression)

type QuestionSlot =
  | Fixed(QuestionSlotId, Option<QuestionId>)
  | Random(QuestionSlotId, List<QuestionId>)

type TestSettings = {
  Navigation : FreeNavigation | OnlyForward | SharedAndControlled
  QuestionOrder : Preserve | Random
  AllowAnswerEditing : bool
  AttemptDuration : Option<Duration>
  ResultVisibility : ResultVisibility
  CorrectAnswersVisibility : CorrectAnswersVisibility
}

type CorrectAnswersVisibility =
  | Never
  | AfterAttempt
  | AfterSession
  | AfterDate(Instant)
```
