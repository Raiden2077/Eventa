# Baseline аудита (до исправлений)

Дата: 11 декабря 2026. Ветка: `fix/audit-p1`. Сервер: `http://localhost:5080`.

Скриншоты исходного состояния: `docs/audit/screenshots/audit-*.png`.
Контрольные скриншоты этой ветки: `docs/audit/baseline/`.

## Метрики

| Метрика | Значение |
|---|---|
| `#heroSearchInput` height @320 | 23 px |
| `#heroSearchInput` height @390 | 23 px |
| `#heroSearchInput` height @720 | 23 px |
| Кнопка «Найти движ» height @390 | 44 px |
| `document.documentElement.scrollWidth` @320 | 338 px |
| `.mark-lime` «напарников» right edge @320 | 337.8 px |
| Текстовые узлы <12 px @390 | 119 из 183 (65%) |
| Touch-цели <44 px @390 | `#heroSearchInput` 23 px; checkbox 13×13 |

## Проблемы, воспроизведённые в baseline

1. Поиск на первом экране — 23 px на 320/390/720.
2. Горизонтальный скролл 338 px на 320 px из-за `.mark-lime` в «СТЕНА НАПАРНИКОВ».
3. Гостевые ссылки «+ Ивент» ведут на `/cabinet.html#organizer` вместо `#create`.
4. Удаление/блокировка/смена роли без подтверждения — по коду `cabinet.js`.
5. При отказе `/api/bootstrap` показываются нули и `FAILED TO FETCH` — по коду `app.js`/`api.js`.

## Как воспроизведено

```powershell
playwright-cli open http://localhost:5080/
playwright-cli resize 320 700
playwright-cli --raw eval "document.documentElement.scrollWidth"
playwright-cli --raw eval "document.querySelector('#heroSearchInput').getBoundingClientRect().height"
```
