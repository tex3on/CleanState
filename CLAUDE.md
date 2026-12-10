# Clean State — правила проекта для Claude Code

**Потерялся? Забыл решение? Читай `Docs/PROJECT_BIBLE.md`** — там все механики, решения Даниила, статус работ, скиллы, команды проверки. Стартовый промпт: `Docs/CLAUDE_CODE_PROMPT.md`.

Порядок в начале каждой сессии: этот файл → `Docs/PROJECT_BIBLE.md` разделы 3, 9, 12 → только потом код.

- Симуляция = `Assets/_Project/Scripts/Core` (asmdef `GS.Core`, noEngineReferences). Никакого UnityEngine, никаких float в логике — только `long` в формате Fx (1.0 = 1000), рандом только `GameState.Rng`.
- Всё, что меняет игру, — через `ICommand` (`Core/Commands`). UI никогда не пишет в `GameState` напрямую. Это основа мультиплеера (Photon: шлём команды, не состояние).
- Состояние (`State/GameState.cs`) — только данные: публичные поля, индексы вместо ссылок. Всё, что не сохраняется, не должно влиять на симуляцию (иначе ломаются сейвы и синхронизация).
- Формат сейва: `GameState.CurrentVersion` (сейчас 13). Изменил состояние так, что старый сейв не загрузится, — подними версию; `SaveSystem.FromJson` отклонит старые сейвы с понятной ошибкой (`SaveVersionException`).
- Числа баланса — в JSON (`StreamingAssets/Data/defs`), не в коде. Новые типы эффектов: `Sim/Effects.cs` + `DataValidator`.
- Проверка после правок ядра: тесты EditMode (`GS.Tests`) — детерминизм и сейв/лоад должны оставаться зелёными.
- Лор: `Data/lore/zemlya_lore.json` — текст автора, не переписывать без запроса.

## Skills (.claude/skills)
Установлены 6 скиллов из Nice-Wolf-Studio/unity-claude-skills (MIT, только markdown, проверено; globs убраны, чтобы не грузились на каждый .cs): unity-game-architecture, unity-2d, unity-data-driven, unity-state-machines, unity-testing, unity-save-system.
Важно: ядро GS.Core остаётся чистым C# без UnityEngine, поэтому из unity-game-architecture берём только то, что не требует MonoBehaviour/синглтонов в симуляции.

## Ритуалы
- Перед работой: раздел 9 Bible (статус) и `git status`/`git log -5`. После работы: обновить раздел 9 и 10, закоммитить.
- После каждой правки ядра: `bash Tools/headless/run_tests.sh` (нужен .NET SDK 8 или mono; подробности — Bible, раздел 8). Хук Stop проверяет компиляцию Unity-проектов сам. Красное не оставлять; должно быть `ALL OK`, `VIEW OK` и `determinism OK`.
- Порядок генерации данных — **ОДНА команда: `python Tools/regen_all.py [uniform]`** (она сама запускает `Tools/gen_data.py`, затем `Tools/build_world.py [uniform]` и в конце проверяет, что названия всех стран и морей есть в `en.json` и `ru.json`). Не запускай `gen_data.py` или `build_world.py` по отдельности для правки данных: `build_world.py` только ДОПИСЫВАЕТ названия стран, морей и союзов в локализацию, а `gen_data.py` пишет её заново (теперь он читает эти ключи из старых файлов и оставляет, но пара живёт вместе). `build_world.py` ещё генерирует тайлы (`Tools/make_tiles.py`; без аргумента — тайлы разного размера, `uniform` — почти равные; нужен `pip install numpy scipy Pillow mapbox-earcut opencv-python`). `run_tests.sh` в самом начале падает с `LOCALIZATION FAILED`, если ключей стран (LAB, VAL, TNR и все теги из лора) или `sea_1` нет в `en.json`/`ru.json`.
- Генерируемые файлы (`defs/*.json`, `scenarios/zemlya/*`, `localization/*`) не править руками: править `Tools/gen_data.py` / `Tools/build_world.py` / `Tools/lore.py` и перегенерировать через `Tools/regen_all.py`.
- Неясно — спроси Даниила цепочкой вопросов (`AskUserQuestion`), не додумывай. Общение на русском, код на английском, тон советника (Bible, раздел 12).
- Не делать без запроса: доктрины, погоду/сезоны, контент духов, флот/авиацию, полный туман, UI-полировку (O7).

## Language
Prompts and code comments are English. The game's default language is English, Russian is the translation; new strings go to both languages in Tools/gen_data.py, English first.

## How to test
Две проверки, **обе обязательны после правок геймплея или UI** (только ядро — достаточно (a)). Красное не оставлять.
- **(a) Headless:** `bash Tools/headless/run_tests.sh` — симуляция, сейв/лоад, детерминизм, проверка типов слоя `Game/`. Ждём `ALL OK`, `VIEW OK`, `determinism OK`.
- **(b) Autotest — настоящая игра:** `powershell -ExecutionPolicy Bypass -File Tools/autotest/run.ps1 -Script smoke` (также `ui_tour`, `war`, `army`, `front_peace`, `retreat`, `war_peace`, `notebook`, `clock`, `tension`, `globe`, `intro`, `menu`, `polish`; матрица разрешений и языков — `bash Tools/autotest/run_matrix.sh "smoke ui_tour" "1280x720 1920x1080" "en ru"` — бокс-выделение, армия, генерал, фронт, слой снабжения, редактор шаблонов, режим отхода, счёт войны и мирный договор; `-Resolution 1600x900`; подсказки и раскладку проверять и на 1280x720, и на 1920x1080). Скрипт сам собирает Windows-плеер в `Build/AutoTest/` (первый раз 1–3 минуты, потом только при изменении `Assets/`), запускает его, проигрывает JSON-сценарий из `Tools/autotest/scripts/`, снимает скриншоты (с IMGUI), сканирует лог и печатает итог. Выход: `Tools/autotest/out/<время>/` — `report.json`, `NN_имя.png`, `game_log.txt` (лог игры), `player.log` (полный лог Unity). Коды: 0 — всё хорошо, 1 — упал шаг/assert, был `Debug.LogError`/исключение, `error CS`, таймаут, 2 — **Unity-редактор открыт на этом проекте** («Close the Unity editor first»), 3 — не найден Unity.exe/скрипт.
  - Окно игры появляется на экране на 10–40 секунд — это нормально; мышь и клавиатуру трогать не нужно (ввод идёт через код).
  - **Обязательно посмотреть скриншоты** (инструмент `Read` на PNG) — минимум по одному на каждую затронутую панель/режим — и перечислить видимые дефекты: наложение или обрезанный текст, пустые панели, нечитаемые цвета, панели, перекрывающие друг друга. Зелёный `AUTOTEST OK` ещё не значит, что экран выглядит нормально.
  - Новый сценарий — это JSON-список шагов (формат в шапке `Game/Bootstrap/AutoTestRunner.cs`): `start_game, wait_days, set_speed, click_tile, box_select, select_units, command, open_panel, hover, ui, camera, screenshot, assert, log`. Новая панель UI → добавить её в `GameHud.OpenPanel` и в `ui_tour.json`; вид — только через `Game/UI/UiStyle.cs` по `Docs/UI_STYLE.md` (кнопки через `Btn()/LBtn()`, никаких цветовых литералов; образец — сценарий `style_sample`). Подсказки на экране проверять шагом `hover{x,y}` (координаты виртуального холста 900 единиц высотой, 1600 в ширину) и скриншотом; карту экрана «функция → где → клики» вести в `Docs/UI_MAP.md` (не больше 3 кликов от карты).
  - Раннер активен только при аргументе `-autotest <script.json>`; без него игра не меняется. `-Mode Editor` (batch-режим редактора) скриншотов не умеет: редактор в batchmode не рендерит Game view.
- **(c) Баланс/ИИ (после правок ИИ, экономики, дипломатии, снабжения):** `bash Tools/headless/run_tests.sh balance [сидов=5] [лет=rules.targetGameYears (20)]` → `Tools/headless/out/balance_report.md` (сверху — цели экономики T1–T5, потом пороги патологий P1–P7, ручной анализ — `Tools/headless/balance_notes.md`). 5 сидов x 20 лет — около 2 минут. После правок экономики все T1–T5 должны остаться зелёными.
- **(d) Качество фронта (после правок движения, захвата тайлов, фронтов, снабжения):** `bash Tools/headless/run_tests.sh frontquality` → `Tools/headless/out/frontquality_report.md` (карманы, изолированные дивизии, куски фронта; база — `Tools/headless/frontquality_baseline.json`, около 1 минуты). Правила непрерывного наступления и анклавов — Bible 4.15.
