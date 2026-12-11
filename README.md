# EVENTA — MVP платформы кафедры

> **«Все движи кампуса в одном месте»** — афиша мероприятий, стена поиска напарников и кабинет организатора в стиле студенческого зина.

## Что уже есть

- Публичная афиша с фильтрами, поиском и отметкой «Я в деле».
- Стена напарников: анкеты привязаны к событиям, контакт в Telegram в один клик.
- Регистрация и вход по email + паролю.
- Telegram Login Widget с проверкой подписи HMAC-SHA256.
- Три роли: студент, организатор, админ кафедры.
- Личный кабинет:
  - обзор и ближайшие события;
  - предложение события (у студента — на модерацию);
  - мои события и мои анкеты;
  - организатор: создание событий, участники, чек-ин, CSV-отчёт;
  - админ: пользователи, роли, блокировки, модерация событий, настройки кафедры;
  - профиль и привязка Telegram.
- SQLite + EF Core, миграции и автоматический сид демо-данных.
- Адаптивный нео-брутализм: мобильная навигация, аккуратные отступы, анимации и `prefers-reduced-motion`.

## Демо-доступы

| Роль | Email | Пароль |
|---|---|---|
| Админ кафедры | `admin@eventa.local` | `EventaAdmin2026!` |
| Организатор | `organizer@eventa.local` | `EventaOrganizer2026!` |
| Студент | `student@eventa.local` | `EventaStudent2026!` |
| Демо-студенты | `lera@eventa.local`, `egor@eventa.local`, `sonya@eventa.local` | `EventaDemo2026!` |

Инвайт-код по умолчанию: `EVENTA2026`.

**Перед реальным запуском обязательно смените пароль админа и инвайт-код.** Значения задаются через переменные окружения.

## Запуск

```powershell
dotnet run --project src\Eventa.Api\Eventa.Api.csproj --urls http://localhost:5080
```

Приложение само применяет миграции и создаёт демо-данные при первом запуске.

Тесты:

```powershell
dotnet test Eventa.sln
```

## Переменные окружения

| Переменная | Назначение |
|---|---|
| `EVENTA_DATA_DIR` | Каталог для `eventa.db`; по умолчанию `src/Eventa.Api/App_Data` |
| `EVENTA_DEPARTMENT_NAME` | Название кафедры |
| `EVENTA_UNIVERSITY_NAME` | Название вуза |
| `EVENTA_DEPARTMENT_SLUG` | Slug кафедры |
| `EVENTA_INVITE_CODE` | Инвайт-код для регистрации |
| `EVENTA_ADMIN_EMAIL` | Email админа |
| `EVENTA_ADMIN_PASSWORD` | Пароль админа |
| `TELEGRAM_BOT_TOKEN` | Токен бота для проверки Telegram Login |
| `TELEGRAM_BOT_USERNAME` | Username бота без `@` |

## Деплой на Render

`render.yaml` описывает демо-сервис на free-плане. На free-плане диск эфемерный: SQLite-база может исчезнуть после рестарта или деплоя.

Для реального пилота:

1. Перейти на Render Starter.
2. Подключить persistent disk 1 GB с mount path `/app/data`.
3. Задать `EVENTA_ADMIN_PASSWORD`, `EVENTA_INVITE_CODE`, `TELEGRAM_BOT_TOKEN`, `TELEGRAM_BOT_USERNAME` как секреты.
4. Либо развернуть Docker на VPS в РФ — это предпочтительнее для персональных данных.

## Структура

- `src/Eventa.Api/Data/` — EF Core-сущности, контекст, миграции, сид.
- `src/Eventa.Api/Auth/` — текущий пользователь и проверка Telegram.
- `src/Eventa.Api/Services/EventaService.cs` — бизнес-логика и маппинг DTO.
- `src/Eventa.Api/Endpoints/` — Minimal API: auth, события, команды, аналитика, админка.
- `src/Eventa.Api/Contracts/ApiContracts.cs` — DTO и запросы.
- `src/Eventa.Api/wwwroot/` — публичная страница, вход, кабинет, стили и клиентский JS.
- `tests/Eventa.Tests/` — интеграционные тесты API.

## Основные API-маршруты

- `GET /api/bootstrap` — кафедра, события, стена, сводка, текущий пользователь.
- `POST /api/auth/register`, `/login`, `/logout`, `/telegram`, `/link-telegram`, `/unlink-telegram`.
- `GET /api/auth/csrf` — токен для мутаций.
- `GET /api/events`, `POST /api/events`, `PATCH/DELETE /api/events/{id}`.
- `POST /api/events/{id}/going`, `GET /api/events/{id}/participants`, `POST /api/events/{id}/checkin`.
- `GET/POST /api/team-requests`, `PATCH /api/team-requests/{id}/status`, `DELETE /api/team-requests/{id}`.
- `GET /api/me/events`, `GET /api/organizer/events`, `GET /api/organizer/report.csv`.
- `GET /api/admin/users`, `PATCH /api/admin/users/{id}/role`, `PATCH /api/admin/users/{id}/status`.
- `GET/PATCH /api/admin/department`, `PATCH /api/admin/events/{id}/moderate`.

## Безопасность

- Пароли хранятся через ASP.NET Core Identity.
- Cookie `eventa.auth` — HttpOnly, SameSite=Lax.
- Все авторизованные мутации требуют `X-CSRF-TOKEN`.
- Telegram-подпись проверяется по HMAC-SHA256 и свежести `auth_date`.
- Роли и `DepartmentId` проверяются на сервере, а не только в интерфейсе.
