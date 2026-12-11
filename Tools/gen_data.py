import json, os
import os as _os
ROOT = _os.path.join(_os.path.dirname(__file__), "..", "Assets", "StreamingAssets", "Data")
def w(rel, obj):
    p = os.path.join(ROOT, rel); os.makedirs(os.path.dirname(p), exist_ok=True)
    with open(p, "w", encoding="utf-8") as f: json.dump(obj, f, ensure_ascii=False, indent=2)

import re as _re_names
def keep_world_names(lang, d):
    """Tools/build_world.py APPENDS the names of the countries (tag), seas (sea_N) and alliances to localization/<lang>.json, but this script writes that file from
    scratch: without this the names were erased every time (the map showed raw keys). Read them back from the existing file and keep them.
    The one correct way to regenerate everything is Tools/regen_all.py (it runs both scripts in order)."""
    p = os.path.join(ROOT, "localization", lang + ".json")
    d = dict(d)   # a copy: the caller still compares en and ru key sets
    if not os.path.exists(p): return d
    old = json.load(open(p, encoding="utf-8"))
    alliances = set()
    lp = os.path.join(ROOT, "lore", "zemlya_lore.json")
    if os.path.exists(lp): alliances = set(a["id"] for a in json.load(open(lp, encoding="utf-8")).get("alliances", []))
    kept = 0
    for k, v in old.items():
        if k in d: continue
        if _re_names.fullmatch(r"[A-Z]{2,4}", k) or _re_names.fullmatch(r"sea_\d+", k) or k in alliances: d[k] = v; kept += 1
    print("localization/%s.json: kept %d country/sea/alliance names written by build_world.py" % (lang, kept))
    return d
def Y(food=0, production=0, money=0, science=0, pp=0):
    d = {}
    if food: d["food"]=food
    if production: d["production"]=production
    if money: d["money"]=money
    if science: d["science"]=science
    if pp: d["politicalPower"]=pp
    return d
def mod(k, v): return {"type":"add_modifier","key":k,"value":v}

rules = {
 "basePoliticalPowerPerDay":2.0,"baseSciencePerDay":1.0,"baseConstructionPerDay":5.0,"baseMilitaryProductionPerDay":3.0,
 "researchSlots":3,"maxConstructionItemsInProgress":5,"foodPerMillionPeople":2.0,"peoplePerFoodSurplus":5.0,
 "populationPerWorkedTile":20000,"productionToIndustry":0.1,"recruitableFraction":0.02,"targetGameYears":20,"supplyRangeHexes":8,
 "outOfSupplyOrgLossPerDay":3.0,"outOfSupplyStrengthLossPerDay":0.5,"orgRecoveryPerDay":4.0,
 "strengthRecoveryPerDay":1.0,"stackSoftLimit":3,"stackHardLimit":6,"stackOrgLossPerDay":2.0,"declareWarPoliticalPower":50,"battleDamageScale":0.08,
 "orgDamageMultiplier":1.5,"aiThinkIntervalDays":7,"aiWarMinDivisions":4,"aiWarReadyFraction":0.8,"aiWarBorderRadius":4,"aiWarPowerRatio":1.5,"aiIndustryPower":0.5,"aiRelationWeight":0.004,"aiRelationModMax":0.25,
 "aiGoalDevWeight":40,"aiGoalCityBonus":60,"aiGoalResourceWeight":15,"aiGoalPopWeight":0.4,"aiGoalMinValue":350,"aiGoalMaxRegions":3,
 "aiWarReserveDays":60,"aiWarManpowerUpkeepPerDay":0.01,"aiOtherBorderCover":1,"aiWarCooldownDays":365,"allyJoinDelayDays":30,
 "aiWarSideBase":3,"aiWarSideRatioStart":2.0,"aiWarSideRatioStep":0.5,"aiWarSideMax":6,
 "aiPlanGarrison":1,"aiPlanMovesPerThink":3,"aiPlanMaxDays":365,"aiPlanCooldownDays":180,"aiPlanWalkSteps":60,
 "warScoreOccupyDays":30,"warScoreTileRate":0.025,"warScoreDevWeight":0.5,"warScoreCityMult":5,"warScoreCapitalMult":10,"warScoreKill":4,"warScoreLoss":2,
 "warCostBase":30,"warCostPerDev":15,"warCostPerMillionPop":20,"warCostBigCity":60,"warCostCapital":150,"warCostCityTileWeight":5,"warCostNotOccupiedMult":2.0,"warCostOccupiedMult":0.6,
 "warCapitulationDays":120,"warCapitulationShare":0.6,"warTruceDays":1095,"warAnnexUnrestDays":180,"warAnnexOutputPenalty":0.25,"warAnnexStabilityPenalty":0.01,"warAnnexStabilityMax":0.05,
 "aiPeaceMinDays":60,"aiDealMaxRegions":1,"aiExhaustionDays":730,"aiExhaustionOccupied":2.0,"aiExhaustionScore":300,"aiAcceptExhaustion":0.5,"aiWhitePeaceExhaustion":1.0,
 "startingStability":0.6,
 # economy sinks and caps (Economy.cs). Upkeep is paid by the controller of the region, like the output. "PerYear" values are paid out daily (/365).
 # manpower pool cap (share of the population under control) with a slow melt of anything above it; people lost per year per division
 "manpowerPoolCapShare":0.010,"manpowerOverCapDecay":0.05,"manpowerUpkeepPerYear":0.75,
 # division upkeep (money and people) x (1 + 1 % per division above 8) x (1 + 0.5 x experience share); a finished building costs 12 % of its price per year,
 # +6 % for every building in its region above 4; a working supply point 0.5 per day
 "upkeepFreeDivisions":8,"upkeepPerExtraDivision":0.01,"upkeepExperienceFactor":0.5,"buildingUpkeepPerYear":0.12,"buildingUpkeepFreePerRegion":4,"buildingUpkeepPerExtra":0.06,"supplyPointUpkeepPerDay":0.5,
 # a treasury above 6 months of revenue loses 1 % of the excess per day; the AI keeps at least 15 % of revenue as net income when it queues a building
 "treasuryFreeMonths":6,"treasuryOverflowDecay":0.01,"aiMinNetIncomeShare":0.15,
 # world tension 0..100 (TensionSystem, week 1 batch item 3; calibration: Tools/headless/balance_notes.md, run_tests.sh tension):
 # + per war declared (allies joining do not count), region changing owner (annexation / peace deal), capital city captured, capitulation,
 # + per region short of food on the 1st of every month; - per peace signed, - per day while the world has no war. Thresholds 25/50/75/100: no effect yet.
 "tensionWarDeclared":5.0,"tensionRegionTransferred":1.5,"tensionCapitalCaptured":3.0,"tensionCapitulation":8.0,"tensionFoodDeficitRegion":0.003,"tensionPeace":2.5,"tensionDecayPerDay":0.006,
 # cycles (week 2 batch: Core/Sim/Cycles.cs, Legacy.cs, Scars.cs; measured in Tools/headless/balance_notes.md "Cycles"). Legacy cards: one plus, one minus each.
 # play style = the largest of regions conquered x conquer / buildings x build / (peace deals + alliances) x diplomat (AI cycle: ~350 buildings, 0-9 regions, 0-13 peace deals; balance_notes "Cycles")
 "legacyMaxCards":3,"legacyStyleConquer":2.5,"legacyStyleBuild":0.01,"legacyStyleDiplomat":1.0,
 # Veterans: starting divisions' experience (points of experienceMax 100: 50 = +7.5 % attack and defence) / opinion of land neighbours
 "legacyVeteransExperience":50,"legacyVeteransOpinion":-20,
 # Old Trenches: more defence on battlefield scars / construction speed; Revanche: attack against the country that took most of our regions / stability
 "legacyTrenchesDefence":0.10,"legacyTrenchesConstruction":-0.05,"legacyRevancheAttack":0.15,"legacyRevancheStability":-0.10,
 # Memory of Factories: production / divisions fewer at the start; Old Roads: ready hubs at the start / income; Granaries: food / recruits
 "legacyFactoriesProduction":0.05,"legacyFactoriesDivisions":1,"legacyRoadsHubs":1,"legacyRoadsIncome":-0.03,"legacyGranariesFood":0.10,"legacyGranariesManpower":-0.05,
 # Peacemaker: every tension rise while a Peacemaker lives (no stacking) / war score it can spend in a deal; Trusted Name: opinion of everybody / division upkeep
 "legacyPeacemakerTension":-0.10,"legacyPeacemakerWarScore":-0.10,"legacyTrustedOpinion":15,"legacyTrustedUpkeep":0.05,
 # Old Oaths: the alliance lasts N years of the cycle (permanent oaths piled up across cycles and froze the world: cycles of 40 years)
 "legacyOathsYears":10,
 # the winner of a cycle (most regions at its end) starts the next with this opinion of its land neighbours; counters sampled every N days
 "cycleWinnerOpinion":-20,"cycleFrontSampleDays":5,
 # scars: at most 2 per region; battlefield = N divisions destroyed or M division-days of combat on a tile -> +X defence there; old frontier = N days a front line -> a ready hub at every reset
 "scarMaxPerRegion":2,"scarBattleKills":3,"scarBattleCombatDays":150,"scarBattleDefence":0.10,"scarFrontierDays":180,"scarFrontierHubsPerCountry":1,
 # aiAnnexHubDays: the AI builds a supply hub on the city tile of a region annexed within N days (0 = off: measured, one new P2 flag in 10 seeds, not kept, see balance_notes.md);
 # aiPeaceUnsuppliedDays: an idle AI division without supply for 5 days in peace walks to the nearest supplied own tile, or goes home when none is reachable (balance report P6)
 "aiAnnexHubDays":0,"aiPeaceUnsuppliedDays":5,
 # divisions
 "divisionMaxBattalions":9,"divisionMaxSupport":3,"divisionCostFactor":0.12,
 # supply points (tile supply sources; replace the old supply_hub building)
 "supplyPointCostMoney":120,"supplyPointBuildDays":20,"supplyPointMaxPerRegion":2,"supplyPointMaxPerCountry":20,
 "supplyPointBaseRange":4,"supplyPointRangePerDevelopment":1,"supplyPointMaxDevelopmentBonus":3,
 # development
 "devMoneyPerLevel":0.15,"devProductionPerLevel":0.05,"devPopGrowthPerLevel":0.10,"devStabilityPerLevel":0.02,
 "devTerrainPenaltyCutPerLevel":0.15,"devEasySupplyLevel":3,
 # links
 "roadMoveBonusPerLevel":0.12,"railMoveBonusPerLevel":0.15,"maxRoadLevel":3,"maxRailLevel":2,"roadCostMoney":80,"railCostMoney":160,"linkBuildDays":30,
 # cities
 "cityZoneDefenseBonus":0.35,"siegeBaseDays":4,"siegeDaysPerFort":2,"siegeDaysPerDevelopment":1,"siegePerDivisionPerDay":1.0,
 # fronts, fog
 "visionRange":2,"estimateError":0.3,"mainOpMinWidth":3,"mainOpMinEnemyDivisions":2,"mainOpAttackBonus":0.10,"frontRefreshDays":5,"frontOrderDays":3,
 # contiguous advance + enclaves (front quality): an enemy tile is captured only next to the connected supply network and at most N tiles ahead of the flanks;
 # a cut-off group of <= enclaveMaxTiles tiles, enclosed by one enemy and out of supply, flips to him after enclaveCollapseDays
 "frontMaxSalientDepth":2,"frontFlankRadius":3,"enclaveMaxTiles":3,"enclaveCollapseDays":10,"enclaveSurrenderDays":10,"enclaveRetreatSteps":4,
 "enclaveOrgLossPerDay":5.0,"enclaveStrengthLossPerDay":2.0,
 # retreat mode: a division with organization below the threshold, cut off for N days or stuck in a closed big-city region for N days may walk home through
 # hostile tiles without capturing them; the destination is own/allied, supplied, at most retreatMaxSteps (2 x enclaveRetreatSteps) away
 "retreatOrgThreshold":0.20,"retreatCutoffDays":5,"retreatSiegeDays":10,"retreatMaxSteps":8,"retreatCooldownDays":3,
 # idle divisions above the soft stack limit of their tile walk to an own supplied tile with room, at most this many steps away (FrontSystem.ShedOverfull; 0 = off)
 "stackShedMaxSteps":4,
 # a division blocked on its order (no progress toward the next tile) for more than stuckResetDays days in a row loses the order and is planned again (MovementSystem; 0 = off)
 "stuckResetDays":30,
 # combat channels
 "trenchPerDay":0.004,"trenchMax":0.20,"experiencePerBattleDay":0.5,"experienceMax":100,"experienceBonusMax":0.15,
 # commanders (generated per country at start: base + 1 per N regions), training, reinforcement priority
 "commanderBaseCount":3,"commanderRegionsPerExtra":10,"commanderMaxLevel":5,"commanderXpLevels":[50,150,350,700],"commanderDivisionLimit":[12,12,18,18,24],"commanderXpPerBattleDay":2.0,
 "commanderLevelBonus":0.02,"commanderTraitLevelScale":0.15,"commanderTraitLevel":3,
 "trainingMinDays":5,"trainingMaxDays":90,"trainingExperiencePerDay":1.0,"trainingExperienceCap":50,"trainingMoneyPerDay":1.0,"trainingManpowerPerDay":10,
 "reinforceStrengthPerDay":3.0}
w("defs/rules.json", rules)

# commander traits: fractions that apply to the divisions of the commander's army (scaled by his level).
# attack/defense -> combat channels; orgRecovery -> x organization recovery; trench -> x dig-in speed; supplyEfficiency -> less attrition out of supply
traits = [
 {"id":"trait_trench_engineer","trench":0.5,"defense":0.03},
 {"id":"trait_logistician","supplyEfficiency":0.4,"orgRecovery":0.2},
 {"id":"trait_assault_specialist","attack":0.10,"orgRecovery":-0.10},
 {"id":"trait_defender","defense":0.10,"attack":-0.05,"trench":0.15},
 {"id":"trait_cautious","defense":0.05,"orgRecovery":0.25,"attack":-0.05},
 {"id":"trait_aggressive","attack":0.15,"defense":-0.08,"orgRecovery":-0.05},
]
w("defs/traits.json", traits)
# placeholder names only: the author supplies the real ones later (do not invent lore names here)
w("defs/commander_names.json", {"names":["Commander %d" % i for i in range(1, 61)]})

terrain = [
 {"id":"ocean","color":"#2b4a6f","isWater":True,"passable":False,"moveCost":1.0,"yields":Y(food=0.1,money=0.05)},
 {"id":"plains","color":"#b8c47a","moveCost":1.0,"yields":Y(food=0.3,production=0.2,money=0.1)},
 {"id":"grassland","color":"#7fb35a","moveCost":1.0,"yields":Y(food=0.4,production=0.1,money=0.1)},
 {"id":"forest","color":"#3f7a3a","moveCost":1.5,"defenseBonus":0.25,"yields":Y(food=0.1,production=0.3,money=0.05)},
 {"id":"hills","color":"#a58d5a","moveCost":1.5,"defenseBonus":0.35,"yields":Y(food=0.1,production=0.4,money=0.05)},
 {"id":"mountains","color":"#8a8580","moveCost":3.0,"defenseBonus":0.75,"yields":Y(production=0.3)},
 {"id":"desert","color":"#e0cc8a","moveCost":1.25,"yields":Y(money=0.05)},
 {"id":"marsh","color":"#5f7f6a","moveCost":2.0,"defenseBonus":0.2,"yields":Y(food=0.15,production=0.05)},
 {"id":"tundra","color":"#c9d6d8","moveCost":1.5,"defenseBonus":0.1,"yields":Y(food=0.05,production=0.1)},
]
w("defs/terrain.json", terrain)

resources = [
 {"id":"steel","color":"#9aa3ad","amountPerTile":1.0,"genChance":0.10,"genTerrains":["hills","mountains"]},
 {"id":"coal","color":"#3a3a3a","amountPerTile":1.0,"genChance":0.06,"genTerrains":["hills","forest"]},
 {"id":"oil","color":"#1c1c28","amountPerTile":1.0,"genChance":0.08,"genTerrains":["desert","marsh","tundra"]},
 {"id":"aluminium","color":"#d9dde3","amountPerTile":1.0,"genChance":0.04,"genTerrains":["plains","hills"]},
 {"id":"tungsten","color":"#6b5b8a","amountPerTile":1.0,"genChance":0.03,"genTerrains":["mountains","hills"]},
]
w("defs/resources.json", resources)

buildings = [
 {"id":"civilian_industry","category":"economy","cost":200,"costMoney":120,"maxPerRegion":6,"construction":3,"yields":Y(money=0.3)},
 {"id":"military_industry","category":"military","cost":180,"costMoney":120,"maxPerRegion":6,"militaryProduction":3,"yields":Y(money=-0.3)},
 {"id":"farm","category":"economy","cost":80,"costMoney":40,"maxPerRegion":4,"yields":Y(food=3)},
 {"id":"market","category":"economy","cost":120,"costMoney":80,"maxPerRegion":3,"yields":Y(money=1.0)},
 {"id":"university","category":"science","cost":160,"costMoney":150,"maxPerRegion":2,"requiredTech":"writing_1","yields":Y(science=0.25,money=-0.3)},
 {"id":"barracks","category":"military","cost":100,"costMoney":60,"maxPerRegion":2,"manpowerPerDay":30,"yields":Y(money=-0.2)},
 {"id":"fortress","category":"military","cost":150,"costMoney":100,"maxPerRegion":3,"requiredTech":"masonry_1","fortLevel":1,"yields":Y(money=-0.2)},
 {"id":"government_office","category":"economy","cost":250,"costMoney":200,"maxPerRegion":1,"requiredEra":1,"yields":Y(pp=0.3)},
 # development level 0..5: roads, bridges, settlements. Each level costs +60 % more than the previous one.
 {"id":"development","category":"infrastructure","cost":160,"costMoney":100,"maxPerRegion":5,"costGrowth":0.6},
]
w("defs/buildings.json", buildings)

def U(id, cat, era, cost, mp, atk, dfn, days, tech=None, bonus=None, res=None, money=0, strength=100, org=60, upkeep=0.1):
    upkeep = upkeep * 4
    d = {"id":id,"category":cat,"era":era,"cost":cost,"manpower":mp,"attack":atk,"defense":dfn,"daysPerHex":days,
         "maxStrength":strength,"maxOrganization":org,"upkeepMoney":upkeep}
    if tech: d["requiredTech"]=tech
    if bonus: d["bonusVs"]=bonus
    if res: d["resources"]=res
    d["costMoney"]=money or round(cost*0.5)
    return d
units = [
 U("infantry_1","infantry",0,60,1000,10,14,2.0,bonus={"mobile":1.4}),
 U("cavalry_1","mobile",0,90,800,14,8,1.0,tech="horsemanship_1",bonus={"ranged":1.5},res=None),
 U("archers_1","ranged",0,70,800,12,8,2.0,tech="drill_1",bonus={"infantry":1.4}),
 U("infantry_2","infantry",1,110,1200,16,22,2.0,tech="gunpowder_2",bonus={"mobile":1.4},res={"steel":1}),
 U("cavalry_2","mobile",1,140,900,22,12,1.0,tech="gunpowder_2",bonus={"ranged":1.5},res={"steel":1}),
 U("artillery_2","ranged",1,150,900,24,10,2.5,tech="ballistics_2",bonus={"infantry":1.4},res={"steel":2}),
 U("infantry_3","infantry",2,180,1500,24,32,2.0,tech="rifling_3",bonus={"mobile":1.3},res={"steel":1},upkeep=0.2),
 U("artillery_3","ranged",2,220,1000,36,14,2.5,tech="rifling_3",bonus={"infantry":1.4},res={"steel":2,"coal":1},upkeep=0.2),
 U("armor_3","armor",2,320,800,40,28,1.2,tech="combustion_3",bonus={"infantry":1.3,"ranged":1.3},res={"steel":2,"oil":2},upkeep=0.4,org=50),
 U("infantry_4","infantry",3,260,1500,34,44,1.8,tech="automatic_weapons_4",bonus={"mobile":1.3},res={"steel":1},upkeep=0.25),
 U("armor_4","armor",3,420,800,56,40,1.0,tech="motorization_4",bonus={"infantry":1.3,"ranged":1.3},res={"steel":2,"oil":2,"tungsten":1},upkeep=0.5,org=55),
 U("mech_infantry_5","armor",4,500,1500,60,62,1.0,tech="mechanization_5",bonus={"infantry":1.2,"mobile":1.2},res={"steel":2,"oil":2,"aluminium":1},upkeep=0.6,org=70),
]
# support companies: no combat stats, only additions to the division (fractions)
def S(id, era, cost, mp, tech=None, **adds):
    d = {"id":id,"category":"support","support":True,"era":era,"cost":cost,"manpower":mp,"attack":0,"defense":0,"daysPerHex":1.0,
         "maxStrength":100,"maxOrganization":60,"upkeepMoney":0.2,"costMoney":round(cost*0.5)}
    if tech: d["requiredTech"]=tech
    d.update(adds)
    return d
units += [
 S("support_engineers",0,50,300,"masonry_1",addDefense=0.04,addTrench=0.5),
 S("support_recon",0,40,200,"horsemanship_1",addSpeed=0.06,addOrganization=0.03),
 S("support_medics",0,40,200,"writing_1",addOrganization=0.06,addDefense=0.02),
 S("support_artillery",1,90,300,"ballistics_2",addAttack=0.08),
 S("support_logistics",1,70,300,"logistics_2",addSpeed=0.04,addOrganization=0.04),
]
w("defs/units.json", units)

# spirits: FOUNDATION ONLY. One example so the system can be tested; content comes later.
spirits = [
 {"id":"spirit_lat_homeland","effects":[mod("home_defense",0.2)]},
]
w("defs/spirits.json", spirits)

def T(id, cat, era, cost, req=(), eff=(), x=0, y=0):
    return {"id":id,"category":cat,"era":era,"cost":cost*[3,4,5,6,7][era],"requires":list(req),"effects":list(eff),"x":x,"y":y}
techs = [
 T("agriculture_1","society",0,50,eff=[mod("population_growth",0.1)],x=0,y=0),
 T("tools_1","industry",0,60,eff=[mod("production_factor",0.05)],x=0,y=1),
 T("drill_1","military",0,60,eff=[mod("attack_factor",0.05)],x=0,y=2),
 T("writing_1","science",0,50,eff=[mod("research_speed",0.05)],x=0,y=3),
 T("horsemanship_1","military",0,50,x=0,y=4),
 T("masonry_1","industry",0,50,x=0,y=5),
 T("gunpowder_2","military",1,120,["drill_1"],x=1,y=2),
 T("banking_2","society",1,120,["writing_1"],[mod("money_factor",0.1)],x=1,y=0),
 T("machinery_2","industry",1,130,["tools_1"],[mod("production_factor",0.1)],x=1,y=1),
 T("ballistics_2","military",1,140,["gunpowder_2"],x=2,y=2),
 T("printing_2","science",1,120,["writing_1"],[mod("research_speed",0.1)],x=1,y=3),
 T("logistics_2","military",1,110,["horsemanship_1"],[mod("supply_range",2)],x=1,y=4),
 T("industrialization_3","industry",2,220,["machinery_2"],[mod("production_factor",0.15),mod("construction_speed",0.1)],x=2,y=1),
 T("rifling_3","military",2,220,["gunpowder_2"],x=3,y=2),
 T("combustion_3","industry",2,260,["industrialization_3"],x=3,y=1),
 T("conscription_3","society",2,200,["banking_2"],[mod("recruitable_factor",0.01)],x=2,y=0),
 T("electricity_3","science",2,240,["printing_2"],[mod("research_speed",0.1),{"type":"add_research_slot","value":1}],x=2,y=3),
 T("automatic_weapons_4","military",3,360,["rifling_3"],x=4,y=2),
 T("motorization_4","military",3,380,["combustion_3"],x=4,y=1),
 T("mass_production_4","industry",3,400,["industrialization_3"],[mod("military_production_factor",0.2)],x=3,y=0),
 T("computing_5","science",4,600,["electricity_3"],[mod("research_speed",0.2)],x=4,y=3),
 T("mechanization_5","military",4,650,["motorization_4"],x=5,y=1),
]
w("defs/techs.json", techs)

eras = [
 {"id":"era_1","index":0,"requiredTechsOfPreviousEra":0,"advanceMoney":0},
 {"id":"era_2","index":1,"requiredTechsOfPreviousEra":3,"advanceMoney":300,"effects":[mod("production_factor",0.05)]},
 {"id":"era_3","index":2,"requiredTechsOfPreviousEra":4,"advanceMoney":800,"effects":[mod("production_factor",0.05)]},
 {"id":"era_4","index":3,"requiredTechsOfPreviousEra":3,"advanceMoney":1500,"effects":[mod("production_factor",0.05)]},
 {"id":"era_5","index":4,"requiredTechsOfPreviousEra":2,"advanceMoney":3000,"effects":[mod("production_factor",0.05)]},
]
w("defs/eras.json", eras)

ideologies = [
 {"id":"neutral","color":"#9e9e9e","effects":[mod("stability_daily",0.001)]},
 {"id":"democracy","color":"#4a7fd4","effects":[mod("stability_daily",0.002),mod("money_factor",0.05)]},
 {"id":"monarchy","color":"#b48a3c","effects":[mod("stability_daily",0.001),mod("political_power_gain",0.05)]},
 {"id":"authoritarianism","color":"#7a5c3e","effects":[mod("political_power_gain",0.1)]},
 {"id":"socialism","color":"#b03030","effects":[mod("production_factor",0.05),mod("political_power_gain",0.05)]},
 {"id":"junta","color":"#3d3d3d","freeWarDeclaration":True,"effects":[mod("political_power_gain",0.15),mod("recruitable_factor",0.005)]},
]
w("defs/ideologies.json", ideologies)

laws = [
 {"id":"volunteer_army","group":"conscription","default":True,"politicalPowerCost":0},
 {"id":"limited_conscription","group":"conscription","politicalPowerCost":100,"effects":[mod("recruitable_factor",0.015),mod("production_factor",-0.03)]},
 {"id":"extensive_conscription","group":"conscription","politicalPowerCost":150,"effects":[mod("recruitable_factor",0.035),mod("production_factor",-0.08)]},
 {"id":"civilian_economy","group":"economy","default":True,"politicalPowerCost":0,"effects":[mod("military_production_factor",-0.2)]},
 {"id":"partial_mobilization","group":"economy","politicalPowerCost":100,"effects":[mod("construction_speed",-0.05)]},
 {"id":"war_economy","group":"economy","politicalPowerCost":150,"effects":[mod("military_production_factor",0.2),mod("construction_speed",-0.15),mod("stability_daily",-0.002)]},
]
w("defs/laws.json", laws)

def F(id, days, x, y, req=(), any_=(), ex=(), eff=()):
    return {"id":id,"days":days,"x":x,"y":y,"requires":list(req),"requiresAny":list(any_),"mutuallyExclusive":list(ex),"effects":list(eff)}
generic = {"id":"generic","generic":True,"focuses":[
 F("f_industry_1",70,0,0,eff=[{"type":"add_building","key":"civilian_industry","value":1}]),
 F("f_industry_2",70,0,1,["f_industry_1"],eff=[{"type":"add_building","key":"civilian_industry","value":2}]),
 F("f_industry_3",70,0,2,["f_industry_2"],eff=[mod("production_factor",0.1)]),
 F("f_army_1",70,1,0,eff=[{"type":"add_building","key":"military_industry","value":1}]),
 F("f_army_2",70,1,1,["f_army_1"],eff=[mod("attack_factor",0.05),mod("defense_factor",0.05)]),
 F("f_army_3",35,1,2,["f_army_2"],eff=[{"type":"add_manpower","value":20000}]),
 F("f_science_1",70,2,0,eff=[{"type":"add_research_slot","value":1}]),
 F("f_science_2",70,2,1,["f_science_1"],eff=[mod("research_speed",0.1)]),
 F("f_politics",35,4,0,eff=[{"type":"add_political_power","value":100}]),
 F("f_path_democracy",70,3,1,["f_politics"],ex=["f_path_monarchy","f_path_dictatorship"],eff=[{"type":"set_ideology","key":"democracy"},{"type":"add_stability","value":0.1}]),
 F("f_path_monarchy",70,4,1,["f_politics"],ex=["f_path_democracy","f_path_dictatorship"],eff=[{"type":"set_ideology","key":"monarchy"},mod("political_power_gain",0.05),{"type":"add_stability","value":0.05}]),
 F("f_path_dictatorship",70,5,1,["f_politics"],ex=["f_path_democracy","f_path_monarchy"],eff=[{"type":"set_ideology","key":"authoritarianism"},mod("political_power_gain",0.15)]),
 F("f_national_unity",70,4,2,any_=["f_path_democracy","f_path_monarchy","f_path_dictatorship"],eff=[{"type":"add_stability","value":0.1},{"type":"add_political_power","value":50}]),
]}
w("defs/focus_trees.json", [generic])

colors = ["#c0392b","#2980b9","#27ae60","#8e44ad","#d35400","#16a085","#f1c40f","#7f8c8d","#e84393","#6c5ce7"]
ideo = ["monarchy","democracy","authoritarianism","neutral","monarchy","democracy","authoritarianism","neutral","neutral","neutral"]
countries = []
for i in range(10):
    c = {"tag":"C%02d"%(i+1),"color":colors[i],"ideology":ideo[i],"startMoney":150,"startPoliticalPower":50}
    if i >= 8: c["minor"] = True
    countries.append(c)
scenario = {"id":"placeholder","startYear":1000,"startMonth":1,"startDay":1,"seed":20261127,"map":"procedural",
 "generator":{"width":120,"height":80,"landRatio":0.55,"regionSize":30,"noiseScale":0.06},
 "countries":countries,"regions":[],"wars":[],"alliances":[],"relations":{}}
w("scenarios/placeholder/scenario.json", scenario)

ru = {
 # terrain
 "ocean":"Океан","plains":"Равнины","grassland":"Луга","forest":"Лес","hills":"Холмы","mountains":"Горы","desert":"Пустыня","marsh":"Болото",
 "steel":"Сталь","coal":"Уголь","oil":"Нефть","aluminium":"Алюминий","tungsten":"Вольфрам","tundra":"Тундра / лёд",
 "civilian_industry":"Гражданская промышленность","military_industry":"Военный завод","farm":"Ферма","market":"Рынок","university":"Университет",
 "barracks":"Казармы","fortress":"Крепость","government_office":"Административное здание",
 "infantry_1":"Ополчение","cavalry_1":"Конница","archers_1":"Лучники","infantry_2":"Линейная пехота","cavalry_2":"Драгуны","artillery_2":"Пушки",
 "infantry_3":"Стрелки","artillery_3":"Полевая артиллерия","armor_3":"Броневики","infantry_4":"Пехота","armor_4":"Танки","mech_infantry_5":"Мотопехота",
 "agriculture_1":"Земледелие","tools_1":"Инструменты","drill_1":"Строевая подготовка","writing_1":"Письменность","horsemanship_1":"Верховая езда","masonry_1":"Каменная кладка",
 "gunpowder_2":"Порох","banking_2":"Банковское дело","machinery_2":"Механизмы","ballistics_2":"Баллистика","printing_2":"Книгопечатание","logistics_2":"Логистика",
 "industrialization_3":"Индустриализация","rifling_3":"Нарезное оружие","combustion_3":"Двигатель внутреннего сгорания","conscription_3":"Всеобщая воинская повинность","electricity_3":"Электричество",
 "automatic_weapons_4":"Автоматическое оружие","motorization_4":"Моторизация","mass_production_4":"Массовое производство","computing_5":"Вычислительная техника","mechanization_5":"Механизация",
 "era_1":"Эпоха I","era_2":"Эпоха II","era_3":"Эпоха III","era_4":"Эпоха IV","era_5":"Эпоха V",
 "neutral":"Нейтралитет","democracy":"Демократия","monarchy":"Монархия","authoritarianism":"Авторитаризм","socialism":"Социализм","junta":"Военная хунта",
 "volunteer_army":"Добровольная армия","limited_conscription":"Ограниченный призыв","extensive_conscription":"Расширенный призыв",
 "civilian_economy":"Гражданская экономика","partial_mobilization":"Частичная мобилизация","war_economy":"Военная экономика",
 "conscription":"Призыв","economy":"Экономика",
 "f_industry_1":"Развитие промышленности","f_industry_2":"Новые заводы","f_industry_3":"Индустриальная держава",
 "f_army_1":"Армейские заказы","f_army_2":"Военная реформа","f_army_3":"Резервы",
 "f_science_1":"Академия наук","f_science_2":"Научный прорыв","f_politics":"Политический курс",
 "f_path_democracy":"Путь демократии","f_path_monarchy":"Путь монархии","f_path_dictatorship":"Путь диктатуры","f_national_unity":"Национальное единство",
 # ui
 "ui_money":"Казна","ui_pp":"Полит. власть","ui_manpower":"Призывники","ui_science":"Наука/день","ui_stability":"Стабильность","ui_era":"Эпоха",
 "ui_construction":"Строительство/день","ui_military":"Военпром/день","ui_food":"Еда","ui_paused":"ПАУЗА","ui_speed":"Скорость",
 "ui_map_political":"Политика","ui_map_terrain":"Рельеф","ui_map_regions":"Регионы","ui_map_supply":"Снабжение","ui_map_resources":"Ресурсы",
 "ui_choose_country":"Выбери страну: кликни по карте и нажми «Играть»","ui_play_as":"Играть","ui_build":"Строить","ui_recruit":"Нанять",
 "ui_research":"Исследования","ui_focus":"Фокусы","ui_diplomacy":"Дипломатия","ui_laws":"Законы","ui_declare_war":"Объявить войну",
 "ui_peace":"Предложить мир","ui_improve":"Улучшить отношения (25)","ui_alliance":"Союз","ui_advance_era":"Перейти в следующую эпоху",
 "ui_region":"Регион","ui_population":"Население","ui_owner":"Владелец","ui_controller":"Контроль","ui_terrain":"Местность","ui_resource":"Ресурс",
 "ui_units":"Войска","ui_queue":"Очередь","ui_close":"Закрыть","ui_save":"Сохранить","ui_load":"Загрузить","ui_at_war":"В войне с",
 "ui_peace_made":"заключён мир","ui_capitulated":"капитулировала","ui_built":"Построено","ui_saved":"Игра сохранена","ui_no_save":"Сохранения нет","ui_loaded":"Игра загружена",
 "ui_world_subtitle":"Мир «Земля» · 19 стран · прототип","ui_continue":"Продолжить","ui_singleplayer":"Играть одному","ui_new_game":"Новая игра","ui_online":"Играть онлайн","ui_stage":"этап",
 "ui_settings":"Настройки","ui_help":"Справка","ui_quit":"Выход","ui_language":"Язык","ui_ranks":"Места в мире","ui_rank_eco":"эк.","ui_rank_army":"арм.","ui_rank_tech":"тех.","ui_rank_area":"пл.","ui_rank_living":"ур.жизни",
 "ui_production":"Произв.","ui_free_slot":"свободный слот","ui_days":"дн.","ui_atk":"атк","ui_def":"защ","ui_people":"чел.","ui_war_short":"война","ui_ally_short":"союз",
 "err_bad_tile":"Сюда нельзя","err_cannot_enter":"Туда нельзя пройти (нет войны или вода)","err_unknown_building":"Неизвестное здание","err_bad_region":"Неверный регион","err_not_your_region":"Это не ваш регион","err_locked":"Ещё не открыто",
 "err_era_required":"Нужна более поздняя эпоха","err_tech_required":"Нужна технология","err_region_full":"В регионе нет места","err_no_money":"Не хватает денег","err_no_manpower":"Не хватает призывников",
 "err_no_steel":"Не хватает стали","err_no_oil":"Не хватает нефти","err_no_coal":"Не хватает угля","err_no_aluminium":"Не хватает алюминия","err_no_tungsten":"Не хватает вольфрама",
 "err_not_available":"Недоступно","err_no_free_slot":"Нет свободного слота","err_already_active":"Уже действует","err_no_political_power":"Не хватает политической власти","err_bad_target":"Неверная цель","err_unknown_army":"Такой армии нет","err_army_empty":"В армии нет дивизий","err_not_same_stretch":"Эти две точки на разных участках границы",
 "err_already_at_war":"Уже в войне","err_allied":"Это союзник","err_treaty_forbids_war":"Договор запрещает этой стране нападать","err_not_at_war":"Нет войны","err_refused":"Противник отказался от мира",
 "err_last_era":"Это последняя эпоха","err_need_techs":"Нужно больше технологий текущей эпохи","err_not_possible":"Невозможно","err_relations_too_low":"Отношения слишком низкие (нужно 50+)",
 "development":"Развитие","support_engineers":"Инженерная рота","support_recon":"Разведрота","support_medics":"Медицинская рота","support_artillery":"Артиллерийская рота","support_logistics":"Рота снабжения",
 "tpl_infantry":"Пехотная дивизия","tpl_combined":"Смешанная дивизия","tpl_mobile":"Подвижная дивизия","spirit_lat_homeland":"Дух родной земли",
 "ui_divisions":"Дивизии","ui_fronts":"Фронты","ui_templates":"Шаблоны","ui_new_template":"Новый шаблон","ui_add_defaults":"Вернуть стандартные","ui_battalions":"Батальоны","ui_support":"Поддержка","ui_click_remove":"клик — убрать","ui_category":"Тип","ui_save_template":"Сохранить шаблон","ui_delete":"Удалить","ui_development":"Развитие","ui_big_city":"Большой город","ui_siege":"Осада","ui_siege_time":"Время осады","ui_links":"Дороги к соседям","ui_road":"Дорога","ui_rail":"Рельсы","ui_trench":"Окопы","ui_groups":"Группы армий","ui_group":"Группа","ui_new_group":"Новая группа","ui_selected_in":"Выбранные → в группу","ui_release_selected":"Выбранные → в авто","ui_front":"Фронт","ui_fronts_hint":"Направления рисуются на границе с соседом (в мире — на постоянном фронте, только оборона). Главная операция — нужен широкий участок и достаточно врагов напротив.","ui_auto_directions":"Авто-направления","ui_width":"Ширина","ui_new_direction_here":"Новое направление у выбранного хекса","ui_direction":"Направление","ui_enemies":"Врагов","ui_divisions_short":"див.","ui_attack":"Атака","ui_hold":"Оборона","ui_main_op":"Главная операция","ui_unset_main":"Снять главную","ui_pin_selected":"Выбранные → сюда","ui_no_fronts":"Фронтов пока нет: создайте фронт в панели армии (в мире или на войне).","cat_infantry":"Пехота","cat_mobile":"Мобильные","cat_ranged":"Дальнобойные","cat_armor":"Броня","cat_support":"Поддержка",
 "err_unknown_template":"Нет такого шаблона","err_tpl_no_battalions":"В дивизии нет батальонов","err_tpl_too_many_battalions":"Слишком много батальонов","err_tpl_too_many_support":"Слишком много рот поддержки",
 "err_tpl_bad_battalion":"Это не батальон","err_tpl_bad_support":"Это не рота поддержки","err_bad_name":"Плохое название","err_template_in_use":"Шаблон используется","err_unknown_group":"Нет такой группы",
 "err_unknown_front":"Нет такого фронта","err_unknown_direction":"Нет такого направления","err_no_tiles":"Не выбран участок границы","err_no_border":"Нет линии фронта","err_not_border":"Это не ваша граница с этой страной",
 "err_bad_mode":"Неверный режим","err_main_too_narrow":"Главная операция: участок слишком узкий","err_main_too_few_enemies":"Главная операция: слишком мало вражеских дивизий","err_main_already_set":"На фронте уже есть главная операция",
 "err_no_link":"Нет связи между регионами","err_already_building":"Уже строится","err_max_level":"Максимальный уровень","err_need_road":"Сначала дорога 2 уровня","err_bad_kind":"Неверный тип",
 "ui_hint":"ЛКМ — выбрать, ПКМ — приказ движения, Пробел — пауза, 1–5 — скорость, WASD/колесо — камера, F5/F9 — сохранить/загрузить",
}
# supply points / closed borders (RU = translation; EN is written first below)
ru.update({
 "ui_supply_point":"Пункт снабжения","ui_build_supply_point":"Построить пункт снабжения","ui_remove_supply_point":"Снести пункт снабжения",
 "ui_supply_range":"Радиус снабжения","ui_under_construction":"строится","ui_supply_active":"работает",
 "ui_supply_limits":"Пункты снабжения: регион {0}/{1} · страна {2}/{3}",
 "ui_supply_point_built":"Пункт снабжения построен","ui_supply_point_captured":"Пункт снабжения уничтожен: тайл захвачен",
 "ui_supply_point_removed":"Пункт снабжения снесён","ui_supply_point_defeated":"Пункт снабжения уничтожен: страна пала",
 "ui_hub_captured":"Пункт снабжения захвачен","ui_hub_returned":"Пункт снабжения вернулся владельцу","ui_hub_lost":"Пункт снабжения потерян: захвачен врагом","ui_hub_annexed":"Пункт снабжения перешёл вместе с регионом",
 "ui_hub_captured_state":"захвачен: радиус вдвое меньше, без бонуса развития","ui_hub_captured_tip":"Захваченный пункт снабжения: работает на захватчика, пока он держит тайл, но радиус вдвое меньше и бонуса развития нет. Тайл станет его по договору - ограничение исчезнет; вернётся владельцу вместе с тайлом.",
 "err_not_your_tile":"Это не ваш тайл или он не под вашим контролем","err_already_has_point":"Здесь уже есть пункт снабжения",
 "err_region_limit":"В регионе достигнут лимит пунктов снабжения","err_country_limit":"Достигнут лимит пунктов снабжения страны",
 "err_no_supply_point":"Здесь нет пункта снабжения","err_no_access":"Граница закрыта: дивизия не может сделать ни шагу",
 "err_advance_not_adjacent":"Туда нельзя наступать: рядом нет наших тайлов","err_advance_not_connected":"Туда нельзя наступать: наши соседние тайлы отрезаны от снабжения",
 "err_advance_too_deep":"Туда нельзя наступать: фланги отстали, наступайте шире","ui_enclave_collapsed":"Окружённый очаг пал",
 "err_retreat_not_needed":"Отход не нужен: дивизия дома, в снабжении, и организация не ниже порога","err_retreat_no_path":"Отходить некуда: рядом нет своей снабжаемой земли",
 "err_retreating":"Дивизия отходит и не принимает других приказов","err_retreat_cooldown":"Дивизия только что отошла: на вражескую землю пока нельзя",
 "ui_retreat":"Отвести","ui_tip_retreat":"Отвести выбранные дивизии на ближайшую свою снабжаемую землю. Можно, если организация ниже {0}%, дивизия {1} дн. отрезана или {2} дн. стоит в закрытой области большого города. По дороге она проходит вражеские тайлы, не захватывая их; атаковать не может, а {3} дн. после отхода на вражескую землю не пойдёт.",
 "ui_retreat_started":"Дивизия отходит","ui_retreat_done":"Отход завершён","ui_retreat_abort":"Отход прерван: путь закрыт","ui_retreating":"Отходит",
})
# commanders, training, reinforcement (English first, then Russian; same keys in both)
CMD_EN = {
 "trait_trench_engineer":"Trench Engineer","trait_logistician":"Logistician","trait_assault_specialist":"Assault Specialist",
 "trait_defender":"Defender","trait_cautious":"Cautious","trait_aggressive":"Aggressive",
 "ui_commanders":"Commanders","ui_commander":"Commander","ui_level":"Level","ui_traits":"Traits","ui_xp":"XP",
 "ui_assign_commander":"Assign commander","ui_unassign_commander":"Remove commander","ui_no_commander":"no commander",
 "ui_train":"Train","ui_training":"Training","ui_cancel_training":"Cancel training","ui_reinforce":"Reinforce","ui_reinforce_priority":"Reinforcement priority",
 "ui_commander_level_up":"Commander promoted",
 "err_unknown_commander":"Unknown commander","err_army_has_commander":"This army already has a commander","err_already_assigned":"The commander already leads this army",
 "err_not_assigned":"The commander has no army","err_bad_days":"Training length out of range","err_no_units":"No divisions selected","err_unknown_unit":"Unknown division",
 "err_in_battle":"The division is in battle","err_not_on_own_tile":"Training needs your own territory","err_already_training":"Already training",
 "err_fully_trained":"Training cannot raise experience further","err_not_training":"Not training","err_training":"The division is training: cancel the training first",
}
CMD_RU = {
 "trait_trench_engineer":"Инженер окопов","trait_logistician":"Снабженец","trait_assault_specialist":"Мастер штурма",
 "trait_defender":"Защитник","trait_cautious":"Осторожный","trait_aggressive":"Агрессивный",
 "ui_commanders":"Командиры","ui_commander":"Командир","ui_level":"Уровень","ui_traits":"Черты","ui_xp":"Опыт",
 "ui_assign_commander":"Назначить командира","ui_unassign_commander":"Снять командира","ui_no_commander":"нет командира",
 "ui_train":"Обучать","ui_training":"Обучение","ui_cancel_training":"Отменить обучение","ui_reinforce":"Пополнять","ui_reinforce_priority":"Приоритет пополнения",
 "ui_commander_level_up":"Командир повышен",
 "err_unknown_commander":"Нет такого командира","err_army_has_commander":"У этой армии уже есть командир","err_already_assigned":"Командир уже ведёт эту армию",
 "err_not_assigned":"У командира нет армии","err_bad_days":"Срок обучения вне допустимых пределов","err_no_units":"Дивизии не выбраны","err_unknown_unit":"Нет такой дивизии",
 "err_in_battle":"Дивизия в бою","err_not_on_own_tile":"Обучать можно только на своей территории","err_already_training":"Уже обучается",
 "err_fully_trained":"Обучение больше не повышает опыт","err_not_training":"Не обучается","err_training":"Дивизия обучается: сначала отмените обучение",
}
assert set(CMD_EN) == set(CMD_RU), "commander strings: en/ru keys differ"
ru.update(CMD_RU)
# HoI4-style HUD shell: side panels, hotbar, tooltips (English first, then Russian; same keys in both)
HUD_EN = {
 "ui_government":"Government","ui_economy":"Construction & Economy","ui_army":"Army",
 "ui_tip_government":"Government: overview, spirits, national focus (political tasks), laws. Key G",
 "ui_tip_research":"Research. Key R",
 "ui_tip_diplomacy":"Diplomacy: relations, wars, alliances. Key P",
 "ui_tip_economy":"Construction queue, supply points and the list of regions with development. Key E",
 "ui_tip_army":"Army: division templates, army groups, commanders, orders for fronts. Key M",
 "ui_tip_flag":"{0}\nClick to open the Government panel (G)",
 "ui_tip_close":"Close (Esc)","ui_tip_map_mode":"Map mode",
 "ui_tip_money":"Treasury and net income per day: income minus the upkeep of divisions (more in a big army and for veterans), buildings (more in a crowded region) and supply points.\nTreasury: {0}\nNet income: {1} per day",
 "ui_tip_pp":"Political power: spent on laws, war declarations and other decisions.\nStock: {0}\nPer day: {1}",
 "ui_tip_stability":"Stability of the country: {0}%.\nTrend over the last days: {1}.",
 "ui_tip_manpower":"Manpower pool: people who can still be recruited into divisions. The pool is capped at a share of your population, and every division costs people each day.\nPool: {0}\nChange per day: {1}",
 "ui_tip_production":"Military production per day: points that finish the divisions in the recruit queue.\nNow: {0}\nConstruction per day: {1}",
 "ui_tip_food":"Food balance per day: surplus (+) or shortage (-), summed over your regions. Regions do not share food: a region that eats more than it grows loses {0} people per day for every missing food point, a region with a surplus gains the same. A shortage never touches stability, money or divisions; it only shrinks the population and with it the manpower pool. Farms (+3 food each) and more land fix it.",
 "ui_tip_food_short":"Now: {0} food short in {1} of {2} regions.{3}\nPopulation: {4} people per day ({5} % per year).",
 "ui_tip_food_spare":" The other regions have {0} spare.",
 "ui_tip_food_ok":"Now: no region is short of food. Population: +{0} people per day.",
 "ui_tip_money_leak":"Treasury leak: savings above {0} months of income ({1}) lose {2} % of the excess every day, so a hoard cannot grow for ever. Now: {3} over the limit, {4} lost per day.",
 "ui_tip_money_noleak":"Treasury leak: savings above {0} months of income ({1}) lose {2} % of the excess every day. You are under the limit, nothing is lost.",
 "ui_details":"Details","ui_collapse":"Collapse","ui_tip_details":"Open or close the full region panel: buildings, recruiting, roads, supply point, divisions.","ui_region_details":"Region",
 "ui_tip_log":"Event log: the last 3 lines. Hover to see the history, click to keep it open.","ui_tip_log_pin":"Event log: click to close it again when the mouse leaves.","ui_tip_log_unpin":"Event log (kept open): click to let it close.","ui_log_empty":"Nothing has happened yet.",
 "ui_disband":"Disband","ui_tip_disband":"Disband every division of this army for good. Only in peace; the money and people spent are not refunded.","ui_disband_confirm":"Disband {0} ({1} divisions)? This cannot be undone.","err_at_war":"Divisions cannot be disbanded at war","ui_alliance_formed":"Alliance formed",
 "ui_tip_science":"Science points per day.",
 "ui_tip_pause":"Pause / resume (Space)","ui_tip_speed":"Game speed {0} (key {0})","ui_date_tip":"Current date",
 "ui_tip_fronts":"Fronts: summary of the war fronts. Orders are given in Army > Armies. Key T",
 "ui_trend_up":"rising","ui_trend_down":"falling","ui_trend_flat":"steady",
 "ui_per_day":"per day","ui_production_short":"Production","ui_na":"n/a","ui_not_implemented":"Not implemented yet","ui_planned":"Planned",
 "ui_on":"on","ui_off":"off","ui_pinned":"pinned","ui_show":"Show","ui_free":"free","ui_done":"Done","ui_occupied":"occupied",
 "ui_overview":"Overview","ui_national_focus":"National focus","ui_ideology":"Ideology","ui_spirits":"National spirits","ui_no_spirits":"No national spirits yet.",
 "ui_decisions":"Decisions","ui_decisions_na":"Decisions are not implemented yet.","ui_dev_summary":"Average development {0}/5 over {1} regions",
 "ui_tip_tab_overview":"Stability, spirits, development, decisions","ui_tip_tab_focus":"Political tasks: the national focus tree","ui_tip_tab_laws":"Laws of the country",
 "ui_focus_hint":"The national focus is the list of political tasks. Hover a task to see what it gives.","ui_no_current_focus":"No focus is being worked on.",
 "ui_research_placeholder":"There is no technology tree yet. This panel is a placeholder; the full tree is planned.",
 "ui_science_now":"Science: {0} points per day.","ui_research_proto":"Prototype research list (temporary, until the tree exists)",
 "ui_relations":"Relations","ui_wars":"Wars","ui_alliances":"Alliances","ui_war":"War","ui_attackers":"Attackers","ui_defenders":"Defenders",
 "ui_no_wars":"No wars at the moment.","ui_no_alliances":"No alliances.","ui_improve_short":"Improve",
 "ui_tip_tab_relations":"Relations with every country; declare war, improve relations, ally, make peace","ui_tip_tab_wars":"All wars that are going on","ui_tip_tab_alliances":"Alliance blocs",
 "ui_tip_relation":"Relation with this country, -100 to +100. Relations fall over time between neighbours.",
 "ui_tip_tab_queue":"Buildings, divisions and supply points being built","ui_tip_tab_regions":"Your regions with development; build development here",
 "ui_regions":"Regions","ui_build_queue":"Construction queue","ui_recruit_queue":"Recruitment queue","ui_supply_points":"Supply points",
 "ui_nothing_queued":"Nothing is queued.","ui_no_supply_points":"No supply points yet. Build them on a tile (select a tile of yours).","ui_develop":"Develop",
 "ui_tab_divisions":"Divisions & Templates","ui_doctrines":"Doctrines","ui_armies":"Armies",
 "ui_tip_tab_divisions":"Design division templates","ui_tip_tab_armies":"Army groups, commanders, training, orders for fronts",
 "ui_add_battalion":"Add a battalion","ui_add_support":"Add a support company","ui_tip_defaults":"Adds the standard templates for what you have unlocked",
 "ui_trait_attack":"attack","ui_trait_defense":"defense","ui_trait_org":"organization recovery","ui_trait_trench":"dig-in speed","ui_trait_supply":"less attrition out of supply",
 "ui_change_commander":"Change commander","ui_no_free_commanders":"No free commanders.","ui_no_groups":"No army groups yet. Select divisions on the map, name a group and press +.",
 "ui_tip_selected_in":"Put the divisions selected on the map into this army group","ui_tip_delete_group":"Delete this army group (its divisions stay)",
 "ui_tip_release":"Give the selected divisions back to the automatic distribution",
 "ui_selected_divisions":"Selected divisions: {0}","ui_select_divisions_hint":"Select divisions on the map (click them or drag a box).","ui_train_days":"Train {0} days",
 "ui_tip_train":"Training costs {0} money and {1} manpower per division per day and gives experience, at most {2} of the maximum. The division cannot move while training.",
 "ui_tip_reinforce":"Reinforcement priority: idle supplied divisions restore strength faster, paid from the manpower pool.",
 "ui_front_orders":"Orders for fronts","ui_tip_front_group":"Click to cycle which army group takes this front",
 "ui_tip_new_direction":"Make a direction from the border hexes nearest to the selected hex","ui_tip_mode":"Hold or attack along this direction",
 "ui_tip_main_op":"The main operation gets an attack bonus; it needs a wide enough segment and enough enemy divisions","ui_tip_pin":"Pin the selected divisions to this direction",
 "ui_tip_remove_direction":"Remove this direction",
 "ui_fronts_summary_hint":"Summary of your fronts (war and standing). Orders are not given here: use Army > Armies.","ui_open_army_orders":"Open Army > Armies to give orders","ui_tip_open_army":"Directions, hold/attack, main operation and army groups",
 "ui_losses":"Losses","ui_supply_short":"Supply","ui_air":"Air","ui_fleet":"Fleet","ui_hex":"hex","ui_air_support":"Air support needed","ui_fleet_support":"Fleet support needed",
 "ui_tip_col_hex":"Border hexes of the front","ui_tip_col_div":"Divisions assigned to the directions of this front",
 "ui_tip_col_losses":"Strength missing in the divisions on this front (current damage). Casualties are not counted over time yet.",
 "ui_tip_col_supply":"Divisions on this front that are out of supply / all divisions on it","ui_tip_col_enemy":"Enemy divisions near the front. A question mark means a fog-of-war estimate.",
 "ui_front_no_directions":"No directions on this front yet: no divisions are assigned. Draw them in Army > Armies.",
 "ui_mod_production_factor":"Production","ui_mod_construction_speed":"Construction speed","ui_mod_military_production_factor":"Military production",
 "ui_mod_research_speed":"Research speed","ui_mod_political_power_gain":"Political power gain","ui_mod_money_factor":"Money income","ui_mod_recruitable_factor":"Recruitable manpower",
 "ui_mod_attack_factor":"Attack","ui_mod_defense_factor":"Defense","ui_mod_stability_daily":"Stability per day","ui_mod_population_growth":"Population growth",
 "ui_mod_supply_range":"Supply range","ui_mod_movement_speed":"Movement speed","ui_mod_organization_factor":"Organization","ui_mod_home_defense":"Home defense",
 "ui_income":"Income","ui_tip_new_group":"Creates the group; divisions selected on the map move into it at once","ui_group_name_hint":"New army group name...","ui_mod_trench_factor":"Dig-in speed","ui_mod_experience_gain":"Experience gain","ui_mod_siege_speed":"Siege speed",
}
HUD_RU = {
 "ui_government":"Правительство","ui_economy":"Строительство и экономика","ui_army":"Армия",
 "ui_tip_government":"Правительство: обзор, духи, национальный фокус (политические задачи), законы. Клавиша G",
 "ui_tip_research":"Исследования. Клавиша R",
 "ui_tip_diplomacy":"Дипломатия: отношения, войны, союзы. Клавиша P",
 "ui_tip_economy":"Очередь строительства, пункты снабжения и список регионов с развитием. Клавиша E",
 "ui_tip_army":"Армия: шаблоны дивизий, армейские группы, командиры, приказы для фронтов. Клавиша M",
 "ui_tip_flag":"{0}\nНажмите, чтобы открыть панель правительства (G)",
 "ui_tip_close":"Закрыть (Esc)","ui_tip_map_mode":"Режим карты",
 "ui_tip_money":"Казна и чистый доход в день: доход минус содержание дивизий (дороже в большой армии и для ветеранов), зданий (дороже в застроенном регионе) и пунктов снабжения.\nКазна: {0}\nЧистый доход: {1} в день",
 "ui_tip_pp":"Политическая власть: тратится на законы, объявление войны и другие решения.\nЗапас: {0}\nВ день: {1}",
 "ui_tip_stability":"Стабильность страны: {0}%.\nДинамика за последние дни: {1}.",
 "ui_tip_manpower":"Пул призывников: люди, которых ещё можно набрать в дивизии. Пул ограничен долей населения, и каждая дивизия ежедневно стоит людей.\nПул: {0}\nИзменение в день: {1}",
 "ui_tip_production":"Военное производство в день: очки, которые достраивают дивизии из очереди найма.\nСейчас: {0}\nСтроительство в день: {1}",
 "ui_tip_food":"Баланс еды в день: избыток (+) или нехватка (-) по всем вашим регионам. Регионы едой не делятся: регион, который съедает больше, чем растит, теряет {0} чел. в день за каждую недостающую единицу еды, регион с избытком столько же набирает. Нехватка не трогает стабильность, деньги и дивизии: она только уменьшает население, а с ним и пул призывников. Помогают фермы (+3 еды каждая) и новые земли.",
 "ui_tip_food_short":"Сейчас: не хватает {0} еды в {1} из {2} регионов.{3}\nНаселение: {4} чел. в день ({5} % в год).",
 "ui_tip_food_spare":" В остальных регионах избыток: {0}.",
 "ui_tip_food_ok":"Сейчас: ни одному региону еды не хватает. Население: +{0} чел. в день.",
 "ui_tip_money_leak":"Утечка казны: накопления выше {0} мес. дохода ({1}) теряют {2} % излишка каждый день, поэтому запас не растёт бесконечно. Сейчас: {3} сверх предела, теряется {4} в день.",
 "ui_tip_money_noleak":"Утечка казны: накопления выше {0} мес. дохода ({1}) теряют {2} % излишка каждый день. Вы ниже предела, ничего не теряется.",
 "ui_details":"Подробнее","ui_collapse":"Свернуть","ui_tip_details":"Открыть или закрыть полную панель региона: здания, найм, дороги, пункт снабжения, дивизии.","ui_region_details":"Регион",
 "ui_tip_log":"Журнал событий: последние 3 строки. Наведите, чтобы увидеть историю, щёлкните, чтобы оставить открытым.","ui_tip_log_pin":"Журнал событий: щёлкните, чтобы он снова закрывался, когда мышь уйдёт.","ui_tip_log_unpin":"Журнал событий (открыт): щёлкните, чтобы он мог закрыться.","ui_log_empty":"Пока ничего не происходило.",
 "ui_disband":"Распустить","ui_tip_disband":"Насовсем распустить все дивизии этой армии. Только в мире; потраченные деньги и люди не возвращаются.","ui_disband_confirm":"Распустить {0} (дивизий: {1})? Отменить нельзя.","err_at_war":"На войне дивизии распускать нельзя","ui_alliance_formed":"Союз заключён",
 "ui_tip_science":"Очки науки в день.",
 "ui_tip_pause":"Пауза / продолжить (Пробел)","ui_tip_speed":"Скорость игры {0} (клавиша {0})","ui_date_tip":"Текущая дата",
 "ui_tip_fronts":"Фронты: сводка по фронтам войны. Приказы отдаются в Армия > Армии. Клавиша T",
 "ui_trend_up":"растёт","ui_trend_down":"падает","ui_trend_flat":"без изменений",
 "ui_per_day":"в день","ui_production_short":"Производство","ui_na":"н/д","ui_not_implemented":"Ещё не реализовано","ui_planned":"Запланировано",
 "ui_on":"вкл","ui_off":"выкл","ui_pinned":"закреплена","ui_show":"Показать","ui_free":"свободен","ui_done":"Выполнено","ui_occupied":"оккупирован",
 "ui_overview":"Обзор","ui_national_focus":"Национальный фокус","ui_ideology":"Идеология","ui_spirits":"Национальные духи","ui_no_spirits":"Национальных духов пока нет.",
 "ui_decisions":"Решения","ui_decisions_na":"Решения ещё не реализованы.","ui_dev_summary":"Среднее развитие {0}/5 в {1} регионах",
 "ui_tip_tab_overview":"Стабильность, духи, развитие, решения","ui_tip_tab_focus":"Политические задачи: дерево национального фокуса","ui_tip_tab_laws":"Законы страны",
 "ui_focus_hint":"Национальный фокус — список политических задач. Наведите на задачу, чтобы увидеть, что она даёт.","ui_no_current_focus":"Сейчас ни один фокус не выполняется.",
 "ui_research_placeholder":"Дерева технологий пока нет. Эта панель — заглушка; полное дерево запланировано.",
 "ui_science_now":"Наука: {0} очков в день.","ui_research_proto":"Временный список исследований (пока нет дерева)",
 "ui_relations":"Отношения","ui_wars":"Войны","ui_alliances":"Союзы","ui_war":"Война","ui_attackers":"Нападающие","ui_defenders":"Обороняющиеся",
 "ui_no_wars":"Сейчас войн нет.","ui_no_alliances":"Союзов нет.","ui_improve_short":"Улучшить",
 "ui_tip_tab_relations":"Отношения с каждой страной; объявить войну, улучшить отношения, союз, мир","ui_tip_tab_wars":"Все идущие войны","ui_tip_tab_alliances":"Союзные блоки",
 "ui_tip_relation":"Отношение к этой стране от -100 до +100. Между соседями отношения со временем портятся.",
 "ui_tip_tab_queue":"Строящиеся здания, дивизии и пункты снабжения","ui_tip_tab_regions":"Ваши регионы с развитием; здесь можно строить развитие",
 "ui_regions":"Регионы","ui_build_queue":"Очередь строительства","ui_recruit_queue":"Очередь найма","ui_supply_points":"Пункты снабжения",
 "ui_nothing_queued":"В очереди ничего нет.","ui_no_supply_points":"Пунктов снабжения пока нет. Стройте их на тайле (выберите свой тайл).","ui_develop":"Развить",
 "ui_tab_divisions":"Дивизии и шаблоны","ui_doctrines":"Доктрины","ui_armies":"Армии",
 "ui_tip_tab_divisions":"Создание шаблонов дивизий","ui_tip_tab_armies":"Армейские группы, командиры, обучение, приказы для фронтов",
 "ui_add_battalion":"Добавить батальон","ui_add_support":"Добавить роту поддержки","ui_tip_defaults":"Добавляет стандартные шаблоны для того, что у вас открыто",
 "ui_trait_attack":"атака","ui_trait_defense":"защита","ui_trait_org":"восстановление организации","ui_trait_trench":"скорость окопов","ui_trait_supply":"меньше потерь вне снабжения",
 "ui_change_commander":"Сменить командира","ui_no_free_commanders":"Свободных командиров нет.","ui_no_groups":"Армейских групп пока нет. Выберите дивизии на карте, назовите группу и нажмите +.",
 "ui_tip_selected_in":"Поместить дивизии, выбранные на карте, в эту армейскую группу","ui_tip_delete_group":"Удалить эту армейскую группу (дивизии останутся)",
 "ui_tip_release":"Вернуть выбранные дивизии автоматическому распределению",
 "ui_selected_divisions":"Выбрано дивизий: {0}","ui_select_divisions_hint":"Выберите дивизии на карте (щелчок или рамка).","ui_train_days":"Обучать {0} дн.",
 "ui_tip_train":"Обучение стоит {0} денег и {1} людей на дивизию в день и даёт опыт, не больше {2} от максимума. Обучающаяся дивизия не двигается.",
 "ui_tip_reinforce":"Приоритет пополнения: простаивающие дивизии в снабжении быстрее восстанавливают силу за счёт пула призывников.",
 "ui_front_orders":"Приказы для фронтов","ui_tip_front_group":"Нажмите, чтобы выбрать, какая армейская группа держит этот фронт",
 "ui_tip_new_direction":"Создать направление из пограничных гексов рядом с выбранным гексом","ui_tip_mode":"Держать или наступать на этом направлении",
 "ui_tip_main_op":"Главная операция получает бонус к атаке; нужен достаточно широкий участок и достаточно вражеских дивизий","ui_tip_pin":"Закрепить выбранные дивизии за этим направлением",
 "ui_tip_remove_direction":"Убрать это направление",
 "ui_fronts_summary_hint":"Сводка по вашим фронтам (военным и постоянным). Приказы здесь не отдаются: используйте Армия > Армии.","ui_open_army_orders":"Открыть Армия > Армии для приказов","ui_tip_open_army":"Направления, держать/наступать, главная операция и армейские группы",
 "ui_losses":"Потери","ui_supply_short":"Снабжение","ui_air":"Авиа","ui_fleet":"Флот","ui_hex":"гекс","ui_air_support":"Нужна поддержка авиации","ui_fleet_support":"Нужна поддержка флота",
 "ui_tip_col_hex":"Пограничные гексы фронта","ui_tip_col_div":"Дивизии, назначенные на направления этого фронта",
 "ui_tip_col_losses":"Недостающая сила дивизий на этом фронте (текущий урон). Накопленные потери пока не считаются.",
 "ui_tip_col_supply":"Дивизии на этом фронте без снабжения / все дивизии на нём","ui_tip_col_enemy":"Вражеские дивизии у фронта. Знак вопроса — оценка из-за тумана войны.",
 "ui_front_no_directions":"На этом фронте ещё нет направлений: дивизии не назначены. Нарисуйте их в Армия > Армии.",
 "ui_mod_production_factor":"Производство","ui_mod_construction_speed":"Скорость строительства","ui_mod_military_production_factor":"Военное производство",
 "ui_mod_research_speed":"Скорость исследований","ui_mod_political_power_gain":"Прирост политической власти","ui_mod_money_factor":"Денежный доход","ui_mod_recruitable_factor":"Призывники",
 "ui_mod_attack_factor":"Атака","ui_mod_defense_factor":"Защита","ui_mod_stability_daily":"Стабильность в день","ui_mod_population_growth":"Рост населения",
 "ui_mod_supply_range":"Радиус снабжения","ui_mod_movement_speed":"Скорость движения","ui_mod_organization_factor":"Организация","ui_mod_home_defense":"Защита родины",
 "ui_income":"Доход","ui_tip_new_group":"Создаёт группу; выбранные на карте дивизии сразу переходят в неё","ui_group_name_hint":"Название новой армейской группы...","ui_mod_trench_factor":"Скорость окопов","ui_mod_experience_gain":"Прирост опыта","ui_mod_siege_speed":"Скорость осады",
}
assert set(HUD_EN) == set(HUD_RU), "HUD strings: en/ru keys differ: " + str(sorted(set(HUD_EN) ^ set(HUD_RU)))
ru.update(HUD_RU)
# Army control: box select, army bar, supply/experience overlays, template editor (English first, then Russian; same keys in both)
ARMY_EN = {
 "ui_form_army":"Form army ({0})","ui_army_default_name":"Army {0}","ui_army_name":"Name of the new army","ui_create":"Create","ui_cancel":"Cancel",
 "ui_army_formed":"Army \"{0}\" formed from {1} divisions","ui_tip_form_army":"Make an army (an army group) from the selected divisions. Drag a rectangle on the map to select divisions; hold Shift to add.",
 "ui_general":"General","ui_no_traits":"no traits","ui_tip_no_general":"No general. Use Assign general: free generals are listed with their traits.",
 "ui_str_short":"Str","ui_org_short":"Org","ui_army_window":"Army","ui_aw_front":"Front","ui_aw_train":"Train and reinforce","ui_aw_plans":"Plans and orders","ui_aw_general":"General","ui_aw_divisions":"Divisions","ui_aw_no_plans":"No front yet: press Create front and pick a border.","ui_aw_orders":"Move orders: {0} by hand, {1} of {2} divisions walking.","ui_aw_no_limit":"No command limit: an army without a general keeps any number of divisions.","ui_aw_sure":"Sure?","ui_aw_unsupplied":"Out of supply: organization drops every day.","ui_aw_close":"Close (Esc)","ui_tiles":"tiles","ui_orders_btn":"Orders","ui_tip_orders_btn":"Open or close the army window: front, training, orders, general, divisions.","ui_tip_army_card":"Click: select. Double click: select and show on the map.",
 "ui_reserve_army":"Reserve","ui_reserve_moved":"{0} divisions moved to Reserve","ui_reserve_log":"Command limit {1}: {0} divisions moved to Reserve","ui_rank_major":"Major general","ui_rank_lieutenant":"Lieutenant general","ui_rank_general":"General","ui_command_limit":"Command limit",
 "ui_tip_general_limit":"Command limit of this rank: {0} divisions. An army with this general keeps at most that many; the surplus moves to the Reserve army (nothing is lost, nobody walks away). A higher rank commands more; without a general an army has no limit. To command more: assign a higher-rank general or split the army.",
 "ui_divisions_count":"Divisions","ui_strength":"Strength","ui_organization":"Organization",
 "ui_tip_army_strength":"Average strength of the divisions of this army (how many men are left).","ui_tip_army_org":"Average organization: fighting spirit. It falls in battle and out of supply.",
 "ui_create_front":"Create front","ui_tip_create_front":"Pick a border: hover any border of your country with a neighbour. Click: whole border. Shift+drag: only a part. Hotkey F. Esc or right click cancels.",
 "ui_pick_border_banner":"Hover a border: click covers all of it with this army, Shift+drag only a part. Right click to cancel.",
 "ui_pick_need_army":"Select an army first, then press Create front.",
 "ui_pick_hover":"<b>{0}</b> border · {1} tiles","ui_pick_hover_click":"Click: whole border, army \"{0}\" ({1} divisions) covers it. Shift+drag: only a part.",
 "ui_pick_hover_part":"Release: army \"{0}\" covers only these {1} tiles.",
 "ui_order_no_supply":"No supply there: organization drops {0} a day",
 "ui_start_hint_supply":"Few border tiles have supply. Press Build supply point on the army panel.",
 "ui_start_hint_chip":"Only {0} of {1} border tiles have supply, so divisions cannot spread along your border. Build a supply point.","ui_tip_hint_dismiss":"Hide this hint",
 "ui_order_no_supply_log":"Order: no supply at {0}",
 "ui_pick_no_supply":"No supply on this border: build a supply point","ui_pick_some_supply":"{0} of {1} tiles supplied: divisions stand only on those.",
 "ui_front_created_stretch":"Front created: army \"{0}\" holds the {1} border, {2} tiles. It starts on Hold.",
 "ui_supply_cover":"{0} of {1} tiles supplied","ui_tag_supply":"{0} of {1} supplied","ui_tag_nosupply":"NO SUPPLY","ui_supply_cover_front":"<b>{0}</b> border: {1} of {2} tiles supplied",
 "ui_fix_supply":"Build supply point for this front","ui_fix_supply_short":"Build supply point",
 "ui_tip_fix_supply":"Builds ONE supply point on your tile in region {0}. It will supply {1} of the {2} tiles of this front that have none. Cost ${3}, ready in {4} days. Nothing is built until you press this.",
 "ui_fix_supply_done":"Supply point ordered in region {0}: {1} more tiles of this front get supply in {2} days. Cost ${3}.",
 "ui_tip_line_supply":"{0} of {1} tiles of this line have supply. The dashed orange band marks the tiles without supply: divisions stand only on tiles that have it.",
 "ui_pick_fix_hint":"The button at the top builds a supply point for the border you last pointed at.",
 "err_no_supply_tile":"No tile of yours is near enough to bring supply to this front","err_supply_under_construction":"A supply point for this front is already under construction",
 "err_nothing_to_fix":"Every tile of this front already has supply","err_supply_unknown":"Supply is calculated after the first day",
 "ui_army_front_line":"Front: {0} border, {1} tiles, {2} divisions","ui_army_no_front":"No front yet. Press Create front and pick a border.",
 "ui_auto_cover_on":"Auto-cover on: idle divisions will hold your borders","ui_auto_cover_off":"Auto-cover off: divisions stay where they are",
 "ui_tag_hold":"HOLD","ui_tag_attack":"ATTACK","ui_tag_peace":"PEACE","ui_tag_div":"{0} div.",
 "ui_tip_line_hold":"Hold (solid line): the army defends this stretch of the border and digs in. It does not advance.",
 "ui_tip_line_attack":"Attack (solid line with an arrow): the army pushes across this stretch toward the target region of the enemy.",
 "ui_tip_line_peace":"Peace (dashed line): a standing front. In peace the divisions only hold this stretch; Attack becomes possible at war. Nobody enters foreign land.",
 "ui_tip_line_info":"{0} border · {1} tiles · {2} divisions","ui_tip_line_army":"Army: {0}","ui_tip_line_noarmy":"No army of its own: free divisions fill it.",
 "ui_legend_fronts":"Front lines on the map","ui_legend_line_hold":"Solid line: Hold at war. The army defends this stretch.","ui_legend_line_attack":"Solid line with an arrow: Attack. The army pushes toward the enemy.","ui_legend_line_peace":"Dashed line: peace (standing front). Hold only; nobody enters foreign land.","ui_legend_tag":"Tag on a line: HOLD, ATTACK or PEACE, the number of divisions on it, and the army name when it is selected.",
 "ui_auto_cover":"Auto-cover borders","ui_tip_auto_cover":"Idle divisions spread along your fronts in Hold stance and directions are made for you. It never attacks and never enters foreign land in peace. Divisions in training or with a manual order are left alone.","ui_peace_tag":"peace","ui_war_tag":"war",
 "ui_pick_front_country":"Create a front against:","ui_standing_front":"Standing front","ui_remove_standing":"Remove standing front","ui_tip_remove_standing":"Remove the standing front: in peace it disappears with its directions, at war it stays as an ordinary front.",
 "ui_tip_attack_peace":"No war with this country: only Hold is possible in peace.","ui_standing_created":"Standing front against {0} created","err_attack_in_peace":"No attacks in peace: only Hold","err_not_neighbour":"That country does not border yours","err_front_exists":"There is already a front against that country",
 "ui_pick_border_err":"No border here. Hover a border line of your country with a neighbour and click.",
 "ui_no_war_front":"No neighbouring countries.","ui_front_created":"Front created: army \"{0}\" against {1}. It starts on Hold.",
 "ui_tip_hold":"Hold: the army defends and digs in along its front.","ui_tip_attack":"Attack: the army pushes toward the target region of its front. Not available in peace.","ui_tip_need_front":"Create a front for this army first.",
 "ui_assign_general":"Assign general","ui_change_general":"Change general","ui_tip_assign_general":"Pick a free general. Level, traits and what they give are shown before you choose.",
 "ui_free_generals":"Free generals","ui_no_bonus":"no bonuses","ui_tip_remove_general":"The army keeps its divisions and loses the general's bonuses.",
 "ui_stop_training":"Stop training","ui_tip_train_days":"Click to change the training length (10, 30 or 60 days)",
 "ui_training_progress":"Training: {0} of {1} divisions, up to {2} days left · costs ${3}/day and {4} men/day",
 "ui_training_cost":"Training would cost ${0}/day and {1} men/day · average experience {2} (training stops at {3})",
 "ui_reinforce_status":"Reinforcement: priority on for {0} of {1} divisions · {2} below full strength · up to {3} men/day",
 "ui_select":"Select","ui_tip_select_army":"Select all divisions of this army on the map",
 "ui_and_more":"...and {0} more","ui_experience":"Experience","ui_supply":"Supply","ui_supplied":"supplied","ui_out_of_supply":"OUT OF SUPPLY",
 "ui_legend_range":"Supply range (number = steps)","ui_legend_captured":"Triangle: captured supply hub (half range)","ui_legend_hatch":"Your tiles out of supply","ui_legend_warning":"Division out of supply","ui_legend_route":"Route of the selected division (red = cut off)",
 "ui_supply_overlay":"Supply overlay","ui_supply_legend":"Outline = range of a supply point or the capital. Hatched = your tiles out of supply. Triangle with ! = a division out of supply. Dashed line = supply route of the selected division (red: cut off).",
 "ui_tip_capital_range":"Capital: supplies tiles up to {0} steps away","ui_tip_point_range":"Supply point: supplies tiles up to {0} steps away",
 "ui_step_pick":"Pick a template","ui_step_pick_hint":"Click one to edit it, or start a new one. The number is how many divisions use it.","ui_tip_template_row":"Edit this template. Divisions that use it change with it.",
 "ui_tip_new_template":"Start an empty template",
 "ui_designer_hint":"A division is made of up to 9 battalions (the fighting parts) and up to 3 support companies (small bonuses). Click + to add a part, click a part to remove it. The numbers below update at once.",
 "ui_template_name":"Template name","ui_no_parts_yet":"Nothing added yet. Pick battalions from the list below.","ui_optional":"optional","ui_preview":"Preview",
 "ui_atk_full":"Attack","ui_def_full":"Defense","ui_stat_speed":"Speed","ui_stat_type":"Type","ui_stat_manpower":"Manpower","ui_stat_production":"Production cost","ui_stat_money":"Money cost","ui_stat_resource":"Resource cost",
 "ui_days_per_tile":"days per tile","ui_days_short":"d/tile",
 "ui_tip_stat_attack":"Damage the division deals when it attacks.","ui_tip_stat_defense":"Damage the division deals back when it is attacked.",
 "ui_tip_stat_org":"Fighting spirit. It falls in battle and out of supply; at 0 the division retreats.","ui_tip_stat_hp":"Strength: how many men it has. At 0 the division is destroyed.",
 "ui_tip_stat_speed":"Days to cross one plains tile. Lower is faster; the slowest battalion sets the speed.","ui_tip_stat_type":"The main kind of the battalions. Some kinds are strong against others.",
 "ui_tip_stat_manpower":"People taken from your manpower pool when you recruit it.","ui_tip_stat_production":"Military production points the division needs before it appears.",
 "ui_tip_stat_money":"Money paid when you order it.","ui_tip_stat_resource":"Strategic resources paid when you order it.",
 "ui_hover_for_details":"hover a part for details","ui_part_limit":"This division is full: remove a part first.",
 "ui_strong_against":"Strong against {0}: x{1}",
 "ui_cat_tip_infantry":"cheap and balanced, holds ground","ui_cat_tip_mobile":"fast, good for breakthroughs","ui_cat_tip_ranged":"strong attack from behind the line","ui_cat_tip_armor":"heavy: strong attack and defense, expensive","ui_cat_tip_support":"gives bonuses to the whole division",
 "ui_unsaved":"Unsaved changes","ui_saved_state":"Saved","ui_tip_save_template":"Save the template. Divisions that use it change with it.","ui_tip_delete_template":"Delete this template (not possible while divisions use it)",
}
ARMY_RU = {
 "ui_form_army":"Сформировать армию ({0})","ui_army_default_name":"Армия {0}","ui_army_name":"Название новой армии","ui_create":"Создать","ui_cancel":"Отмена",
 "ui_army_formed":"Армия «{0}» сформирована из {1} дивизий","ui_tip_form_army":"Создать армию (армейскую группу) из выбранных дивизий. Выделяйте дивизии рамкой на карте; Shift добавляет к выделению.",
 "ui_general":"Генерал","ui_no_traits":"без черт","ui_tip_no_general":"Генерала нет. Нажмите «Назначить генерала»: свободные генералы показаны с чертами.",
 "ui_str_short":"Сила","ui_org_short":"Орг.","ui_army_window":"Армия","ui_aw_front":"Фронт","ui_aw_train":"Обучение и пополнение","ui_aw_plans":"Планы и приказы","ui_aw_general":"Генерал","ui_aw_divisions":"Дивизии","ui_aw_no_plans":"Фронта ещё нет: нажмите «Создать фронт» и выберите границу.","ui_aw_orders":"Приказы: {0} вручную, идут {1} из {2} дивизий.","ui_aw_no_limit":"Лимита нет: армия без генерала держит любое число дивизий.","ui_aw_sure":"Точно?","ui_aw_unsupplied":"Нет снабжения: организация падает каждый день.","ui_aw_close":"Закрыть (Esc)","ui_tiles":"тайлов","ui_orders_btn":"Приказы","ui_tip_orders_btn":"Открыть или закрыть окно армии: фронт, обучение, приказы, генерал, дивизии.","ui_tip_army_card":"Щелчок — выбрать. Двойной щелчок — выбрать и показать на карте.",
 "ui_reserve_army":"Резерв","ui_reserve_moved":"Дивизий переведено в резерв: {0}","ui_reserve_log":"Лимит командования {1}: в резерв переведено дивизий: {0}","ui_rank_major":"Генерал-майор","ui_rank_lieutenant":"Генерал-лейтенант","ui_rank_general":"Генерал","ui_command_limit":"Лимит командования",
 "ui_tip_general_limit":"Лимит командования этого звания: {0} дивизий. Армия с этим генералом держит не больше; остальные переходят в армию «Резерв» (ничего не пропадает, никто не уходит с места). Чем выше звание, тем больше лимит; у армии без генерала лимита нет. Чтобы командовать большим числом: назначьте генерала повыше или разделите армию.",
 "ui_divisions_count":"Дивизий","ui_strength":"Сила","ui_organization":"Организация",
 "ui_tip_army_strength":"Средняя сила дивизий этой армии (сколько в них людей).","ui_tip_army_org":"Средняя организация: боевой дух. Падает в бою и без снабжения.",
 "ui_create_front":"Создать фронт","ui_tip_create_front":"Выберите границу: наведите на любую границу вашей страны с соседом. Щелчок: вся граница. Shift+протяжка: только часть. Клавиша F. Esc или правый щелчок — отмена.",
 "ui_pick_border_banner":"Наведите на границу: щелчок — армия прикроет её всю, Shift+протяжка — только часть. Правый щелчок — отмена.",
 "ui_pick_need_army":"Сначала выберите армию, потом нажмите «Создать фронт».",
 "ui_pick_hover":"Граница с <b>{0}</b> · {1} тайлов","ui_pick_hover_click":"Щелчок: вся граница, армия «{0}» ({1} дивизий) прикроет её. Shift+протяжка: только часть.",
 "ui_pick_hover_part":"Отпустите: армия «{0}» прикроет только эти {1} тайлов.",
 "ui_order_no_supply":"Там нет снабжения: организация падает на {0} в день",
 "ui_start_hint_supply":"Снабжение есть лишь на малой части приграничных тайлов. Нажмите «Построить пункт снабжения» на панели армии.",
 "ui_start_hint_chip":"Снабжение есть лишь на {0} из {1} приграничных тайлов: дивизии не смогут встать вдоль границы. Постройте пункт снабжения.","ui_tip_hint_dismiss":"Скрыть подсказку",
 "ui_order_no_supply_log":"Приказ: нет снабжения: {0}",
 "ui_pick_no_supply":"На этой границе нет снабжения: постройте пункт снабжения","ui_pick_some_supply":"Снабжение на {0} из {1} тайлов: дивизии стоят только на них.",
 "ui_front_created_stretch":"Фронт создан: армия «{0}» держит границу с {1}, {2} тайлов. Начинает с обороны.",
 "ui_supply_cover":"Снабжение на {0} из {1} тайлов","ui_tag_supply":"снабжено {0} из {1}","ui_tag_nosupply":"НЕТ СНАБЖЕНИЯ","ui_supply_cover_front":"Граница с <b>{0}</b>: снабжение на {1} из {2} тайлов",
 "ui_fix_supply":"Построить пункт снабжения для этого фронта","ui_fix_supply_short":"Построить пункт снабжения",
 "ui_tip_fix_supply":"Строит ОДИН пункт снабжения на вашем тайле в регионе {0}. Он даст снабжение {1} из {2} тайлов этого фронта, у которых его нет. Цена ${3}, готовность через {4} дн. Пока вы не нажмёте, ничего не строится.",
 "ui_fix_supply_done":"Пункт снабжения заказан в регионе {0}: ещё {1} тайлов фронта получат снабжение через {2} дн. Цена ${3}.",
 "ui_tip_line_supply":"На {0} из {1} тайлов этой линии есть снабжение. Пунктирная оранжевая полоса — тайлы без снабжения: дивизии стоят только там, где оно есть.",
 "ui_pick_fix_hint":"Кнопка сверху строит пункт снабжения для границы, на которую вы показывали последней.",
 "err_no_supply_tile":"Нет вашего тайла достаточно близко, чтобы дать снабжение этому фронту","err_supply_under_construction":"Пункт снабжения для этого фронта уже строится",
 "err_nothing_to_fix":"На всех тайлах этого фронта уже есть снабжение","err_supply_unknown":"Снабжение считается после первого дня",
 "ui_army_front_line":"Фронт: граница с {0}, {1} тайлов, {2} дивизий","ui_army_no_front":"Фронта ещё нет. Нажмите «Создать фронт» и выберите границу.",
 "ui_auto_cover_on":"Авто-прикрытие включено: свободные дивизии будут держать ваши границы","ui_auto_cover_off":"Авто-прикрытие выключено: дивизии остаются на местах",
 "ui_tag_hold":"ОБОРОНА","ui_tag_attack":"АТАКА","ui_tag_peace":"МИР","ui_tag_div":"{0} див.",
 "ui_tip_line_hold":"Оборона (сплошная линия): армия защищает этот участок границы и окапывается. Не наступает.",
 "ui_tip_line_attack":"Атака (сплошная линия со стрелкой): армия наступает через этот участок на целевой регион врага.",
 "ui_tip_line_peace":"Мир (пунктир): постоянный фронт. В мире дивизии только держат участок; атака возможна на войне. На чужую землю никто не заходит.",
 "ui_tip_line_info":"Граница с {0} · {1} тайлов · {2} дивизий","ui_tip_line_army":"Армия: {0}","ui_tip_line_noarmy":"Своей армии нет: участок заполняют свободные дивизии.",
 "ui_legend_fronts":"Линии фронта на карте","ui_legend_line_hold":"Сплошная линия: оборона на войне. Армия защищает участок.","ui_legend_line_attack":"Сплошная линия со стрелкой: атака. Армия наступает на врага.","ui_legend_line_peace":"Пунктир: мир (постоянный фронт). Только оборона; на чужую землю никто не заходит.","ui_legend_tag":"Метка на линии: ОБОРОНА, АТАКА или МИР, число дивизий и название армии, если она выбрана.",
 "ui_auto_cover":"Авто-прикрытие границ","ui_tip_auto_cover":"Свободные дивизии сами встают вдоль ваших фронтов в обороне, направления создаются автоматически. Никогда не атакует и в мире не заходит на чужую землю. Дивизии на обучении и с ручным приказом не трогает.","ui_peace_tag":"мир","ui_war_tag":"война",
 "ui_pick_front_country":"Создать фронт против:","ui_standing_front":"Постоянный фронт","ui_remove_standing":"Снять постоянный фронт","ui_tip_remove_standing":"Убрать постоянный фронт: в мире он исчезнет вместе с направлениями, на войне останется как обычный фронт.",
 "ui_tip_attack_peace":"Войны с этой страной нет: в мире возможна только оборона.","ui_standing_created":"Постоянный фронт против {0} создан","err_attack_in_peace":"В мире нельзя наступать: только оборона","err_not_neighbour":"Эта страна не граничит с вами","err_front_exists":"Фронт против этой страны уже есть",
 "ui_pick_border_err":"Здесь нет границы. Наведите на линию границы вашей страны с соседом и щёлкните.",
 "ui_no_war_front":"Нет соседних стран.","ui_front_created":"Фронт создан: армия «{0}» против {1}. Начинает с обороны.",
 "ui_tip_hold":"Держать: армия обороняется и окапывается вдоль фронта.","ui_tip_attack":"Наступать: армия давит в сторону целевого региона фронта. В мире недоступно.","ui_tip_need_front":"Сначала создайте фронт для этой армии.",
 "ui_assign_general":"Назначить генерала","ui_change_general":"Сменить генерала","ui_tip_assign_general":"Выберите свободного генерала. Уровень, черты и что они дают видны до выбора.",
 "ui_free_generals":"Свободные генералы","ui_no_bonus":"без бонусов","ui_tip_remove_general":"Армия сохраняет дивизии и теряет бонусы генерала.",
 "ui_stop_training":"Остановить обучение","ui_tip_train_days":"Нажмите, чтобы сменить срок обучения (10, 30 или 60 дней)",
 "ui_training_progress":"Обучение: {0} из {1} дивизий, осталось до {2} дн. · стоит ${3}/день и {4} чел./день",
 "ui_training_cost":"Обучение будет стоить ${0}/день и {1} чел./день · средний опыт {2} (обучение останавливается на {3})",
 "ui_reinforce_status":"Пополнение: приоритет у {0} из {1} дивизий · {2} не на полной силе · до {3} чел./день",
 "ui_select":"Выбрать","ui_tip_select_army":"Выбрать на карте все дивизии этой армии",
 "ui_and_more":"...и ещё {0}","ui_experience":"Опыт","ui_supply":"Снабжение","ui_supplied":"снабжается","ui_out_of_supply":"НЕТ СНАБЖЕНИЯ",
 "ui_legend_range":"Радиус снабжения (число — шаги)","ui_legend_captured":"Треугольник: захваченный пункт снабжения (радиус вдвое меньше)","ui_legend_hatch":"Ваши тайлы без снабжения","ui_legend_warning":"Дивизия без снабжения","ui_legend_route":"Путь выбранной дивизии (красный — отрезана)",
 "ui_supply_overlay":"Слой снабжения","ui_supply_legend":"Контур — радиус пункта снабжения или столицы. Штриховка — ваши тайлы без снабжения. Треугольник с ! — дивизия без снабжения. Пунктир — путь снабжения выбранной дивизии (красный: отрезана).",
 "ui_tip_capital_range":"Столица: снабжает тайлы на расстоянии до {0} шагов","ui_tip_point_range":"Пункт снабжения: снабжает тайлы на расстоянии до {0} шагов",
 "ui_step_pick":"Выберите шаблон","ui_step_pick_hint":"Нажмите на шаблон, чтобы править его, или начните новый. Число — сколько дивизий его используют.","ui_tip_template_row":"Править этот шаблон. Дивизии с ним изменятся вместе с ним.",
 "ui_tip_new_template":"Начать пустой шаблон",
 "ui_designer_hint":"Дивизия состоит максимум из 9 батальонов (боевые части) и 3 рот поддержки (небольшие бонусы). Нажмите +, чтобы добавить часть, нажмите на часть, чтобы убрать. Цифры ниже обновляются сразу.",
 "ui_template_name":"Название шаблона","ui_no_parts_yet":"Пока ничего не добавлено. Выберите батальоны из списка ниже.","ui_optional":"по желанию","ui_preview":"Предпросмотр",
 "ui_atk_full":"Атака","ui_def_full":"Защита","ui_stat_speed":"Скорость","ui_stat_type":"Тип","ui_stat_manpower":"Призывники","ui_stat_production":"Стоимость производства","ui_stat_money":"Стоимость в деньгах","ui_stat_resource":"Стоимость ресурсов",
 "ui_days_per_tile":"дн. на тайл","ui_days_short":"дн./тайл",
 "ui_tip_stat_attack":"Урон, который дивизия наносит при атаке.","ui_tip_stat_defense":"Урон, который дивизия наносит в ответ, когда её атакуют.",
 "ui_tip_stat_org":"Боевой дух. Падает в бою и без снабжения; при 0 дивизия отступает.","ui_tip_stat_hp":"Сила: сколько в дивизии людей. При 0 дивизия уничтожена.",
 "ui_tip_stat_speed":"Дней на один равнинный тайл. Меньше — быстрее; скорость задаёт самый медленный батальон.","ui_tip_stat_type":"Основной род батальонов. Одни роды сильны против других.",
 "ui_tip_stat_manpower":"Люди, которые берутся из вашего пула призывников при найме.","ui_tip_stat_production":"Очки военного производства, нужные, чтобы дивизия появилась.",
 "ui_tip_stat_money":"Деньги, которые платятся при заказе.","ui_tip_stat_resource":"Стратегические ресурсы, которые платятся при заказе.",
 "ui_hover_for_details":"наведите на часть для подробностей","ui_part_limit":"Дивизия заполнена: сначала уберите часть.",
 "ui_strong_against":"Силён против «{0}»: ×{1}",
 "ui_cat_tip_infantry":"дёшево и сбалансированно, держит позиции","ui_cat_tip_mobile":"быстрые, хороши для прорыва","ui_cat_tip_ranged":"сильная атака из-за линии","ui_cat_tip_armor":"тяжёлые: сильная атака и защита, дорого","ui_cat_tip_support":"даёт бонусы всей дивизии",
 "ui_unsaved":"Есть несохранённые изменения","ui_saved_state":"Сохранено","ui_tip_save_template":"Сохранить шаблон. Дивизии с ним изменятся вместе с ним.","ui_tip_delete_template":"Удалить шаблон (нельзя, пока им пользуются дивизии)",
}
assert set(ARMY_EN) == set(ARMY_RU), "ARMY strings: en/ru keys differ: " + str(sorted(set(ARMY_EN) ^ set(ARMY_RU)))
ru.update(ARMY_RU)
# War score and peace deals: Diplomacy > Wars (English first, then Russian; same keys in both)
PEACE_EN = {
 "ui_back":"Back","ui_score":"Score","ui_tiles_held":"Tiles held","ui_peace_btn":"Peace","ui_held":"Held","ui_dev_short":"Dev.","ui_price":"Price","ui_capital":"capital",
 "ui_tip_peace_btn":"Open the peace deal: pick the enemy regions you want to take, pay for them with your war score, or offer white peace.",
 "ui_tip_score":"War score of a side. It grows every day for each enemy tile the side has held for 30+ days (more for developed regions, cities and the enemy capital) and for each destroyed enemy division; every division the side loses costs points. It is spent on regions in a peace deal.",
 "ui_tip_back_wars":"Back to the list of wars",
 "ui_deal_title":"Peace deal - war #{0}",
 "ui_deal_scores":"Your score: {0}      Enemy score: {1}",
 "ui_deal_tiles":"Enemy land you hold: {0} tiles      Your land the enemy holds: {1} tiles",
 "ui_tip_held_tiles":"Tiles of the other side that this side holds right now (they pay score every day after 30 days).",
 "ui_deal_hint":"Pick the enemy regions you want. The total price must not be more than your score. Regions you do not take go back to their owners, every army goes home and the war ends for everybody; an enemy country always keeps at least one region.",
 "ui_deal_no_regions":"The enemy side owns no regions.",
 "ui_tip_deal_pick":"Add this region to the deal or take it out again.",
 "ui_tip_held":"How much of the region your side already holds (tiles; the city counts as several). Held regions are cheaper.",
 "ui_tip_price":"Price in war score: more for developed, populous regions, cities and capitals; less the more of the region you hold. A taken region comes with all its tiles, buildings and people; it is restless for a while.",
 "ui_deal_total":"Total price: {0} of your score {1}      Regions picked: {2}",
 "ui_tip_total":"The total price of the picked regions against your war score. Red = you cannot pay it.",
 "ui_deal_accept":"Accept deal - regions: {0}","ui_deal_end":"End the war, no regions",
 "ui_tip_deal_accept":"The regions change owner at once and the war ends for every country in it.",
 "ui_tip_deal_end":"End the war without taking any region. Occupied land goes back to its owners.",
 "ui_deal_white":"Offer white peace",
 "ui_tip_deal_white":"Ask every enemy for white peace: occupied land goes back, nothing is paid. The AI may refuse.",
 "ui_deal_done":"Peace deal made. Regions taken: {0}",
 "ui_region_changed":"Region {0} now belongs to {1}","ui_peace_deal_made":"peace deal",
 "ui_supply_point_annexed":"Supply point under construction lost: region annexed",
 "err_unknown_war":"This war is over","err_not_in_war":"You are not in this war","err_duplicate_region":"A region is picked twice",
 "err_not_enemy_region":"A picked region does not belong to the enemy side","err_leaves_nothing":"An enemy country must keep at least one region",
 "err_score_too_low":"Not enough war score for this deal",
}
PEACE_RU = {
 "ui_back":"Назад","ui_score":"Счёт","ui_tiles_held":"Тайлов занято","ui_peace_btn":"Мир","ui_held":"Занято","ui_dev_short":"Разв.","ui_price":"Цена","ui_capital":"столица",
 "ui_tip_peace_btn":"Открыть мирный договор: выберите вражеские регионы, оплатите их очками войны или предложите белый мир.",
 "ui_tip_score":"Счёт войны стороны. Растёт каждый день за каждый вражеский тайл, который сторона держит 30+ дней (больше за развитые регионы, города и столицу врага), и за каждую уничтоженную вражескую дивизию; каждая потерянная дивизия отнимает очки. Тратится на регионы в мирном договоре.",
 "ui_tip_back_wars":"Назад к списку войн",
 "ui_deal_title":"Мирный договор - война #{0}",
 "ui_deal_scores":"Ваш счёт: {0}      Счёт врага: {1}",
 "ui_deal_tiles":"Вражеской земли у вас: {0} тайлов      Вашей земли у врага: {1} тайлов",
 "ui_tip_held_tiles":"Тайлы другой стороны, которые эта сторона держит сейчас (после 30 дней каждый приносит очки каждый день).",
 "ui_deal_hint":"Выберите вражеские регионы. Сумма цен не должна быть больше вашего счёта. Регионы, которые вы не берёте, возвращаются владельцам, армии идут домой, и война заканчивается для всех; у вражеской страны всегда остаётся хотя бы один регион.",
 "ui_deal_no_regions":"У вражеской стороны нет регионов.",
 "ui_tip_deal_pick":"Добавить регион в договор или убрать его.",
 "ui_tip_held":"Какую часть региона уже держит ваша сторона (тайлы; город считается за несколько). Занятые регионы дешевле.",
 "ui_tip_price":"Цена в очках войны: выше для развитых, людных регионов, городов и столиц; чем большая часть региона у вас в руках, тем он дешевле. Регион переходит со всеми тайлами, зданиями и людьми; какое-то время в нём неспокойно.",
 "ui_deal_total":"Итого: {0} при вашем счёте {1}      Выбрано регионов: {2}",
 "ui_tip_total":"Общая цена выбранных регионов против вашего счёта войны. Красный цвет - вы не можете её оплатить.",
 "ui_deal_accept":"Принять договор - регионов: {0}","ui_deal_end":"Закончить войну, без регионов",
 "ui_tip_deal_accept":"Регионы сразу меняют владельца, война заканчивается для всех её участников.",
 "ui_tip_deal_end":"Закончить войну, не беря регионов. Занятая земля возвращается владельцам.",
 "ui_deal_white":"Предложить белый мир",
 "ui_tip_deal_white":"Предложить белый мир каждому врагу: занятая земля возвращается, платить не нужно. ИИ может отказаться.",
 "ui_deal_done":"Мирный договор заключён. Взято регионов: {0}",
 "ui_region_changed":"Регион {0} теперь принадлежит: {1}","ui_peace_deal_made":"мирный договор",
 "ui_supply_point_annexed":"Строящийся пункт снабжения потерян: регион присоединён",
 "err_unknown_war":"Эта война уже закончилась","err_not_in_war":"Вы не участвуете в этой войне","err_duplicate_region":"Регион выбран дважды",
 "err_not_enemy_region":"Выбранный регион не принадлежит вражеской стороне","err_leaves_nothing":"У вражеской страны должен остаться хотя бы один регион",
 "err_score_too_low":"Не хватает очков войны для этого договора",
}
assert set(PEACE_EN) == set(PEACE_RU), "PEACE strings: en/ru keys differ: " + str(sorted(set(PEACE_EN) ^ set(PEACE_RU)))
# Week 1 batch (2026-12-10): notebook map, clock, world tension, globe intro, map menu. English first, Russian is the translation.
NOTEBOOK_EN = {
 "ui_map_animations":"Map animations","ui_tip_map_animations":"Ink strokes when a border changes hands, front lines that draw themselves, the erase between map modes and the moving ocean. Off: nothing on the map moves.",
 "ui_on":"On","ui_off":"Off",
 "ui_tip_clock_speed":"Speed {0}: one game day = {1} s","ui_paused_clock":"Paused (Space resumes)",
 "ui_tension":"World tension","ui_tension_thresholds":"Marks at 25 / 50 / 75 / 100. Sandbox: the world never ends, tension stays at 100.","ui_tension_why":"Why it changed","ui_tension_none":"Nothing has happened yet.",
 "ui_tension_up":"World tension passed {0}","ui_tension_down":"World tension fell below {0}",
 "tension_cause_war":"War: {0} → {1}","tension_cause_peace":"Peace: {0} ↔ {1}","tension_cause_region":"{1} passed to {0}","tension_cause_capital":"{0} took the capital of {1}",
 "tension_cause_capitulation":"{0} capitulated","tension_cause_food":"Food shortage in {0} regions","tension_cause_calm":"A month without war",
 "ui_intro_hint":"Click the globe","ui_skip_intro":"Skip intro","ui_tip_skip_intro":"Open the game straight on the map menu, without the globe.",
 "ui_menu_cycles":"Cycles","ui_menu_sandbox":"Sandbox","ui_menu_load":"Load","ui_menu_settings":"Settings","ui_menu_help":"Help","ui_menu_quit":"Quit",
 "ui_menu_cycles_text":"A world that ends. When world tension reaches 100, the Great Coming erases the world: you see how your cycle went, take one Legacy card, and the world starts again in 1345 with the same country. Scars and the Legacy stay.",
 "ui_menu_sandbox_text":"A world without an end: no Great Coming, play as long as you like.",
 "ui_menu_new_game":"Choose a country","ui_menu_load_text":"Load the quick save (F5 saves, F9 loads in the game).","ui_menu_no_save":"There is no quick save yet.",
 "ui_menu_quit_text":"Leave Clean State?","ui_menu_continue":"Back to the game","ui_menu_hint":"Point at a lit region of the map","ui_tip_menu_close":"Close (Esc)",
 "ui_menu_help_text":"The world of Zemlya was drawn in a school notebook. Pick a country, build divisions, draw fronts along borders and keep them supplied.\n\nMouse: left click selects, drag a box selects divisions, right click moves them. Keys: Space pause, 1-5 speed, F create a front for the selected army, V supply map, Esc closes, F5 / F9 save / load.",
}
# Week 2 batch (2026-12-11): the cycle (Great Coming, summary, legacy cards, reset, scars). English first, Russian is the translation.
CYCLE_EN = {
 "ui_tension_thresholds_cycles":"Marks at 25 / 50 / 75 / 100. At 100 the Great Coming erases the world and a new cycle begins in 1345.",
 "ui_cycle_label":"Cycle {0}","ui_cycle_great_coming":"The Great Coming","ui_cycle_summary_title":"Cycle {0} is over",
 "ui_cycle_years":"{0} – {1} · {2} years","ui_cycle_your_country":"Your country",
 "ui_cycle_regions":"Regions: {0} → {1} ({2})","ui_cycle_wars":"Wars won {0} · lost {1} · drawn {2}","ui_cycle_peace":"Peace deals signed: {0}",
 "ui_cycle_style":"Play style: {0}","ui_cycle_biggest":"The biggest event","ui_cycle_none":"Nothing happened.",
 "ui_cycle_world":"The world","ui_cycle_top":"Most regions","ui_cycle_scars":"Scars left on the map: {0} battlefields, {1} old frontiers",
 "ui_cycle_winner":"The world remembers the winner: {0} starts the next cycle with its neighbours {1} opinion lower.",
 "ui_cycle_choose":"Choose your Legacy","ui_cycle_started":"Cycle {0} begins. The world remembers.",
 "ui_legacy_title":"Choose your Legacy","ui_legacy_text":"Take one card. It stays with {0} in every cycle to come; you can hold {1}, a new card then takes the place of one you choose.",
 "ui_legacy_take":"Take","ui_legacy_held":"Your Legacy ({0} of {1})","ui_legacy_none":"No cards yet.","ui_legacy_since":"since cycle {0}",
 "ui_legacy_replace_title":"Your Legacy is full","ui_legacy_replace_text":"{0} takes the place of one of your cards. Which one do you give up?","ui_legacy_give_up":"Give up",
 "style_conqueror":"Conqueror","style_builder":"Builder","style_diplomat":"Diplomat",
 "legacy_veterans":"Veterans","legacy_veterans_plus":"{0} experience for the starting divisions ({1} attack and defence)","legacy_veterans_minus":"{0} opinion with your land neighbours",
 "legacy_old_trenches":"Old Trenches","legacy_old_trenches_plus":"{0} defence on battlefield scars","legacy_old_trenches_minus":"{0} construction speed",
 "legacy_revanche":"Revanche","legacy_revanche_plus":"{0} attack against {1}, who took most of your regions","legacy_revanche_minus":"{0} stability",
 "legacy_factories":"Memory of Factories","legacy_factories_plus":"{0} production","legacy_factories_minus":"{0} division fewer at the start",
 "legacy_old_roads":"Old Roads","legacy_old_roads_plus":"{0} ready supply hub at the start","legacy_old_roads_minus":"{0} income",
 "legacy_granaries":"Granaries","legacy_granaries_plus":"{0} food","legacy_granaries_minus":"{0} recruits",
 "legacy_old_oaths":"Old Oaths","legacy_old_oaths_plus":"Start allied with {0}, the neighbour you were at peace with longest (for {1} years)","legacy_old_oaths_minus":"You join the wars of {0} at once",
 "legacy_peacemaker":"Peacemaker","legacy_peacemaker_plus":"World tension rises {0} slower","legacy_peacemaker_minus":"{0} war score to spend in peace deals",
 "legacy_trusted_name":"Trusted Name","legacy_trusted_name_plus":"{0} opinion with every country","legacy_trusted_name_minus":"{0} division upkeep",
 "scar_battlefield":"Battlefield of cycle {0}: +{1} % defence here (old trenches)","scar_frontier":"Old frontier of cycle {0}: a ready supply hub appears on it at the start of every cycle",
 "ui_oaths_end":"The Old Oaths with {0} have run out: the alliance is over","ui_ghost_borders":"Last cycle's borders","ui_tip_ghost_borders":"Faint grey lines where the borders ran at the end of the last cycle (Political mode).",
 "err_legacy_full":"Your Legacy holds 3 cards: choose one to give up","err_card_not_held":"You do not hold that card","err_card_not_offered":"That card was not offered",
 "err_no_offer":"There is no card to choose","err_cycle_not_over":"The cycle is not over","err_cycle_over":"The cycle is over","err_bad_value":"Bad value",
}
CYCLE_RU = {
 "ui_tension_thresholds_cycles":"Отметки 25 / 50 / 75 / 100. На 100 Великое Пришествие сотрёт мир, и новый цикл начнётся в 1345 году.",
 "ui_cycle_label":"Цикл {0}","ui_cycle_great_coming":"Великое Пришествие","ui_cycle_summary_title":"Цикл {0} окончен",
 "ui_cycle_years":"{0} – {1} · лет: {2}","ui_cycle_your_country":"Ваша страна",
 "ui_cycle_regions":"Регионы: {0} → {1} ({2})","ui_cycle_wars":"Войн выиграно {0} · проиграно {1} · вничью {2}","ui_cycle_peace":"Подписано мирных договоров: {0}",
 "ui_cycle_style":"Стиль игры: {0}","ui_cycle_biggest":"Главное событие","ui_cycle_none":"Ничего не произошло.",
 "ui_cycle_world":"Мир","ui_cycle_top":"Больше всего регионов","ui_cycle_scars":"Шрамы на карте: полей сражений {0}, старых рубежей {1}",
 "ui_cycle_winner":"Мир помнит победителя: {0} начнёт следующий цикл с отношением соседей на {1} ниже.",
 "ui_cycle_choose":"Выбрать Наследие","ui_cycle_started":"Начался цикл {0}. Мир помнит.",
 "ui_legacy_title":"Выберите Наследие","ui_legacy_text":"Возьмите одну карту. Она останется у страны «{0}» во всех следующих циклах; карт может быть {1}, новая займёт место той, которую вы выберете.",
 "ui_legacy_take":"Взять","ui_legacy_held":"Ваше Наследие ({0} из {1})","ui_legacy_none":"Карт пока нет.","ui_legacy_since":"с цикла {0}",
 "ui_legacy_replace_title":"Наследие заполнено","ui_legacy_replace_text":"Карта «{0}» займёт место одной из ваших. От какой отказаться?","ui_legacy_give_up":"Отказаться",
 "style_conqueror":"Завоеватель","style_builder":"Строитель","style_diplomat":"Дипломат",
 "legacy_veterans":"Ветераны","legacy_veterans_plus":"{0} опыта у стартовых дивизий ({1} к атаке и обороне)","legacy_veterans_minus":"{0} к отношениям с соседями по суше",
 "legacy_old_trenches":"Старые окопы","legacy_old_trenches_plus":"{0} к обороне на шрамах-полях сражений","legacy_old_trenches_minus":"{0} к скорости строительства",
 "legacy_revanche":"Реванш","legacy_revanche_plus":"{0} к атаке против страны «{1}», забравшей больше всего ваших регионов","legacy_revanche_minus":"{0} стабильности",
 "legacy_factories":"Память заводов","legacy_factories_plus":"{0} производства","legacy_factories_minus":"Дивизий на старте меньше на {0}",
 "legacy_old_roads":"Старые дороги","legacy_old_roads_plus":"{0} готовый пункт снабжения на старте","legacy_old_roads_minus":"{0} дохода",
 "legacy_granaries":"Житницы","legacy_granaries_plus":"{0} еды","legacy_granaries_minus":"{0} призывников",
 "legacy_old_oaths":"Старые клятвы","legacy_old_oaths_plus":"Начать в союзе со страной «{0}» — соседом, с которым вы дольше всех жили в мире (на {1} лет)","legacy_old_oaths_minus":"Вы сразу вступаете в войны страны «{0}»",
 "legacy_peacemaker":"Миротворец","legacy_peacemaker_plus":"Мировая напряжённость растёт на {0} медленнее","legacy_peacemaker_minus":"{0} очков войны в мирных договорах",
 "legacy_trusted_name":"Доброе имя","legacy_trusted_name_plus":"{0} к отношениям со всеми странами","legacy_trusted_name_minus":"{0} к содержанию дивизий",
 "scar_battlefield":"Поле сражения цикла {0}: +{1} % к обороне здесь (старые окопы)","scar_frontier":"Старый рубеж цикла {0}: в начале каждого цикла здесь появляется готовый пункт снабжения",
 "ui_oaths_end":"Старые клятвы со страной «{0}» истекли: союз окончен","ui_ghost_borders":"Границы прошлого цикла","ui_tip_ghost_borders":"Бледные серые линии там, где проходили границы в конце прошлого цикла (политический режим).",
 "err_legacy_full":"В Наследии уже 3 карты: выберите, от какой отказаться","err_card_not_held":"У вас нет этой карты","err_card_not_offered":"Эту карту не предлагали",
 "err_no_offer":"Выбирать нечего","err_cycle_not_over":"Цикл ещё не окончен","err_cycle_over":"Цикл окончен","err_bad_value":"Неверное значение",
}
assert set(CYCLE_EN) == set(CYCLE_RU), "CYCLE strings: en/ru keys differ: " + str(sorted(set(CYCLE_EN) ^ set(CYCLE_RU)))
NOTEBOOK_RU = {
 "ui_map_animations":"Анимация карты","ui_tip_map_animations":"Чернильный штрих, когда граница меняет хозяина, линии фронта, которые рисуются сами, стирание при смене режима карты и движение океана. Выключено: на карте ничего не движется.",
 "ui_on":"Вкл.","ui_off":"Выкл.",
 "ui_tip_clock_speed":"Скорость {0}: игровой день = {1} с","ui_paused_clock":"Пауза (Пробел — продолжить)",
 "ui_tension":"Мировая напряжённость","ui_tension_thresholds":"Отметки 25 / 50 / 75 / 100. Песочница: мир не кончается, напряжённость остаётся на 100.","ui_tension_why":"Почему изменилась","ui_tension_none":"Пока ничего не произошло.",
 "ui_tension_up":"Мировая напряжённость превысила {0}","ui_tension_down":"Мировая напряжённость опустилась ниже {0}",
 "tension_cause_war":"Война: {0} → {1}","tension_cause_peace":"Мир: {0} ↔ {1}","tension_cause_region":"{1} отошёл к {0}","tension_cause_capital":"{0}: взята столица {1}",
 "tension_cause_capitulation":"{0} капитулировала","tension_cause_food":"Нехватка еды в регионах: {0}","tension_cause_calm":"Месяц без войны",
 "ui_intro_hint":"Нажми на глобус","ui_skip_intro":"Пропускать заставку","ui_tip_skip_intro":"Открывать игру сразу на меню-карте, без глобуса.",
 "ui_menu_cycles":"Циклы","ui_menu_sandbox":"Песочница","ui_menu_load":"Загрузить","ui_menu_settings":"Настройки","ui_menu_help":"Справка","ui_menu_quit":"Выход",
 "ui_menu_cycles_text":"Мир, у которого есть конец. Когда мировая напряжённость дойдёт до 100, Великое Пришествие сотрёт мир: вы увидите итоги цикла, возьмёте одну карту Наследия, и мир начнётся заново в 1345 году с той же страной. Шрамы и Наследие останутся.",
 "ui_menu_sandbox_text":"Мир без конца: без Великого Пришествия, играй сколько хочешь.",
 "ui_menu_new_game":"Выбрать страну","ui_menu_load_text":"Загрузить быстрое сохранение (в игре F5 — сохранить, F9 — загрузить).","ui_menu_no_save":"Быстрого сохранения пока нет.",
 "ui_menu_quit_text":"Выйти из Clean State?","ui_menu_continue":"Вернуться в игру","ui_menu_hint":"Наведи на выделенный регион карты","ui_tip_menu_close":"Закрыть (Esc)",
 "ui_menu_help_text":"Мир «Земля» нарисован в школьной тетради. Выбери страну, собери дивизии, проведи фронты по границам и держи их на снабжении.\n\nМышь: левая кнопка — выбор, рамка — выбор дивизий, правая — приказ идти. Клавиши: Пробел — пауза, 1–5 — скорость, F — фронт для выбранной армии, V — карта снабжения, Esc — закрыть, F5 / F9 — сохранить / загрузить.",
}
# Intro polish batch (2026-12-11): frame rate, the hint, the logo, the crumple, the menu icons. English first, Russian is the translation.
INTRO_EN = {
 "ui_intro_hint":"Click the globe",
 "ui_frame_rate":"Frame rate","ui_frame_rate_monitor":"Monitor",
 "ui_tip_frame_rate":"Monitor: as many frames as your monitor shows (vSync; a 240 Hz monitor gets 240). 120 / 60 / 30: a cap, for a quieter or cooler computer.",
}
INTRO_RU = {
 "ui_intro_hint":"Нажмите на глобус",
 "ui_frame_rate":"Частота кадров","ui_frame_rate_monitor":"Монитор",
 "ui_tip_frame_rate":"Монитор: столько кадров, сколько показывает монитор (вертикальная синхронизация; монитор 240 Гц — 240 кадров). 120 / 60 / 30: предел, чтобы компьютер шумел и грелся меньше.",
}
ru.update(PEACE_RU)
ru.update(NOTEBOOK_RU)
ru.update(CYCLE_RU)
ru.update(INTRO_RU)
w("localization/ru.json", keep_world_names("ru", ru))
en = {
 # terrain, resources
 "ocean":"Ocean","plains":"Plains","grassland":"Grassland","forest":"Forest","hills":"Hills","mountains":"Mountains","desert":"Desert","marsh":"Marsh","tundra":"Tundra / ice",
 "steel":"Steel","coal":"Coal","oil":"Oil","aluminium":"Aluminium","tungsten":"Tungsten",
 # buildings
 "civilian_industry":"Civilian industry","military_industry":"Military industry","farm":"Farm","market":"Market","university":"University","barracks":"Barracks",
 "fortress":"Fortress","government_office":"Government office",
 # battalions
 "infantry_1":"Militia","cavalry_1":"Cavalry","archers_1":"Archers","infantry_2":"Line infantry","cavalry_2":"Dragoons","artillery_2":"Cannons",
 "infantry_3":"Riflemen","artillery_3":"Field artillery","armor_3":"Armoured cars","infantry_4":"Infantry","armor_4":"Tanks","mech_infantry_5":"Mechanized infantry",
 # techs
 "agriculture_1":"Agriculture","tools_1":"Tools","drill_1":"Drill","writing_1":"Writing","horsemanship_1":"Horsemanship","masonry_1":"Masonry",
 "gunpowder_2":"Gunpowder","banking_2":"Banking","machinery_2":"Machinery","ballistics_2":"Ballistics","printing_2":"Printing","logistics_2":"Logistics",
 "industrialization_3":"Industrialization","rifling_3":"Rifling","combustion_3":"Internal combustion engine","conscription_3":"Universal conscription","electricity_3":"Electricity",
 "automatic_weapons_4":"Automatic weapons","motorization_4":"Motorization","mass_production_4":"Mass production","computing_5":"Computing","mechanization_5":"Mechanization",
 "era_1":"Era I","era_2":"Era II","era_3":"Era III","era_4":"Era IV","era_5":"Era V",
 # ideologies, laws
 "neutral":"Neutrality","democracy":"Democracy","monarchy":"Monarchy","authoritarianism":"Authoritarianism","socialism":"Socialism","junta":"Military junta",
 "volunteer_army":"Volunteer army","limited_conscription":"Limited conscription","extensive_conscription":"Extensive conscription",
 "civilian_economy":"Civilian economy","partial_mobilization":"Partial mobilization","war_economy":"War economy","conscription":"Conscription","economy":"Economy",
 # focuses
 "f_industry_1":"Industrial development","f_industry_2":"New factories","f_industry_3":"Industrial power",
 "f_army_1":"Army orders","f_army_2":"Military reform","f_army_3":"Reserves",
 "f_science_1":"Academy of sciences","f_science_2":"Scientific breakthrough","f_politics":"Political course",
 "f_path_democracy":"Path of democracy","f_path_monarchy":"Path of monarchy","f_path_dictatorship":"Path of dictatorship","f_national_unity":"National unity",
 # errors
 "err_bad_tile":"Cannot go there","err_cannot_enter":"Cannot enter (no war or water)","err_unknown_building":"Unknown building","err_bad_region":"Bad region",
 "err_not_your_region":"Not your region","err_locked":"Not unlocked yet","err_era_required":"A later era is required","err_tech_required":"A technology is required",
 "err_region_full":"No room left in the region","err_no_money":"Not enough money","err_no_manpower":"Not enough manpower",
 "err_no_steel":"Not enough steel","err_no_oil":"Not enough oil","err_no_coal":"Not enough coal","err_no_aluminium":"Not enough aluminium","err_no_tungsten":"Not enough tungsten",
 "err_not_available":"Not available","err_no_free_slot":"No free slot","err_already_active":"Already active","err_no_political_power":"Not enough political power","err_bad_target":"Bad target","err_unknown_army":"That army does not exist","err_army_empty":"The army has no divisions","err_not_same_stretch":"Those two points are on different stretches of the border",
 "err_already_at_war":"Already at war","err_allied":"This is an ally","err_treaty_forbids_war":"A treaty forbids this country to attack","err_not_at_war":"Not at war","err_refused":"The enemy refused peace",
 "err_last_era":"This is the last era","err_need_techs":"More technologies of the current era are needed","err_not_possible":"Not possible","err_relations_too_low":"Relations are too low (50+ needed)",
 # supply points, closed borders
 "ui_supply_point":"Supply point","ui_build_supply_point":"Build supply point","ui_remove_supply_point":"Remove supply point",
 "ui_supply_range":"Supply range","ui_under_construction":"under construction","ui_supply_active":"active",
 "ui_supply_limits":"Supply points: region {0}/{1} · country {2}/{3}",
 "ui_supply_point_built":"Supply point built","ui_supply_point_captured":"Supply point destroyed: tile captured",
 "ui_supply_point_removed":"Supply point removed","ui_supply_point_defeated":"Supply point destroyed: country fell",
 "ui_hub_captured":"Supply hub captured","ui_hub_returned":"Supply hub returned to its owner","ui_hub_lost":"Supply hub lost to the enemy","ui_hub_annexed":"Supply hub passes with the region",
 "ui_hub_captured_state":"captured: half the range, no development bonus","ui_hub_captured_tip":"A captured supply hub works for the captor while it holds the tile, with half the range and no development bonus. It becomes fully theirs when the land does (peace deal, annexation) and goes back to its owner with the tile.",
 "err_not_your_tile":"This tile is not yours or not under your control","err_already_has_point":"A supply point is already here",
 "err_region_limit":"Supply point limit of the region reached","err_country_limit":"Supply point limit of the country reached",
 "err_no_supply_point":"No supply point here","err_no_access":"Closed border: the division cannot take a single step",
 "err_advance_not_adjacent":"Cannot advance there: none of our tiles touches it","err_advance_not_connected":"Cannot advance there: our tiles next to it are cut off from supply",
 "err_advance_too_deep":"Cannot advance there: our flanks are too far behind, advance on a wider front","ui_enclave_collapsed":"Cut-off pocket collapsed",
 "err_retreat_not_needed":"No retreat needed: the division is at home, supplied and above the organization threshold","err_retreat_no_path":"Nowhere to retreat: no supplied land of ours within reach",
 "err_retreating":"The division is retreating and takes no other orders","err_retreat_cooldown":"The division has just retreated: it cannot enter enemy land yet",
 "ui_retreat":"Retreat","ui_tip_retreat":"Withdraw the selected divisions to the nearest supplied land of ours. Allowed when organization is below {0}%, the division has been cut off for {1} days, or has stood {2} days in a closed big-city region. On the way it walks through enemy tiles without capturing them; it cannot attack, and for {3} days after the retreat it will not enter enemy land.",
 "ui_retreat_started":"Division retreating","ui_retreat_done":"Retreat finished","ui_retreat_abort":"Retreat stopped: the way is closed","ui_retreating":"Retreating",
}
en.update({"ui_money":"Treasury","ui_pp":"Political power","ui_manpower":"Manpower","ui_science":"Science/day","ui_stability":"Stability","ui_era":"Era",
 "ui_construction":"Construction/day","ui_military":"Mil. production/day","ui_food":"Food","ui_paused":"PAUSED","ui_speed":"Speed",
 "ui_map_political":"Political","ui_map_terrain":"Terrain","ui_map_regions":"Regions","ui_map_supply":"Supply","ui_map_resources":"Resources",
 "ui_choose_country":"Pick a country: click the map, then Play","ui_play_as":"Play","ui_build":"Build","ui_recruit":"Recruit",
 "ui_research":"Research","ui_focus":"Focus","ui_diplomacy":"Diplomacy","ui_laws":"Laws","ui_declare_war":"Declare war","ui_peace":"Offer peace",
 "ui_improve":"Improve relations (25)","ui_alliance":"Alliance","ui_advance_era":"Advance to next era","ui_region":"Region","ui_population":"Population",
 "ui_owner":"Owner","ui_controller":"Controller","ui_terrain":"Terrain","ui_resource":"Resource","ui_units":"Units","ui_queue":"Queue","ui_close":"Close",
 "ui_save":"Save","ui_load":"Load","ui_at_war":"At war with",
 "ui_peace_made":"peace","ui_capitulated":"capitulated","ui_built":"Built","ui_saved":"Game saved","ui_no_save":"No save","ui_loaded":"Game loaded",
 "ui_world_subtitle":"World of Zemlya · 19 nations · prototype","ui_continue":"Continue","ui_singleplayer":"Single player","ui_new_game":"New game","ui_online":"Play online","ui_stage":"stage",
 "ui_settings":"Settings","ui_help":"Help","ui_quit":"Quit","ui_language":"Language","ui_ranks":"World ranks","ui_rank_eco":"eco","ui_rank_army":"army","ui_rank_tech":"tech","ui_rank_area":"area","ui_rank_living":"living",
 "ui_production":"Prod.","ui_free_slot":"free slot","ui_days":"days","ui_atk":"atk","ui_def":"def","ui_people":"men","ui_war_short":"war","ui_ally_short":"ally",
 "development":"Development","support_engineers":"Engineer company","support_recon":"Recon company","support_medics":"Medical company","support_artillery":"Artillery company","support_logistics":"Logistics company",
 "tpl_infantry":"Infantry division","tpl_combined":"Combined division","tpl_mobile":"Mobile division","spirit_lat_homeland":"Spirit of the homeland",
 "ui_divisions":"Divisions","ui_fronts":"Fronts","ui_templates":"Templates","ui_new_template":"New template","ui_add_defaults":"Restore defaults","ui_battalions":"Battalions","ui_support":"Support","ui_click_remove":"click to remove","ui_category":"Type","ui_save_template":"Save template","ui_delete":"Delete","ui_development":"Development","ui_big_city":"Big city","ui_siege":"Siege","ui_siege_time":"Siege time","ui_links":"Links to neighbours","ui_road":"Road","ui_rail":"Rail","ui_trench":"Trenches","ui_groups":"Army groups","ui_group":"Group","ui_new_group":"New group","ui_selected_in":"Selected → group","ui_release_selected":"Selected → auto","ui_front":"Front","ui_fronts_hint":"Directions are drawn on the border with a neighbour (in peace on a standing front, Hold only). A main operation needs a wide segment and enough enemies opposite.","ui_auto_directions":"Auto directions","ui_width":"Width","ui_new_direction_here":"New direction at selected hex","ui_direction":"Direction","ui_enemies":"Enemies","ui_divisions_short":"div.","ui_attack":"Attack","ui_hold":"Hold","ui_main_op":"Main operation","ui_unset_main":"Unset main","ui_pin_selected":"Selected → here","ui_no_fronts":"No fronts yet: create one in the army panel (in peace or at war).","cat_infantry":"Infantry","cat_mobile":"Mobile","cat_ranged":"Ranged","cat_armor":"Armor","cat_support":"Support",
 "err_unknown_template":"Unknown template","err_tpl_no_battalions":"A division needs battalions","err_tpl_too_many_battalions":"Too many battalions","err_tpl_too_many_support":"Too many support companies",
 "err_tpl_bad_battalion":"Not a battalion","err_tpl_bad_support":"Not a support company","err_bad_name":"Bad name","err_template_in_use":"Template is in use","err_unknown_group":"Unknown group",
 "err_unknown_front":"Unknown front","err_unknown_direction":"Unknown direction","err_no_tiles":"No border segment selected","err_no_border":"No front line","err_not_border":"That is not your border with that country",
 "err_bad_mode":"Bad mode","err_main_too_narrow":"Main operation: segment too narrow","err_main_too_few_enemies":"Main operation: too few enemy divisions","err_main_already_set":"This front already has a main operation",
 "err_no_link":"No link between regions","err_already_building":"Already building","err_max_level":"Max level","err_need_road":"Road level 2 first","err_bad_kind":"Bad kind",
 "ui_hint":"LMB select, RMB move order, Space pause, 1-5 speed, WASD/wheel camera, F5/F9 save/load"})
en.update(CMD_EN)
en.update(HUD_EN)
en.update(ARMY_EN)
en.update(PEACE_EN)
en.update(NOTEBOOK_EN)
en.update(CYCLE_EN)
en.update(INTRO_EN)
import re as _re
assert set(en) == set(ru), "en/ru key mismatch: " + str(sorted(set(en) ^ set(ru)))
assert not [k for k, v in en.items() if _re.search("[Ѐ-ӿ]", v)], "Cyrillic in en (English must be written first)"
w("localization/en.json", keep_world_names("en", en))
print("ok")
