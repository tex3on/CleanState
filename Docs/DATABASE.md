# База данных: схема

Два слоя. **Определения** (defs) — неизменная база правил, грузится из JSON. **Состояние** (state) — всё, что меняется в партии, целиком уходит в сейв (`.gsave` = gzip JSON).

## Определения (`Data/defs/*.json`)
| Файл | Сущность | Ключевые поля |
|---|---|---|
| rules.json | Глобальные константы | скорость экономики, слоты исследований, дальность снабжения, лимит юнитов на гекс, цена войны |
| terrain.json | Рельеф | color, isWater, passable, moveCost, defenseBonus, yields{food, production, money, science} |
| resources.json | Стратег. ресурсы | steel, coal, oil, aluminium, tungsten; amountPerTile |
| buildings.json | Здания региона | cost (стройка), costMoney, maxPerRegion, requiredTech/Era, yields, construction, militaryProduction, manpowerPerDay, fortLevel, supplyHub |
| units.json | Юниты | category (infantry/mobile/ranged/armor), era, requiredTech, cost, costMoney, manpower, resources, attack, defense, maxStrength, maxOrganization, daysPerHex, bonusVs{категория: множитель}, upkeepMoney |
| techs.json | Технологии | category, era, cost, requires[], effects[], x/y (место в дереве) |
| eras.json | Эпохи (age-up) | index, requiredTechsOfPreviousEra, advanceMoney, effects[] |
| ideologies.json | Идеологии | color, freeWarDeclaration, effects[] |
| laws.json | Законы | group (conscription/economy), default, politicalPowerCost, effects[] |
| focus_trees.json | Деревья фокусов | countries[] или generic; focuses[]: days, requires[], requiresAny[], mutuallyExclusive[], effects[], x/y |

**Эффект**: `{type, key, value}`. Типы: add_money, add_political_power, add_manpower, add_stability, add_science, add_modifier, add_building, unlock_unit, unlock_building, add_research_slot, set_ideology.
**Модификаторы** (add_modifier): production_factor, construction_speed, military_production_factor, research_speed, political_power_gain, money_factor, recruitable_factor, attack_factor, defense_factor, stability_daily, population_growth, supply_range.

## Сценарий (`Data/scenarios/<id>/scenario.json` + `map.json`)
- **countries[]**: tag (3 буквы), color, ideology, minor, startEra, startMoney, startTechs[], population, startingUnits, startStability, cannotDeclareWar, capitalRegion, capitalBuildings{}, laws{}
- **regions[]**: id, owner (tag), cityCol/cityRow, population, buildings{}
- alliances[[tags]], wars[{attackers, defenders}], relations{"A|B": -100..100}
- **map.json**: width × height гексов (odd-r), массивы terrain[], region[], resource[] по индексу `row*width+col`.

## Лор (`Data/lore/zemlya_lore.json`)
world, countries[] (номер, тег, имя, флаг, места в рейтингах eco/army/tech/area/living, население, текст, uncertain[]), seas[], alliances[], events[], separatists[].
Рейтинги из тетради переводятся в стартовые значения в `Tools/build_world.py` (раздел 5): экономика → заводы и казна, армия → дивизии и военные заводы, техника → эпоха и техи, уровень жизни → стабильность.

## Состояние (`Core/State/GameState.cs`)
GameState → date, tick, rng, tiles[] (terrain, region, resource, owner, controller), regions[] (owner, cityTile, population, buildings), countries[] (казна, ПВ, наука, стабильность, призывники, техи, слоты, фокус, законы, модификаторы, очереди), units[] (def, owner, tile, strength, organization, path), wars[], battles[], relations, alliances.
