# Аудит Eventa: baseline и проверка исправлений

Ветка исправлений: `fix/audit-p1`. План работ: `plan.md` в корне репозитория.

## Что лежит здесь

- `screenshots/` — скриншоты исходного состояния из аудита (до исправлений).
- `baseline.md` — метрики до начала работ.
- `stage1.md` — результаты этапа 1.
- `stage2.md` — результаты этапа 2.
- `stage3.md` — результаты этапа 3.
- `stage4.md` — результаты этапа 4.
- `stage5.md` — результаты этапа 5.
- `stage6.md` — результаты этапа 6.
- `regression.md` — финальная регрессия и известные исключения.
- `../PRODUCT.md` — продукт, роли, принципы и границы.
- `../DESIGN.md` — токены, компоненты, движение и правила интерфейса.
- `after/` — скриншоты и метрики после исправлений (появляются по ходу работы).

Резервная копия демо-базы перед работами: `backups/eventa.db.before-audit-fixes` (каталог в `.gitignore`, в репозиторий не попадает).

## Запуск

```powershell
dotnet run --project src\Eventa.Api\Eventa.Api.csproj --urls http://localhost:5080
```

Приложение само применяет миграции и создаёт демо-данные при первом запуске.

Тесты:

```powershell
dotnet test Eventa.sln
```

## Демо-доступы

Полный список ролей и паролей — в `README.md` в корне репозитория (раздел «Демо-доступы»).

- Админ кафедры: `admin@eventa.local`
- Организатор: `organizer@eventa.local`
- Студент: `student@eventa.local`
- Инвайт-код по умолчанию: `EVENTA2026`

## Базовые проверки в браузере

```powershell
npx playwright-cli open http://localhost:5080
npx playwright-cli resize 390 844
npx playwright-cli --raw eval "document.documentElement.scrollWidth" --raw
npx playwright-cli screenshot --full-page --filename=docs/audit/after/after-390.png
```

Высота поиска:

```js
document.querySelector('#heroSearchInput').getBoundingClientRect().height
```

Горизонтальный overflow:

```js
document.documentElement.scrollWidth === innerWidth
```

Touch-цели меньше 44 px:

```js
[...document.querySelectorAll('a,button,input,select,textarea')]
  .filter(e => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0; })
  .filter(e => { const r = e.getBoundingClientRect(); return r.width < 44 || r.height < 44; })
  .map(e => ({ tag: e.tagName, text: e.innerText, w: e.getBoundingClientRect().width, h: e.getBoundingClientRect().height }));
```

Текстовые узлы меньше 12 px:

```js
[...document.querySelectorAll('body *')]
  .filter(e => e.childElementCount === 0 && e.textContent.trim())
  .filter(e => parseFloat(getComputedStyle(e).fontSize) < 12)
  .length;
```
