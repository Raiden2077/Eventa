# EVENTA — MVP веб-платформы кампуса

> **«Все движи кампуса в одном месте»** — интерактивная афиша университетских мероприятий и стена быстрого поиска напарников в стиле студенческого зина (Neo-Brutalism).

## Что реализовано в MVP

1. **Интерактивная афиша мероприятий (`#afisha-section`):**
   - Живой поиск в реальном времени по названию, локации, категории, описанию и ролям напарников.
   - Фильтрация по категориям (`ВСЕ`, `ХАКАТОНЫ`, `ТУСЫ И КЛУБЫ`, `СПОРТ`, `ЛЕКЦИИ И НАУКА`) и тумблер **«ГОРИТ ПОИСК ТИМЫ 🔥»**.
   - Кнопка **«Я В ДЕЛЕ!»** с мгновенным обновлением счётчика, штампом **«ТЫ В СПИСКЕ ✓»** и сохранением в БД на сервере.
   - Форма **«Закинуть свой ивент»** (< 2 минут) с 4 обязательными полями + опциональными деталями и тегом организатора.
   - Шеринг прямой ссылки на конкретный движ (`#event-<id>`).

2. **Стена поиска напарников и команд (`#wall-section`):**
   - Привязка анкет к конкретным событиям (`ТИМА (N)` на каждом билете).
   - Фильтрация стены по статусу (`ИЩУТ ТИМУ` / `ТИМА СОБРАНА ✓` / `ВСЕ СТИКЕРЫ`) и поиск по ролям/стеку.
   - Копирование `@username` в Telegram в один клик + прямая кнопка `TG ↗` (`https://t.me/...`) с трекингом конверсий.
   - Возможность для автора отметить **«✓ ТИМА НАЙДЕНА»** или снять стикер.

3. **Быстрый студенческий профиль (Zero-Friction):**
   - Работает без обязательной регистрации, автоматически подставляет имя/курс и `@telegram` при повторных действиях и поддерживает автоопределение Telegram Mini App (`window.Telegram.WebApp`).

4. **Кабинет организатора и вуза (B2G / ХАДИ-аналитика):**
   - Сводные метрики в реальном времени: отметки участия, подтверждённый чек-ин (North Star Metric), собранные команды, клики в Telegram, распределение по категориям.
   - Интерактивный чек-ин участников на входе по каждому событию.
   - Экспорт отчёта в CSV (`GET /api/organizer/report.csv`) с поддержкой кириллицы в Excel.

5. **Бэкенд и персистентность (`Eventa.Api`):**
   - ASP.NET Core Minimal API (`.NET 10`) + потокобезопасное файловое хранилище (`src/Eventa.Api/data/eventa-store.json`) с автоматической инициализацией начальными данными и атомарной записью.

## Как запустить

### Запуск веб-приложения и API

```powershell
dotnet run --project src\Eventa.Api\Eventa.Api.csproj
```

После запуска откройте в браузере адрес, указанный в консоли (обычно `http://localhost:5000` или `http://localhost:5155`, либо задайте порт явно):

```powershell
dotnet run --project src\Eventa.Api\Eventa.Api.csproj --urls http://localhost:5080
```

### Запуск тестов

```powershell
dotnet test Eventa.sln
```

## Структура проекта

- [src/Eventa.Api/Program.cs](src/Eventa.Api/Program.cs) — точка входа и конфигурация веб-хоста
- [src/Eventa.Api/Models/EventaModels.cs](src/Eventa.Api/Models/EventaModels.cs) — доменные модели, DTO и валидация Telegram-хэндлов
- [src/Eventa.Api/Storage/JsonEventaStore.cs](src/Eventa.Api/Storage/JsonEventaStore.cs) — потокобезопасное хранилище с автосидом и CSV-экспортом
- [src/Eventa.Api/Endpoints/EventaEndpoints.cs](src/Eventa.Api/Endpoints/EventaEndpoints.cs) — REST API (`/api/bootstrap`, `/api/events`, `/api/team-requests`, `/api/analytics`, `/api/organizer/report.csv`)
- [src/Eventa.Api/wwwroot/index.html](src/Eventa.Api/wwwroot/index.html), [styles.css](src/Eventa.Api/wwwroot/styles.css), [app.js](src/Eventa.Api/wwwroot/app.js) — фронтенд в стиле студенческого зина (строгая 4-цветная палитра `#F5F3EB`, `#111111`, `#5500FF`, `#CCFF00`)
- [tests/Eventa.Tests/EventaStoreTests.cs](tests/Eventa.Tests/EventaStoreTests.cs) & [EventaApiIntegrationTests.cs](tests/Eventa.Tests/EventaApiIntegrationTests.cs) — модульные и HTTP-интеграционные тесты (xUnit)
