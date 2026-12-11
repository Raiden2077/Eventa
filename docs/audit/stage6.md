# Этап 6 (P3-1, P3-3, P3-4, P3-5): результаты проверки

Дата: 11 декабря 2026. Ветка: `fix/audit-p1`. Сервер: `http://localhost:5080`.

## Что исправлено

- **P3-1. Шрифты и CLS.** Inter и Unbounded перенесены в `wwwroot/fonts` — 6 WOFF2-файлов, около 352 КБ. Google Fonts из HTML удалён. На всех страницах стоят preload для кириллицы и латиницы. Добавлены fallback-шрифты с `size-adjust`, ascent и descent, чтобы подмена не двигала текст. CLS на Slow 4G с отключённым кешем: **0,0022** на 1440 и **0** на 390.
- **P3-3. Ошибки и 401.** Error-toast использует `role="alert"` и assertive, success — `role="status"` и polite. В `currentUser()` добавлен комментарий, что 401 на публичной странице и входе — ожидаемый сценарий. Пользователь не видит `FAILED TO FETCH`: сетевые ошибки переводятся на русский. Остаётся один ожидаемый 401 в консоли от `/api/auth/me`.
- **P3-4. Метаданные.** На главной появились OG и Twitter-теги, canonical `/`, `color-scheme: light`, apple-touch-icon, картинка 1200×630. Для входа и кабинета добавлены description и `robots noindex, nofollow`. Домен пока не задан, поэтому `og:url` и абсолютный canonical не выдумывались — в HTML оставлен TODO.
- **P3-5. Копирайт.** Убраны длинные тире из публичного интерфейса, «MVP» заменён на «живой проект», английские сетевые ошибки — на русские. Публичный голос сохраняет «ивент/движ/тима», кабинет — «событие/команда/участник». Пустые значения показываются как «нет», а не «—».
- **Дополнительно.** По замечанию пользователя категорийные SVG-обложки убраны из карточек событий. Карточки снова текстовые, функциональные иконки места, организатора и действий остались.

## Метаданные

| Тег | Значение |
|---|---|
| Title | «EVENTA: все движи кампуса в одном месте» |
| Canonical | `/` |
| OG image | `/og-cover.png`, 1200×630, PNG |
| Twitter card | `summary_large_image` |
| Apple icon | `/apple-touch-icon.png`, 180×180 |
| Login/cabinet robots | `noindex, nofollow` |
| Дубли description/theme-color/OG | нет |

## Проверки

| Проверка | Результат |
|---|---|
| CLS @1440, Slow 4G, cache off | **0,0022** |
| CLS @390, Slow 4G, cache off | **0** |
| Шрифты загружены | Inter и Unbounded — да |
| Внешние запросы к Google Fonts | 0 |
| Lighthouse performance | **100** |
| Lighthouse accessibility | **100** |
| Ширина @320/390/768/1024/1440 | `scrollWidth === innerWidth` на всех страницах |
| `—`, `MVP`, `FAILED TO FETCH` в UI | не найдены |
| Обложки в карточках событий | 0, убраны по замечанию |
| Дубли meta | не найдены |
| `dotnet test Eventa.sln` | **9/9**, 0 failed |
| `node --check` | api/app/auth/cabinet без ошибок |

## Артефакты

- `docs/audit/after/lighthouse-stage6.json`
- `docs/audit/after/stage6-index-1440.png`
- `docs/audit/after/stage6-cards-no-covers-1440.png`
- `src/Eventa.Api/wwwroot/og-cover.png`
- `src/Eventa.Api/wwwroot/apple-touch-icon.png`
- `src/Eventa.Api/wwwroot/fonts/` — WOFF2 и лицензии OFL

## TODO перед публикацией

Подставить боевой домен в `og:url` и абсолютный canonical. Сейчас в `index.html` стоит комментарий с этим TODO; локальный canonical `/` корректен для текущего запуска.
