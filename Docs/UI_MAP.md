# UI map: where every function lives

HoI4-style HUD shell, drawn in the own style of `Docs/UI_STYLE.md` (colours, fonts, components: `Game/UI/UiStyle.cs`; IMGUI prototype, `Assets/_Project/Scripts/Game/UI/GameHud*.cs`). Everything draws on a virtual canvas 900 units high (1600 wide at 16:9) that scales with the window, so layout and fonts scale together. Checked at 1280x720, 1600x900 and 1920x1080.

"Clicks" = UI clicks counted from the map with no panel open. Clicking on the map to select a tile or divisions is map interaction and is not counted. Every function below is reachable in 3 clicks or fewer.

## Intro (before the menu)

Black screen; the globe of «Земля» comes down to the centre (2.5 s) while it turns (one turn in 24 s); after 3 s "Click the globe" (RU «Нажмите на глобус», display face Caveat, paper on black) fades in centred under it and breathes slowly (opacity 100 % .. 40 %, 3.2 s), and fades out on the click. Any key or click during the descent: the globe is at rest at once. A click ON the globe: it stops and crumples into a ball of paper (0.5 s), the ball is pulled open and uncrumples into the flat map (1.2 s, creases fading) that lands exactly on the map, the map's layers come in under it (0.3 s), and the map menu takes over; with Map animations off a click is a short cross-fade (0.35 s). Settings > Skip intro (off by default) opens straight on the menu. Code: `Game/Bootstrap/IntroController.cs` (sound hooks `IntroController.Sound`: "crumple" at the click, "uncrumple" when the ball opens; shader `Resources/Shaders/NotebookGlobe.shader`), `Game/Map/GlobeView.cs`, `GameHud.Intro.cs`. Autotests skip it unless the script says `"intro": true` (`intro.json`).

## Map menu (the main menu)

The flat political map is the menu (`GameHud.MapMenu.cs`). Six actions live on regions of the map; at rest each menu region has a dashed ink outline and an ink icon with its label under it (Cycles = hourglass, Sandbox = compass, Load = bookmark, Settings = gear, Help = question mark, Quit = door; `GameHud.MenuIcons.cs`); hover = a solid ink outline 1 px thicker than a country border, the icon grows to 110 % with bolder ink; a click (on the region, its icon or its label) plays the icon's micro animation (0.4 s), then the action's panel slides down from the top of the screen (350 ms, ease-out) to its place beside the region; Esc or a click outside slides it back up (250 ms) and the icon returns. The camera follows the mouse a little (at most 2 % of the screen, smoothed; off with Map animations off). The logo (variant from `StreamingAssets/Data/ui/logo.json`, see UI_STYLE section 10) writes itself into the top-left corner when the menu first shows (1 s); the plate under it holds the subtitle and the hint. Over a game in progress the plate has "Back to the game" (Esc does the same once no panel is open).

| Action | Regions (landmass) | Panel |
|---|---|---|
| Cycles | lab_01, lab_30, lab_10 (Labbsia, the south-west continent) | text, "Choose a country": a new game in Cycles mode (`GameState.GameMode` = "cycles", saved with the game): at tension 100 the Great Coming ends the cycle (see "The end of a cycle") |
| Sandbox | opa_05, opa_07 (the south-east continent) | text, "Choose a country": a new game, mode "sandbox" |
| Load | fes_01, fes_07 (the western island) | loads the quick save (disabled with a note when there is none) |
| Settings | tar_29, tar_46, tar_04, tar_20 (the southern tip of Tarkia by the strait; chosen by Daniil) | language, map animations, skip intro, last cycle's borders, frame rate |
| Help | soi_01, soi_11 (the north-western islands) | controls and keys |
| Quit | kon_05, kon_01 (the eastern island) | "Leave Clean State?" + Quit |

**File format** (`Assets/StreamingAssets/Data/ui/menu_regions.json`, edit freely, no code): `{"version": 1, "regions": {"<region id>": "<action>", ...}}`, actions `cycles | sandbox | load | settings | help | quit`; several regions may share an action (they light up together, the label stands on the action's tile nearest to the centre of its tiles). Unknown region ids and actions are skipped with a warning; when an action ends up with no region (or the file is missing or broken) the game shows the old button menu instead. Keep the regions away from the top-left paper margin (the title plate) and pick landmasses far apart, so the unfolded panels do not cover each other's regions.

## The end of a cycle (week 2: Cycles mode only)

When world tension reaches 100 in a Cycles game the clock stops by itself and the cycle pages take the screen (`GameRoot.Phase.CycleEnd`, `Game/UI/GameHud.Cycle.cs`); nothing else of the HUD is drawn and the map takes no input. No clicks are needed to get there; from the summary every step is 1 click.

| Step | What is on screen | Click |
|---|---|---|
| The Great Coming | a blank sheet of squared paper sweeps over the whole map from the left (2 s, ease-out; instant with Map animations off), caption "The Great Coming" at the top | - |
| Cycle summary | a notebook page: cycle number, dates and years, your country (regions start -> end, wars won / lost / drawn, peace deals, play style), the biggest event (the largest tension cause), the world (top 3 by regions, scars left, the winner's penalty) | "Choose your Legacy" |
| Legacy cards | three cards (style, name, + in green ink, - in red ink, "Take"); below, the cards you hold (n of 3) with a tooltip each | "Take" on a card |
| Legacy full (4th card) | a smaller page over the cards: your three cards, each with "Give up"; "Back" returns to the three cards | "Give up" on one |
| Page turn | the world of 1345 is rebuilt; the blank page turns away to the right with an ink page edge (0.6 s), the camera goes to your capital, the log says "Cycle N begins" | - |

A save made while the cards wait loads straight onto the summary page. In the new cycle: last cycle's borders are dashed grey pencil lines in Political mode (Settings > Last cycle's borders hides them); scars are faint pencil hatching on single tiles ("\" battlefield, horizontal old frontier) with a one-line tooltip on hover (Political mode, no division on the tile); the tension tooltip names the cycle. Autotest: `cycle_end.json` (ops `start_game{mode:"cycles"}`, `command DevForceTension`, `ui cycle_continue / cycle_pick / cycle_replace / cycle_back / legacy_fill`, asserts `cycle_stage`, `cycle_number`, `legacy_count`).

## Screen layout

```
+------+--------------------------------------------------------------+----------------------+
| FLAG | Money | Pol.power | Stability | Manpower | Prod. | Food | Sci.  | Fronts  date  II 1 2 3 4 5 |
+------+--------------------------------------------------------------+----------------------+
| Government   >  | (slide-out panel: one at a time)                    | selected tile/region |
| Research     >  |                                                      | (build, recruit,     |
| Diplomacy    >  |                                                      |  supply point, links,|
| Construction &  |                                                      |  units)              |
|  Economy     >  |                                                      |                      |
| Army         >  |                                                      |                      |
| event log       |                                                      | map modes            |
+-----------------+------------------------------------------------------+----------------------+
```

* **Flag** (top-left): the `flag_frame` icon with the country colour in its window and the country code on a dark band (placeholder until flag art exists). Click = Government panel.
* **World tension** (a slim plate under the right end of the top bar, above the region panel): caption, a bar with marks at 25 / 50 / 75 / 100, the number; hover = "Why it changed" with the last 10 causes (date, amount, what). Crossing a mark writes a log line and the mark draws a short ink tick. The marks have no effect yet.
* **Hotbar** (a 24 px icon on every chip): money and net income per day; political power and per day; stability in percent with a trend arrow (computed by the HUD from the last days); manpower pool and change per day; military production per day; food balance; science per day. Only values that exist in Core. Every chip has a tooltip with the exact numbers.
* **Top-right**: Fronts button (summary), an analog ink clock (hour hand 2 turns and minute hand 24 turns per game day, smooth; still while paused; tooltip: date, speed, "Paused"), date, pause, speed 1-5. There is no era label any more. Hotbar chips are as wide as their caption and value need; the rest of the room is shared out.
* **Side buttons**: Government, Research, Diplomacy, Construction & Economy, Army. One panel is open at a time, a click on the open button closes it, Esc closes it, the X in the corner closes it.
* **Bottom centre**: "Form army" button for a box selection and the compact army panel for the selected army (name, general slot with rank and command limit, divisions, strength and organization bars, Create front, Hold, Attack and **Orders**, which opens the army window). Above it the **army window** (Front, Train and reinforce, Plans and orders, General, Divisions; sections fold; X or Esc closes it; the mouse wheel scrolls it). No composition or supply detail in the panel.
* **Top centre, under the hotbar**: the **strip of armies** (one card per army: general portrait placeholder with level, name, divisions, organization bar; click selects and opens the window, double click also moves the camera). Hidden while a slide-out panel or the border picking is open.
* **Left rail above the log**: the toast, and above it the **start hint chip** (only when under 30 % of your border tiles have supply; a Build supply point button and a close button; a warning badge on the Fronts button).
* **Map** (notebook look, `Docs/UI_STYLE.md` section 10): cream squared paper, flat country fills in the notebook palette, black ink borders, the ocean with pencil strokes; an occupied tile is cross-hatched in the occupier's colour. The selection rectangle, division counters with experience pips (1 per 20 of 100) and trench bars (1-3), the supply overlay (V), a small counter with the division count above every army of yours (click = select), and for the selected army a ring with corner marks on each division and one plaque (name, divisions, general chip `L<level>·<limit>`, organization bar). Borders: country borders are a black line of constant width at every zoom; region borders are light grey and fade in when zoomed in (always in the Regions mode).
* **Right**: the selected tile / region, a slim header by default (name, owner, population, production, money); "Details" opens it: sections Region, Supply point, Build, Recruit, Links, Units, each foldable.
* **Toast** (game messages, with an icon): left rail directly above the event log. **Bottom-left**: event log, last 3 lines, history on hover, click pins it. **Bottom-right**: map modes (icon + label).

## What a "stretch" of a border is

A **stretch** is what you see as one unbroken line along which your land touches ONE neighbour. It ends where the border reaches the sea, where a different neighbour begins, or where there is a gap (a piece of your border that does not touch that neighbour, for example where your land bends away from it). Two separate pieces of border with the same neighbour are two stretches. The line is drawn along the real tile boundaries, never through tile centres.

* **Pick a stretch:** Create front (button, or key F) with an army selected, then move the mouse over any border of your country with a neighbour. The whole stretch under the mouse lights up as a thick cream band with a soft glow, and the text at the mouse says which neighbour, how many tiles, whether the tiles have supply. A tile next to the line counts as the line.
* **Supply on the line:** the part of the lit stretch (and of every front line) whose tiles have supply is drawn normally; the tiles WITHOUT supply are a dashed orange band, and the tag on the line says "N of M supplied" ("NO SUPPLY" when none has it). Divisions are spread at equal intervals over the WHOLE line, supplied or not (each place snaps to a supplied, then an important tile within a third of the spacing).
* **One-click supply point:** when the pointed border has tiles without supply, the banner at the top grows a line "N of M tiles supplied" and a button "Build supply point for this front" ($ and days on it; the tooltip says in which region it will be built and how many tiles it will supply). The same row ("N of M tiles supplied" + "Build supply point $120") appears in the army panel under "Front: ..." for the army's front with the most unsupplied tiles. Nothing is built until you press it; a press that cannot work (no money, region limit, no tile near) says why in a toast.
* **Click** gives the whole lit stretch to the selected army: a front against that neighbour is made if there is none (a standing front in peace), the stretch becomes one direction on Hold, and the divisions of the army spread along it. A plain drag is just a click (the whole stretch). **Shift + drag along the border** gives only the part between the two points. Right click or Esc leaves the mode.
* In peace the front is a standing front: only Hold, nothing ever enters foreign land. Divisions hold only tiles that have supply; a stretch without supply says so in the toast and the army waits (build a supply point near it).
* Refused clicks say why: that country is not a neighbour, not your border with that country (the interior, the coast, an own-only border), the two ends are on different stretches, the army is empty.

## Function table

| Function | Where it lives | Clicks |
|---|---|---|
| Pause / resume | top-right "II" (Space) | 1 |
| Time of day, date and speed at a glance | top-right clock (hover: date, speed, Paused) | 0 |
| World tension and why it changed | plate under the top bar, right (hover) | 0 |
| Game speed 1-5 (1.1 / 0.6 / 0.3 / 0.144 / 0.072 s per game day) | top-right buttons (keys 1-5, +/-) | 1 |
| Money, political power, stability, manpower, production, food, science | hotbar (hover for details) | 0 |
| Government overview: ideology, stability, development, national spirits | flag, or Government > Overview | 1 |
| National focus (political tasks) | Government > National focus | 2 |
| Laws | Government > Laws | 2 (3 to change a law) |
| Decisions | Government > Overview (placeholder: not implemented) | 1 |
| Research | Research (placeholder + a temporary prototype list) | 1 (2 to start a tech) |
| Relations with a country, relation value | Diplomacy > Relations | 1 |
| Declare war / make peace | Diplomacy > Relations > button on the country's row | 2 |
| Improve relations / ally | Diplomacy > Relations > button on the row | 2 |
| List of wars with, for every side, the war score and the tiles it holds of the other side | Diplomacy > Wars | 2 |
| Peace deal: pick enemy regions (price, share of the region you hold, development, population), the total price against your war score, Accept (regions change owner, the war ends for everybody) | Diplomacy > Wars > "Peace" on the war row; then "+" on regions and "Accept deal" on the deal screen | 3 to open the screen |
| White peace for the whole war (each enemy answers for itself) | Diplomacy > Wars > "Peace" > "Offer white peace" | 3 |
| Leave the deal screen | "Back" on the screen, or Esc (a second Esc closes the panel) | 0-1 |
| Alliance blocs | Diplomacy > Alliances | 2 |
| Construction queue, recruit queue | Construction & Economy > Queue | 1 |
| Supply points list | Construction & Economy > Queue | 1 |
| Build a supply point | click a tile of yours, then "Build supply point" (right panel) | 1 |
| Open the full region panel / fold a section | right header "Details", then the section header | 1 |
| Build a building in a region | click the region, "Details", then the building (right panel) | 2 |
| Region list with development, develop a region | Construction & Economy > Regions > "+ Develop" | 3 |
| Show a region on the map | Construction & Economy > Regions > "Show" | 3 |
| Recruit a division | click a tile of yours, "Details", then a template (right panel) | 2 |
| Division template editor | Army > Divisions & Templates | 1 |
| Doctrines | Army > Doctrines (disabled tab, tooltip "Planned") | n/a |
| Box select divisions (Shift adds) | map: drag a rectangle (a plain click still selects a tile) | 0 |
| Form army from the selection (name with a default) | bottom centre "Form army (n)" > Create | 2 |
| Army panel: name, general, divisions, average strength and organization | bottom centre, shown while the divisions of one army are selected (or Army > Armies > Select) | 0 |
| Create front for the army: hover any border of yours, the stretch lights up, click (Shift + drag along it for a part) | army panel > Create front (or key F) > click the lit border on the map (right click / Esc cancels) | 2 |
| Standing front against a neighbour without an army | Army > Armies > Front orders > "+ country" | 2 |
| Remove a standing front | Army > Armies > the front > "Remove standing front" | 3 |
| Auto-cover borders (idle divisions fill the fronts on Hold; off for the player by default). Switching it on makes a standing front against every neighbour, shows the toast "Auto-cover on: idle divisions will hold your borders" and lights every border for 2 seconds | army panel > "Auto-cover borders", or Army > Armies (top) | 1 |
| What the army holds ("Front: LAT border, 14 tiles, 4 divisions", one entry per neighbour) | army panel, bottom line | 0 |
| Hold / Attack for the army (Attack is disabled in peace, the tooltip says why); per front stretch: army window > Plans and orders | army panel > Hold or Attack | 1 |
| Select an army: click its counter on the map, or its card in the strip (double click: camera goes there); its window opens | map counter / top strip | 1 |
| The army window: front, train and reinforce, plans and orders, general, divisions (disband one division: two clicks), Disband the whole army | army panel > Orders (or select the army from a counter / the strip) | 1-2 |
| General limit: an army with a general keeps at most 12 / 18 / 24 divisions (major general / lieutenant general / general); the surplus moves to the Reserve army (toast "N divisions moved to Reserve"); the general chip and the General section say the limit | army window > General | 2 |
| Start hint: the chip with "Only N of M border tiles have supply" and a Build supply point button | left rail above the log (new game only) | 0-1 |
| Assign / change / remove the general (level, traits, bonuses visible first) | army panel > Assign general > click a commander | 2 |
| Train / stop training, change training length | army panel > Train 30 days (days button cycles 10/30/60) | 1 |
| Reinforcement priority for the army | army panel > Reinforce | 1 |
| Withdraw the army to supplied land (enabled only when a division needs it) | army panel > Retreat | 1 |
| Disband the army (peace only, confirm step, no refund) | army panel > Disband > Disband in the card | 2 |
| What the treasury leak does (above N months of income the surplus loses X per day, with today's numbers) | hotbar > Treasury (hover) | 0 |
| What a food shortage does (people per day, no effect on stability) | hotbar > Food (hover) | 0 |
| Event history | hover the log (click pins it open) | 0-1 |
| Supply overlay: ranges, hatching, warning triangles, supply route (sage = supplied, brick + hatch = ours without supply, paper grey = not ours) | bottom-right "Supply" map mode or key V | 1 |
| Warning that a move order goes to a tile without supply (toast "No supply there: organization drops 3 a day", log line, amber outline + triangle on the tile for 8 s; the order is not blocked) | right click on a tile with units selected | 1 |
| Experience pips, trench bars, numbers | on every division counter; hover the divisions for the exact numbers | 0 |
| Front lines: Hold = solid blue; Attack = solid red + one arrow to the enemy; standing (peace) front = dashed blue. Full lines for the selected army or while the Fronts panel is open, otherwise a thin faint line. Every full line has a tag on its own side (HOLD / ATTACK / PEACE, number of divisions, the army name when it is selected); hover a line or its tag for the tooltip that explains the stance | on the map | 0 |
| Legend of the front lines (solid / solid with an arrow / dashed, the tag) | Fronts (top) | 1 |
| Army groups, form an army from selected divisions | Army > Armies > name > "+ New group" (selected divisions move in at once) | 3 |
| Assign / change / remove a commander | Army > Armies > click a commander (free ones are listed under a group without one) | 3 |
| Commander roster (level, traits, XP in the tooltip) | Army > Armies | 2 |
| Train selected divisions, cancel training | Army > Armies > "Train" / "Cancel training" | 3 |
| Reinforcement priority for selected divisions | Army > Armies > "Reinforcement priority" | 3 |
| Withdraw selected divisions to supplied land (retreat mode; enabled only when a division is low on organization, cut off or stuck in a closed big-city region) | select divisions on the map > Army > Armies > "Retreat" | 3 |
| Orders for fronts: auto directions, hold/attack, main operation, pin divisions | Army > Armies > "Orders for fronts" | 3 |
| Front summary: losses, supply shortage, enemies, air/fleet (n/a); standing fronts are marked "peace" | Fronts (top) | 1 |
| Map modes (political, terrain, regions, supply, resources) | bottom-right | 1 |
| Select tile / divisions, move order | map: left click, drag a box, right click | 0 |
| Close the open panel | Esc, the X, or the same side button | 0-1 |
| Save / load | F5 / F9 (main menu: Load) | 0 |
| Language, settings, help | Esc (no panel open) > map menu > the Settings / Help region | 2 |
| Map animations on / off (ink strokes, front lines drawing themselves, the mode-switch erase, the moving ocean) | Esc > map menu > Settings region > Map animations | 3 |
| Skip the intro | Esc > map menu > Settings region > Skip intro | 3 |
| Last cycle's borders on / off (dashed grey ghost lines, Political mode) | Esc > map menu > Settings region > Last cycle's borders | 3 |
| Frame rate (Monitor = vSync, as many fps as the monitor shows; or a cap 120 / 60 / 30) | Esc > map menu > Settings region > Frame rate | 3 |

## Hotkeys

G Government, R Research, P Diplomacy, E Construction & Economy, M Army, T Fronts, F Create front for the selected army (border picking), V supply overlay, Space pause, 1-5 speed, Esc closes the panel (while picking a border: leaves the mode first; then the army window; then clears the selection, then opens the menu), F5 / F9 save / load, WASD / arrows / wheel camera. Hotkeys are off while a text field has the keyboard (template name, army group name).

## Things shown as "n/a" or "not implemented yet" on purpose

* Fronts summary: air support and fleet support need (no air force or fleet in Core). The "Losses" column is the strength missing in the divisions on the front (current damage); casualties over time are not counted.
* Government: Decisions (no such mechanic yet).
* Research: no technology tree yet. The panel says so and keeps the old prototype list below it, marked as temporary.
* Army: Doctrines (disabled tab).
* Supply overlay outlines the range of each source (capital and finished supply points) computed in the view with the same rule as the simulation; it is for drawing only. The list of divisions "out of supply" uses the simulation flag.
* Front: one army per front. A standing front exists in peace and becomes the war front when war starts (stance Hold); in peace only Hold is possible, auto-cover never attacks and never enters foreign land. (the existing army-group mechanic: a front belongs to one group).
* Template editor: the preview shows the change against the saved template; no jargon without a tooltip.

## Code map

`UiStyle.cs` colours, fonts, styles and drawing helpers (buttons, panels, chips, tooltips, toast); `GameHud.cs` frame, hotkeys, autotest entry (`OpenPanel`, `SetHover`); `GameHud.Widgets.cs` styles, tooltips, tabs, flag; `GameHud.TopBar.cs` flag, hotbar, speed, side buttons; `GameHud.ArmyBar.cs` bottom-centre form-army button and the compact army panel (every button calls a public method the autotest also calls); `GameHud.ArmyUi.cs` army counters, ring and plaque on the map, the strip of armies and the army window (`SelectArmyUi`, `ArmyCardClick`, `ToggleArmyWindow`, `ArmySectionToggle`); `GameHud.StartHint.cs` the start hint chip and the Fronts badge; `GameHud.BorderPick.cs` the border picking mode (StartFrontPick, HoverBorder, ClickBorder, CancelBorderPick), banner, text at the mouse, auto-cover toast and flash; `GameHud.FrontTags.cs` tags and tooltips on the front lines, legend; `Map/FrontLayer.cs` the lines, the band (SetPreview, Flash) and the tag anchors; Core: `Sim/BorderStretch.cs` (stretches and `CreateFrontOnStretchCommand`); `GameHud.MapOverlay.cs` division tooltips, supply labels and legend; `GameHud.Government.cs`; `GameHud.Panels.cs` Research, Diplomacy, Economy; `GameHud.Deal.cs` Diplomacy > Wars: war rows with scores and the peace deal screen (every button calls a public method the autotest also calls: OpenDeal, DealToggle, DealAccept, DealWhitePeace, CloseDeal); `GameHud.Army.cs` templates, armies, commanders, front orders; `GameHud.Fronts.cs` summary; `GameHud.Selection.cs` right panel; `GameHud.Menu.cs` main menu and country pick; `Map/TileMapView.Notebook.cs` paper, ocean, hatching, ink strokes and the mode-switch erase (shaders in `Assets/_Project/Resources/Shaders/Notebook*.shader`); `Map/NotebookPalette.cs` the harmonised country palette (`Tools/ui/notebook_palette.py` -> `StreamingAssets/Data/ui/notebook_palette.json`); `GameHud.Cycle.cs` the cycle pages (summary, legacy cards, replacement dialog; `CycleContinue`, `CyclePick`, `CycleReplace`, `CycleBack`); `Map/TileMapView.Cycle.cs` the erase / page-turn sheet (`SetCover`), ghost borders, scar hatching; `Map/AnimClock.cs` the clock of every view animation (frozen and stepped by the autotest op `anim_clock`) and the view settings.
