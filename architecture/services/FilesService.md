## Endpoints

###### Post: /files

Принимает файл редактора и возвращает `fileVersionId`, имя, тип и размер. При замене вложения загружается новая версия. Ссылка в опубликованном тесте по-прежнему указывает на прежнюю версию.

###### Get: /files/{fileVersionId}

Выдаёт содержимое версии файла для просмотра или скачивания с учётом права доступа.

## BackgroundJobs

Загрузка и выдача файлов выполняются по запросу. Опубликованные версии тестов продолжают ссылаться на закреплённые версии файлов.

## Entities

```fsharp
type FileVersion = {
  FileVersionId
  UploadedBy : UserId
  ObjectKey
  FileName
  MediaType
  SizeBytes : int64
  UploadedAt : Instant
}
```

В PostgreSQL хранится строка метаданных. Содержимое хранится в MinIO под уникальным `ObjectKey`.
