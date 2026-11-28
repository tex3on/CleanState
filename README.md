# Clean State (Чистый лист) — прототип

2D гранд-стратегия на гексах: HoI4 (время с паузой, фокусы, война, снабжение) + Civ5 (гексы, доходы клеток) + AoE (эпохи, контр-юниты).
Мир — «Земля» из тетради: 19 стран, лор и карта уже в базе данных.

## Как открыть (5 минут)
1. Unity Hub → **Add → Add project from disk** → выбери эту папку.
2. Если Hub спросит версию — выбери **Unity 6.3 LTS** (любая 6000.3.x).
3. Первое открытие: Unity сама скачает пакеты (Input System, Newtonsoft JSON). Если спросит «Enable new Input System backend?» — **Yes**, Unity перезапустится.
4. Меню **Clean State → Create Main Scene**, затем **Play**.
   (Работает даже в пустой сцене: GameRoot создаётся сам.)

## Управление
ЛКМ — выбрать клетку/войска · ПКМ — приказ движения · Пробел — пауза · 1–5 — скорость
WASD / стрелки / средняя кнопка — камера · колесо — зум · R/F/G/L/Q — исследования/фокусы/дипломатия/законы/очереди
F5 / F9 — быстрое сохранение / загрузка · Esc — снять выбор / меню

## Где что лежит
| Папка | Что внутри |
|---|---|
| `Assets/_Project/Scripts/Core` | Симуляция: чистый C#, без Unity. Правила игры живут только здесь. |
| `Assets/_Project/Scripts/Game` | Unity-часть: карта, юниты, камера, ввод, прототип интерфейса. |
| `Assets/_Project/Scripts/Editor` | Меню Clean State (сцена, проверка данных, прогон года без Play). |
| `Assets/_Project/Tests/EditMode` | Тесты (Window → General → Test Runner). |
| `Assets/StreamingAssets/Data/defs` | База определений: рельеф, ресурсы, здания, юниты, техи, эпохи, законы, фокусы, идеологии, правила. |
| `Assets/StreamingAssets/Data/scenarios/zemlya` | Сценарий «Земля»: страны, регионы, союзы, отношения + `map.json` (гексы). |
| `Assets/StreamingAssets/Data/lore` | Лор из тетради дословно, с пометками «плохо читается». |
| `Assets/StreamingAssets/Data/localization` | Тексты ru / en. |
| `Tools/` | Python: `gen_data.py` (база), `lore.py` (лор), `build_world.py` (фото карты → гексы). |
| `Docs/` | Превью карты (`zemlya_political.png`, `zemlya_terrain.png`), схема базы. |

## Пересобрать данные
```
cd Tools
python gen_data.py      # defs + localization
python build_world.py   # лор + сценарий «Земля» + карта из фото (после gen_data!)
```
Нужно: Python 3, `pip install pillow numpy scipy`.
