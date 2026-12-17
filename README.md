# Платформа тестирования tthack

Преподаватель собирает тест из вопросов, публикует его и назначает проведение группе. Во время тестирования можно следить за прогрессом студентов, а после завершения — проверить ответы и выгрузить результаты.

[Открыть платформу](https://tthack.gray-advantage.ru) · [Инструкция по запуску](implementation/README.md#запуск) · [Обзор интерфейса](implementation/docs/ux-review.md) · [Нагрузочные испытания](implementation/docs/load-testing.md) · [Проверка сценариев](workflow/README.md)

## Локальный запуск

Из корня репозитория выполните команды в терминале с установленными Docker и Docker Compose.

```sh
cd implementation
docker compose up --build -d --wait
docker compose ps -a
```

Откройте [localhost:3000](http://localhost:3000). Для регистрации преподавателя в локальной сборке введите код `tthack-teacher-local`. Для проверки проведения откройте отдельное окно с учётной записью студента. Данные хранятся в томах Docker и сохранятся после `docker compose down`.

## Структура проекта

| Каталог | Содержимое |
| --- | --- |
| [implementation/frontend](implementation/frontend) | Интерфейсы преподавателя и студента на SvelteKit |
| [implementation/backend](implementation/backend) | Восемь сервисов ASP.NET Core, миграции PostgreSQL и обработчики событий Kafka |
| [implementation/checks](implementation/checks) | Демонстрационные сценарии и проверки API |
| [architecture](architecture) | Сценарии, описание сервисов и обмен событиями |
| [implementation/ops/production](implementation/ops/production) | Настройки Compose, Nginx и скрипт выпуска |

## Публикация

Основная ветка — `main`. Ветка `master` сохранена для совместимости с прежним процессом разработки. При обновлении `prod` [GitHub Actions](.github/workflows/deploy-prod.yml) запускает сборку и проверку на сервере. Порядок выпуска, резервного копирования и отката описан в [руководстве по эксплуатации](implementation/README.md#выпуск-из-prod).
