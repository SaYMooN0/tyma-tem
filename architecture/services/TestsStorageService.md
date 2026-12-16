## Endpoints

###### Get: /tests

Возвращает опубликованные тесты для каталога и выбора при назначении сессии. В карточке есть `testVersionId`, автор, название, цвет, обложка и признак архива. Фильтр архива позволяет открыть архив отдельно.

###### Get: /tests/{testVersionId}

Возвращает опубликованное содержимое для преподавательского просмотра и копирования в новый черновик.

###### Put: /tests/{testVersionId}/archived
```
archived: bool
```

Изменяет видимость версии в каталоге. Ссылки существующих сессий продолжают указывать на эту версию.

###### Get: /question-bank

Возвращает вопросы из опубликованных тестов вне архива. Для поиска и выбора в редакторе выдаёт содержимое вопроса, его тип, балл и данные исходного теста.

###### Post: /internal/tests/{testVersionId}/variants
```
batchId
count: int // От 1 до 100.
```

Возвращает название и настройки опубликованного теста и `count` вариантов с ID, упорядоченными вопросами и вариантами ответа, правилами проверки, эталонами и максимальным баллом. `TestTakingService` добавляет варианты в пул опубликованной версии. Повтор с теми же `testVersionId`, `batchId` и `count` возвращает те же варианты. Генерация использует неизменяемые правила версии теста и стабильное начальное значение для каждого индекса в пачке.

Эталоны доступны в служебном контракте. Клиент прохождения получает свой вид вопроса через `TestTakingService`.

## BackgroundJobs

###### PublishRequestedTest: on TestPublicationRequested

Проверяет полученный снимок теми же правилами общего .NET-проекта, что и `TestsCreationService` перед публикацией. Затем сохраняет опубликованную версию и `TestCreated` в outbox одной транзакцией. Повторный запрос с тем же `PublicationId` относится к уже сохранённой версии.

###### PublishOutbox

Отправляет `TestCreated` после сохранения опубликованной версии. При повторной отправке используется тот же `EventId`.

## Entities

```fsharp
type PublishedTest = {
  TestVersionId
  PublicationId // уникален
  SourceDraft : DraftId
  Author : UserId
  PublishedAt : Instant
  ArchivedAt : Option<Instant>
  VariantGeneratorVersion
  Content : TestContent
}
```

`TestContent` описан в [[architecture/services/TestsCreationService#Entities|TestsCreationService]]. Содержимое и версия генератора закрепляются при публикации. Банк собирается по сохранённому содержимому. Свободные варианты хранит `TestTakingService` по `TestVersionId`.
