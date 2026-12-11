# UI style: tokens, type, components, density

One style for the whole HUD. The code is `Assets/_Project/Scripts/Game/UI/UiStyle.cs` (colours, fonts, GUIStyles built once, drawing helpers). **No panel file may contain a colour or a font size literal**: take it from `UiStyle`. The look comes from the user's artifact "The Hague Calling" (night bottle-green ground, paper-cream text, mono face for numbers); the structure borrows from Linear (hairline-bordered panels, dense clear type), Spotify (pill buttons, small uppercase labels), Wired (strict grid, hierarchy) and Stripe (one soft layered shadow). It is still IMGUI.

Status: the **look** (sections 1-5), the **icons** (section 9) and the **density rules** (section 6) are in the game. Session 20 wired the icon set and enforced the density rules; what is still open is listed at the end of section 6.

Proof screenshots: `Docs/ui/style_sample_1280.png`, `Docs/ui/style_sample_1920.png` (autotest `style_sample`); icons: `Docs/ui/icons_draft_*.png`, `Docs/ui/icons_revision.png` (before / after of the corrected icons).

## 1. Colour tokens

| Token | Hex | Used for |
|---|---|---|
| `Ink` | `#0B231A` | tooltip and text-field ground, bar track, text on cream |
| `Panel` | `#12342A` | panel fill (drawn at 97 % opacity) |
| `Raised` | `#1A4539` | chips, toast |
| `Line` | `#24503F` | 1 px hairline of panels, row separators |
| `LineStrong` | `#3A7560` | outline of buttons, chips on hover, tooltip border |
| `Paper` | `#F1ECD8` | text, **and the interactive accent** (hover underline, active outline, bar fill, selection rectangle) |
| `Muted` | `#ADC5B7` | secondary text, tab off, disabled button text, hover outline |
| `Good` | `#78DDA8` | positive numbers, "peace", "supplied" (text only) |
| `Bad` | `#FFA597` | negative numbers, "war", "out of supply" (text only) |
| `Warn` | `#F4C400` | attention: pending, caution, big city, main operation (text only) |
| `Danger` | `#C2453A` | fill of a bar that is low (strength / organization under 30 %); never text (2.7:1) |
| `Yellow` `#F4C400`, `Green` `#35B074`, `Sea` `#0E2E2C` | | brand colours of the artifact. `Yellow` appears only as the `Warn` text tint; `Green` and `Sea` are defined and not used on screen |

Derived fills (opaque colour over `Panel`): normal button `Panel + 5 % Paper`, hover `+ 9 %`, active `+ 11 %`, active hovered `+ 15 %`, pressed `Ink` at 55 %.

### Colour collision (hard check 1)

The map paints countries in these colours: LAB `#7f9a3d` (olive green), LIT `#8a63c4`, FOR `#e2b23c` (yellow), VAL `#3f8f5c` (green), TNR `#b5383a` (red), VER `#5c4a91`, TUG `#c97a3c`, HOT `#5fb0dc`, FES `#e8dd6a` (pale yellow), GRE `#2f8f8a`, SOI `#a1559e`, TAR `#3e6fb0`, LAT `#7a2f3a`, IST `#e08f5a`, TOM `#8c8c8c` (grey), SAN `#d1603a`, SAA `#b8a12a`, OPA `#c25a7c`, KON `#8a6a4a`.

Distance in CIELAB (dE76; under 25 is "can be mistaken for"):

| HUD colour | nearest countries (dE) | verdict |
|---|---|---|
| **Paper `#F1ECD8` (the accent)** | TOM 37, FES 48 | **safe** |
| Yellow `#F4C400` | FOR 20, SAA 27, FES 30 | collides |
| Green `#35B074` | VAL 15, LAB 34, GRE 34 | collides |
| Danger `#C2453A` | TNR 7, SAN 14 | collides |

**Decision.** The artifact's yellow and green cannot be the interactive accent: they sit on top of FOR/FES/SAA and VAL/LAB, so a hovered yellow button or a green selection rectangle would read as a country. The interactive accent is therefore the neutral **Paper cream** (a state is shown by cream outline + underline + weight, never by hue). Yellow, green and red survive only as *text tints* (`Warn`, `Good`, `Bad`: glyph-sized, on opaque panel ground, always with a second channel: a sign `+`/`-`, a word `war`/`ally`, an arrow) and as the 8 px "low" bar fill. They are never areas, never on the map. The selection rectangle on the map was yellow and is now cream. The map's own overlay symbols (supply sources, front lines) are not HUD chrome and were left as they are.

How it looks on the screenshots: panels, chips and buttons are dark green with cream outlines; the only saturated colours on screen are country colours, flags in the hotbar corner and tiny text tints. Text tints are within dE 22-28 of a country (Muted vs TOM, Bad vs IST, Warn vs FOR): this is acceptable only because they are text on a panel, and rule 2 forbids using them as fills.

## 2. Typography

| Role | Face | Where |
|---|---|---|
| Headings, labels, buttons | **Bricolage Grotesque** 12pt optical size (Medium body, SemiBold headings and active states) | `title`, `h2`, `label`, `small`, buttons, tabs |
| Numbers and tags | **IBM Plex Mono** (Medium, SemiBold) | hotbar values and captions, date, percentages, level badge |
| Russian | **IBM Plex Sans** replaces Bricolage when the language is `ru` | Bricolage has **no Cyrillic** (0 of 66 letters; checked in the font's cmap); Plex Sans is the same IBM family as the mono face and covers it |

Fonts and licences (SIL OFL 1.1) are in `Assets/_Project/Fonts/Resources/` (loaded with `Resources.Load`), summary in `Docs/THIRD_PARTY.md`. Neither face contains the geometric symbols used in some captions (`▶ ▲ ▼ ► ● ○ ★`): Unity falls back to an OS font for those (visible and correct on Windows). In English mode the author's country names are Cyrillic and use the same OS fallback.

Type scale on the 900-unit canvas (`UiStyle`): **Caption 13**, Small 14, Body 16, Lead 18, Title 22, Display 26. **Nothing is smaller than 13.** Button captions are 15; a caption that does not fit its button shrinks one size at a time down to 13 instead of being cut off. Long single-line text is cut with an ellipsis and carries the full text as a tooltip.

Hierarchy rule: **key numbers are bold (SemiBold mono / `<b>`) or Paper cream; secondary text is `Muted`.** Small labels are uppercase mono (`UiStyle.Caps`). IMGUI cannot track letters out (letter-spacing), so the mono face carries that look.

## 3. Geometry

Spacing scale **4 / 8 / 12 / 16**. Corner radius: panel 8, chip / tooltip / field 6, pill = half the height (max 20, menu buttons 28). Hairline 1 px (`Line`). Underline 2 px. **One shadow style**: three stacked soft layers, 3 px lower than the element (`UiStyle.Shadow`); panels, tooltips and toasts have it, nothing else does. No gradients (IMGUI cannot do them cheaply; the layered shadow is the only depth).

## 4. Components

**Panel.** `Panel` fill, 1 px `Line`, radius 8, shadow. `Area()` draws it. The hotbar panel runs past the screen edge so only its lower corners are rounded.

**Button** (pill; `UiStyle.Button` / `LayoutButton`, via `Btn()` / `LBtn()` in the HUD):

| State | Fill | Outline | Text | Underline |
|---|---|---|---|---|
| normal | Panel + 5 % Paper | `LineStrong` | Paper | none |
| hover | + 9 % | `Muted` | Paper | **2 px Paper** |
| pressed | `Ink` 55 % | `Muted` | Paper | 2 px |
| disabled | none | `Line` | `Muted`, no reaction to the mouse | none |
| active (on / selected) | + 11 % (15 % hovered) | **Paper** | Paper, SemiBold | **2 px Paper, always** |

The underline is inset from the rounded ends. Disabled controls keep a tooltip that says why (`Tip`).

**Tab.** No fill, no outline. Off: `Muted` text, Paper + underline on hover. Active: Paper SemiBold + permanent underline.

**Chip** (hotbar). `Raised` plate, 1 px `Line`; a 24 px icon at the left, then the caption (13 px uppercase mono `Muted`) and the value (17 px SemiBold mono Paper) with the rate (13 px `Good` / `Bad`). Width = the larger of a minimum and the caption (the Russian captions are longer), so no caption is cut. Hover: `LineStrong` outline and the underline; every chip has a tooltip.

**Tooltip.** `Ink` plate, `LineStrong` outline, radius 6, shadow, Paper text 14 px, padding 12/8, at most 380 px wide. Placement (`PlaceTooltip`): never on the control it describes; among the spots below / above / right / left of the control (and beside the whole panel for a control inside a panel) the one that covers the least area of any other HUD block (panels, side buttons, log, front-line labels) wins, so a tip does not leave half a row of text visible; then the one nearest the mouse.

**Progress bar.** Pill track (`Ink`, `Line` hairline), Paper fill; under 30 % the fill is `Danger`. The percentage is written next to the bar in mono, never on the fill.

**List row.** Hairline separator above a section (`Section()`), rows are labels plus buttons on one line; secondary columns `Muted`; a row that is a button follows the button spec. A country name in a fixed column (`NameLabel`) shrinks from 16 px to the 13 px floor and then takes two lines: "Объединённые Провинции Акландии" fits the 300 px column. A button caption that is too long even at 13 px is cut with an ellipsis (plain text only) and keeps its tooltip.

**Section header** (right region panel): a tab-like row, `▼`/`►`, an icon, the title; click folds the section, state is kept per section.

**Button with an icon.** `Btn(rect, text, style, "icon")`: a 22 px icon box at the left end (24 px on the side buttons), the caption in the rest; a disabled button dims its icon to 45 %.

**Toast.** `Raised` plate, `LineStrong` outline, shadow, 2 px Paper underline, an optional 24 px icon at the left (`warning` for refused orders, `alliance` when an alliance is made). In the game it stands in the free left rail directly above the event log (whatever height the log has; slide-out panels start to the right of the side buttons, so it never covers a panel title); on menus it stays top centre. Lasts 3 s.

**Text field.** `Ink` plate, 1 px `LineStrong` outline (Paper when focused), Paper text. **Scrollbar.** 10 px, `Ink` track, `LineStrong` rounded thumb (`Muted` on hover).

## 4b. Army components (session 22)

**Army counter** (map): a 40 x 20 pill, `Panel` fill, `LineStrong` ring, the division icon and the count in mono; the army name and count in a tooltip. **Selected army**: on every division a 2 px `Paper` ring with soft glow and corner marks that stick out (shape, not hue), and ONE **plaque** above the group (200 x 54, `Panel`, `Paper` ring): name (bold), division icon and count, a general chip (portrait icon, `L<level>·<limit>`; an empty chip shows an em dash), an organization bar with the percentage beside it (under 30 % the fill is `Danger`). Counters and the plaque are not drawn under the army window, the army panel or the strip.

**Army strip card** (176 x 48): `Raised` plate, `Line` ring (`Muted` on hover); selected = `Paper` ring, a faint `Paper` fill and the 2 px underline; a 30 px `Ink` portrait box with the general icon (dimmed when empty) and a level badge; name (bold, ellipsis), division count, organization bar.

**Army window** (opens above the army panel, same width): title row (name, X), then foldable sections with the section-header button of the region panel (`▼` / `►`, an icon each); rows follow the button spec; the content scrolls with the mouse wheel inside a clipped group, tooltips are offset by the scroll; two clicks for a destructive per-division action ("Disband" then "Sure?").

**Start hint chip**: `Panel` card in the left rail above the toast, warning icon, text, a one-click `Btn` with the supply point icon, a 24 px close button.

**No default-skin plate anywhere (item 3):** styles are built from an empty `GUIStyle` and only the layout numbers (margin) of the default skin are copied; copying `GUI.skin.button` keeps its grey plate in a second texture slot that is used on high-DPI screens. The icon is drawn after the caption.

**Map lines:** country border = `#000000`, 2.6 screen px at every zoom; region border = `#CDCDCD`, at least 1.5 screen px, alpha from the camera size (0 beyond 48, 1 inside 26; Regions mode 1); coast `#6996BE`. The captured supply hub is a triangle (own hub: square, city: diamond).

## 5. Rules

1. **Underline rule.** Active and hovered interactive elements get a 2 px Paper underline. Nothing else is underlined.
2. **Colour rule.** Interactive state = cream outline + underline + weight. Yellow / green / red are text tints only (plus the low-bar `Danger` fill); every colour-coded fact also has a sign, word or arrow.
3. **Emphasis rule.** Key numbers bold or Paper; secondary text `Muted`; nothing else changes colour.
4. **Size rule.** 13 px is the floor (checked on the 900-unit canvas, i.e. 10.4 screen px at 1280x720 and 15.6 at 1920x1080); contrast of text against its own ground is at least 4.5:1.

## 6. Density rules (hard check 3)

At most **one slide-out panel, one bottom panel, the slim right header and the hotbar** are open at once. All of this is enforced in the game (session 20).

* **One slide-out panel** (Government / Research / Diplomacy / Economy / Army / Fronts): opening another closes the first (one `panel` field). Starting a Disband also closes it, so the question stands on the bare map.
* **One bottom panel:** the army panel *or* the "Form army" button *or* the army-general list. The Disband confirm is a small card above the army panel and goes away with Esc, Cancel or another selection.
* **The right region / tile panel is a slim header by default:** icon, region name, a button "Details", a line "terrain · resource · owner", and three key numbers with icons (population, production, money). "Details" opens the full panel; inside it every section (Region, Supply point, Build, Recruit, Links, Units) folds on its own (header row with `▼`/`►`, state kept; Links starts folded). It stays as the player left it when another tile is clicked.
* **The event log shows its last 3 lines** (84 px box, 400 px wide) and **opens to the history when hovered** (as tall as its lines need, at most 300 px, scrollable); a click pins it open, a second click releases it. Every line has the icon of its kind (war, peace, supply point, retreat, warning, build, research ...) and is cut with an ellipsis with its full text as a tooltip. **Events of commands issued while the clock is paused are logged at once** (`GameRoot.Issue` consumes the events the command left behind; the next tick would clear them unseen): a peace deal or a war declaration made on pause is in the log.
* **Secondary information lives in tooltips.** Anything that is not needed to take the next decision (cost details, formulas, why a button is disabled, the long training / reinforcement lines) goes to a tooltip, with the first line of the row cut by an ellipsis.
* **Tooltips** never cover the control they describe and cover as little as possible of the rest of the HUD (section 4, Tooltip); they are drawn last, above everything. **The toast** stands in the left rail above the log and never on a panel header or on the log itself.
* **Long names** fit their row (section 4, List row); no label is clipped mid-letter.
* **Still open:** the map tokens of divisions (`UnitLayer`) are sprites and keep their own look (frame + category mark); the Fronts summary and the template editor are dense by nature and were not reworked; tooltips of controls inside a long panel are placed beside the panel, which can be far from a small control.

## 7. Readability numbers (hard check 2)

WCAG contrast ratios, computed from the hex values (relative luminance, `(L1+0.05)/(L2+0.05)`):

| ground | Paper | Muted | Good | Bad | Warn |
|---|---|---|---|---|---|
| Ink `#0B231A` (tooltip, field) | 13.97 | 8.25 | 9.46 | 8.08 | 10.04 |
| Panel `#12342A` | 11.44 | 6.76 | 7.74 | 6.61 | 8.22 |
| Raised `#1A4539` (chip, toast) | 9.07 | 5.36 | 6.14 | 5.25 | 6.52 |
| button normal `#1d3d33` | 10.03 | 6.48 | 7.19 | 6.27 | 7.21 |
| button hover `#26453a` | 8.89 | 5.74 | 6.37 | 5.56 | 6.39 |
| button active `#2b483d` | 8.45 | 5.46 | 6.06 | 5.28 | 6.08 |
| button active hovered `#335044` | 7.48 | 4.83 | 5.36 | 4.67 | 5.37 |

The lowest value used is 4.67. Ink on Paper (level badge, flag tag on a light flag) is 13.97. Danger `#C2453A` is 2.7:1 on Panel, therefore never text. (The first pass of this style had Muted 4.19 and Bad 3.33 on active buttons; brightening the tints and lowering the button fill alphas fixed it.)

How to re-check: `powershell -ExecutionPolicy Bypass -File Tools/autotest/run.ps1 -Script style_sample -Resolution 1280x720` (and `1920x1080`), look at every PNG, and squint (downscale to about 320 px wide: the hotbar, the open panel and the army panel must still read as three separate blocks with the active tab / button brighter than the rest).

## 8. Adding UI

Use `UiStyle` tokens and the `GameHud` style fields (`label`, `small`, `h2`, `button`, `buttonC`, `buttonOn`, `buttonOnC`, `tabOff`, `tabOn`, ...); draw buttons with `Btn()` / `LBtn()` (never `GUI.Button`) so the five states and the underline come for free; draw panels with `Area()`; plates with `UiStyle.DrawChip / DrawBar / DrawToast`; rich-text colours with `UiStyle.HexMuted / HexGood / HexBad / HexWarn`. A new panel goes into `GameHud.OpenPanel`, `ui_tour.json` and `Docs/UI_MAP.md` as before.

## 9. Icons (session 20)

**The set.** 45 icons, drawn from scratch as code on a 64 x 64 grid (`Tools/ui/icons/icons_def.py`, kit `iconlib.py`, no reference image stored, notes in `Docs/ui/icon_references.md`): flat colours from the palette tokens plus five ramps per token (light from the top left), a 1 px near-black outline, no anti-aliasing, no gradients. `python Tools/ui/icons/make_icons.py --docs --export [--before=<dir of the old PNGs>]` writes the contact sheets (`Docs/ui/icons_draft_*.png`, `Docs/ui/icons_revision.png`) and `Assets/_Project/Resources/Icons/`.

**Files.** `<name>.png` (64 px) and `<name>_<px>.png` for 16, 20, 24, 28, 32, 40, 48 px. A smaller size is the 64 px original area-averaged (Pillow premultiplies alpha) and then the alpha snapped to 0 / 255, so an edge is never a soft halo. `IconImport` (Editor) forces point filtering, no mipmaps, no compression, no power-of-two rescale; `Icons.Get` sets point filtering again at run time.

**Drawing (`Icons.cs`).** The HUD canvas is scaled to the window (0.8 at 1280x720, 1.2 at 1920x1080). An icon takes the pre-rendered size nearest to its size in SCREEN pixels (24 canvas units = 19.2 / 24 / 28.8 px -> 20 / 24 / 28), is drawn 1 texel = 1 pixel, and its corner is snapped to a whole screen pixel. Checked on 1280x720 and 1920x1080 screenshots at 1:1 and on a 2x zoom of the hotbar: edges are hard, nothing is blurred.

**Where they are.** Hotbar chips (24 px: money, political_power, stability, manpower, production, food, science); the pause button (the only speed icon; speeds 1-5 stay numerals, the play / fast icons are gone); Fronts button; the five side buttons (government, research, diplomacy, construction_economy, army); the five map-mode buttons (map_political ... map_resources); army panel (fronts, hold, attack, general, training, reinforce, retreat, disband; division icon at the count, general icon in the portrait); the right region panel (region / big_city in the header, population, production, money; one icon per section); toasts and log lines (warning, alert-class events, war, peace, alliance, supply_point, retreat, build, research ...); the front-line labels on the map (hold / attack / peace).

**On the map.** An icon placed directly on the map gets a dark rounded plate (`Icons.DrawOnMap`, or the `Raised` chip plate of the front-line labels): cream and yellow glyphs vanish on FES / FOR yellow (see `Docs/ui/icons_draft_04_on_country_colours.png` and the bottom strip of `icons_revision.png`).

**The flag.** The `flag_frame` icon has a transparent window. The country colour fills the window (the upper half stays the pure colour: that is what identifies the country), the lower half is an Ink band at 90 % with the country code in Paper 13 px, and the frame is drawn over both. Real flags come later. Contrast of the code: Paper on Ink is 12:1 for every country. (First try: the code straight on the tint, Paper or Ink by luminance: LAB 2.69, TUG 2.80, TOM 2.84, GRE 3.27, SAN 3.26 and VAL 3.35 against the 4.5 floor; fixed by the band.)

**Corrections of the draft (user review).** Disband is now a bin (was a torn plate), trench a cross-section with a dark ditch and sandbags (was a top view), map_supply a truck (was a thin network), stability a balance scale (was a pile of stones), income a rising chart with a small coin (was the coin plus an arrow, too close to money), reinforce a plate with a tall green arrow (recruit stays a person with a plus), speed_play / speed_fast removed. Before / after at 64, 32, 24 and 16 px: `Docs/ui/icons_revision.png`.

**Checks.** Contrast: icons use palette tokens only; the one new text-on-colour case is the flag code (above). Squint test (the 4 key screens downscaled to 320 px wide): hotbar, side buttons, open panel, army panel, region header, log and map modes still read as separate dark blocks, the open side button is the brightest, chips show their icon as a coloured dot. Autotests run at 1280x720 and 1920x1080: `style_sample`, `ui_tour`, `smoke`, `front_pick`, `war_peace`, `icons_hud`, `food_tip`; every screenshot was read, the defects found and fixed are in the commit message.


## 10. Notebook style rules (week 1 batch, item 0)

The world «Земля» was drawn in a school notebook. The map says so in a few exact places and stays clean everywhere else. These rules bind every later item of the batch (map, clock, tension meter, globe, intro, map menu). When a rule here and an older section disagree **for the map**, this section wins; the HUD panels keep sections 1-9.

**Principle: minimal.** Clear colours plus purposeful motion. Texture and motion carry meaning, never decoration. The screen must look neither vibe-coded (glow, gradients, noise, particles) nor raw (default grey, unaligned lines).

**Fills.** Flat, clean fills from ONE fixed palette: the current country colours, harmonised (same lightness band, same saturation band, hue kept) so that no two neighbouring countries clash (CIELAB dE76 between neighbours at least 18). The palette is generated by `Tools/ui/notebook_palette.py` into `Assets/StreamingAssets/Data/ui/notebook_palette.json` (tag -> hex) and used by the map, the flag and the globe. No terrain tint under the political fill, no hatching over whole countries.

**Where the notebook shows (three places only).**
1. **Paper and grid** on the background: cream paper `#F3EEDF` with a very faint blue-grey squared grid (`#9FB2C4` at 22 % opacity, 1 screen px), one square = 24 screen px at the default whole-world zoom at 1920x1080. The grid is fixed to the world (it moves and scales with the map like a real page).
2. **Ink border** between countries: black `#141414`, one weight per zoom level (2.6 screen px, as before), with a slight hand-drawn irregularity: every point is displaced by a smooth 2D noise of its world position (at most 0.5 screen px), so joints between chains stay closed. Region borders are **grey pencil** (`#6E6E6E` at 45 %), 1.5 screen px, with the same fade by zoom as before. The coast is the same ink as country borders at 1.6 screen px.
3. **Ocean**: a calm flat blue wash `#B5D0E2` inside the world frame, sparse pencil strokes (short wave marks, `#5E86A6` at 45 %), a few short wave strokes along the coasts.

**Hatching is information only.** Three uses and no others:
* occupied tiles: cross-hatch (both diagonals) in the occupier's colour, darkened 25 %, over the owner's flat fill;
* unsupplied tiles (Supply mode): single-diagonal hatch in dark red ink `#961E19` over the whole tile; the dashed no-supply band on front lines keeps its orange `FrontLayer.NoSupply` with the black casing (readability), but its dashes lean 45 degrees like hatch strokes;
* scars (week 2): faint grey pencil hatch on single tiles, Political mode only: battlefield "\\" (the opposite diagonal of the supply hatch), old frontier horizontal; spaced 1.5x the occupation hatch so they read as marks, not a fill. Last cycle's borders are dashed grey pencil lines (1.8 px, 55 %) over the region borders, never where an ink country border runs now.
Hatch lines are 1.2 screen px, spaced 7 screen px (the spacing steps with the zoom so it stays 5-10 px).

**Motion animates events, not the idle screen.** At rest only the ocean moves: a "line boil" (the pencil strokes jitter between 3 fixed frames, at most 3 frames per second, stepped, never smooth). The boil is the ONE stepped animation in the game and lives only on the game map's ocean (the map menu included); it is held still during the intro, and the globe never boils. Events: a tile that changes controller redraws its border as an ink stroke (300 ms); a new front line draws itself along its length (400 ms); a map-mode switch erases the fills and redraws them (under 250 ms in total). The setting **Map animations** (on by default) turns all of it off, the ocean included.

**Banned:** gradients, drop shadows on the map, neon or soft glow, random noise spread everywhere, different line weights for the same kind of element; shading of any kind, except the crease shading of the intro's crumple transition (below). **Hover** on the map = a slightly thicker ink outline (+1 screen px), no glow.

**Easing:** ease-out (cubic, `1 - (1 - t)^3`), 200-400 ms for UI and map events.

**Smoothness (Intro polish, item 1).** Every intro, globe, menu and UI animation is time-based (`AnimClock.Now`, unscaled real time; the autotest freezes and steps it) and continuous with easing: no stepping, no frame counting, no pixel snapping of anything that moves (static icons keep their pixel snap). Nothing pops in: a layer that appears either fades (the map menu's plate, outlines and labels: 0.4 s ease-out) or switches on under an opaque sheet that then fades (the intro's map layers under the flat globe, 0.3 s). Work that would cost a frame (glyphs of a new font size, meshes, the first draw of a panel) is done in the intro's first frames under the black sheet, never at the moment it shows. The frame rate follows the monitor by default (Settings > Frame rate: **Monitor** = vSync on, no cap, so a 240 Hz monitor gets 240 fps; or a cap of 120 / 60 / 30 with vSync off). Check: the autotest op `perf{player:true}` reports p99, max and every frame over two monitor frames (`Tools/autotest/scripts/intro_perf.json`).

**Readability beats beauty.** Front lines, the dashed supply band, unit counters, selection rings, labels and tooltips must stay at least as readable as before in every map mode; if a notebook detail competes with one of them, the detail loses.

**Notebook polish (week 1, item 7).**
* **Page edge.** The sea ends at a drawn page edge: black ink, 2 screen px, with the same hand-drawn wobble as the borders (`TileMapView.RebuildPageEdge`); outside it is bare squared paper. Chosen over "ocean to the screen edges" because the page margin is where the menu's title plate lives and it keeps "a map drawn on a notebook page". Before / after: `Docs/ui/notebook_polish_before_after.png`.
* **Supply mode** uses flat fills from the fixed palette: sage `#A4C7A0` = supplied, muted brick `#E4AEA0` + the dark red hatch = ours without supply, paper grey `#D6D1C4` = not ours; range outline of a supply point `#ECF6E2` on the dark underlay (the capital's stays yellow). The legend samples use the same tokens (`NotebookPalette.Supply*`).
* **Front tags never cover a division counter or an army counter:** the tag tries the middle of the line, then 35 / 65 %, 20 / 80 %, 10 / 90 % along it, 24 or 46 units off the line on our side, and takes the first spot that covers nothing (else the least covered).
* **Grid at play zoom (measured, nothing added):** at the zoom a new game starts with, the grid shows through the sea as faint 1 px lines about 40 px apart (6-10 grey levels darker than the sea); at close zoom (camera size 8-14) the squares are 150-350 px apart and practically invisible; between land fills it never shows, the tiles cover the land without gaps (only lakes show the paper).

**The crumple transition (Intro polish, item 4) and its one exception.** The click on the globe crumples it into a ball of paper (0.5 s, smooth in and out, it turns its map centre to you on the way), then the ball is pulled open and uncrumples into the flat map (1.2 s, ease-out) that lands exactly on the real map; the map layers switch on under the flat sheet, which then fades (0.3 s). Procedural only (`NotebookGlobe.shader`): the ball's dents are a ridged 3D value noise along the radius, the opening sheet keeps a ridged 2D wrinkle that dies away, the shading is Voronoi facets (tilted at random, lit from the top left) with dark crease lines where facets meet. **Exception:** crease shading (light and shade on paper facets) is allowed ONLY during this transition; at crumple 0 the globe is exactly the flat notebook globe again, and nothing else in the game is shaded. With Map animations off a click is a short cross-fade (0.35 s) from the globe to the map. Frames at 0 / 0.25 / 0.5 / 0.75 / 1: `Docs/ui/crumple_frames.png`.

**Logo and display face (Intro polish, items 2 and 3).** The wordmark "Clean State" exists in four variants (`Docs/ui/logo_variants.png`, made by `Tools/ui/logo/make_logo.py` into `Resources/Ink/logo_a..d.png`): (a) hand-lettered ink, our own letter skeletons drawn with a broad-nib pen (default); (b) the display face Caveat SemiBold; (c) a red ink stamp; (d) a pencil sketch with a ruler line. The game draws the one named in `StreamingAssets/Data/ui/logo.json` (`"variant": "a"`; switch without code). On the map menu it stands in the top-left corner on the paper margin (never over a menu island: autotest `assert logo_clear`), the plate with the subtitle and the hint under it; the first time the menu shows it writes itself, an ink reveal from the top down (1 s, ease-out, a soft wet edge), then it simply stays. The display face for short hand-written words is **Caveat SemiBold** (SIL OFL, Latin and Cyrillic, `UiStyle.Hand`, 40 units): the intro hint and the menu labels; never for body text or numbers. Textures in `Resources/Ink` are smooth (trilinear, mipmaps, uncompressed: they are scaled, turned and revealed), unlike the pixel icons.

**Map menu icons (Intro polish, item 5).** Each menu landmass carries an ink icon from the icon generator (`python Tools/ui/icons/make_icons.py --menu`, `Tools/ui/icons/menu_icons.py`; sheet `Docs/ui/menu_icons.png`): paper fills under black ink outlines, red ink only for the compass needle's north half and the bookmark ribbon; 52 canvas units (62 px at 1080p), the label under it in the display face on a paper tag with an ink hairline. Cycles = hourglass, Sandbox = compass, Load = bookmark, Settings = gear, Help = question mark in a circle, Quit = door. Hover: the icon grows to 110 % and its ink thickens (a bold twin of the texture fades in, 0.15 s; no glow), the tag's hairline thickens, the region's ink outline highlight stays. Click: the icon's own micro animation (0.4 s: the gear turns two teeth, the hourglass flips, the needle swings and settles, the ribbon drops with a bounce, the question mark hops twice, the door opens on its hinge), then the action's panel slides DOWN from the top of the screen (0.35 s, ease-out) to its place beside the region. Esc or a click outside: the panel slides back up (0.25 s, ease-in) and the icon plays back to rest (0.3 s). Map animations off: no motion, the panel is there at once.

**Notebook pages (week 2: the cycle summary, the legacy cards, the replacement dialog).** A page is the paper `#F3EEDF` with the faint grid (24 canvas units) and a 2 px ink edge; text is ink (`NotebookPalette.HexInk`, 15.9:1), secondary text pencil (`HexPencilText` `#575757`, 6.2:1), a card's plus in green ink (`HexPlus` `#2C6A34`, 5.6:1) and its minus in red ink (`HexMinus` `#961E19`, 7.3:1). Section headings have a 1 px ink rule under them. Buttons on a page are `UiStyle.PageButton`: an ink outline 1.5 px, hover 2.5 px (the map's hover rule), pressed a 10 % ink wash; never the dark HUD pill (its paper text vanishes on paper). Cards are ink-outlined rectangles; hover thickens the outline. No shadows, no gradients. Motion: the Great Coming erases the map with a sheet of blank squared paper (2 s, ease-out, a slanted front like the mode-switch erase); the next cycle turns the page away with an ink page edge on its front (0.6 s); both are instant with Map animations off.
