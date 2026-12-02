# UI style: tokens, type, components, density

One style for the whole HUD. The code is `Assets/_Project/Scripts/Game/UI/UiStyle.cs` (colours, fonts, GUIStyles built once, drawing helpers). **No panel file may contain a colour or a font size literal**: take it from `UiStyle`. The look comes from the user's artifact "The Hague Calling" (night bottle-green ground, paper-cream text, mono face for numbers); the structure borrows from Linear (hairline-bordered panels, dense clear type), Spotify (pill buttons, small uppercase labels), Wired (strict grid, hierarchy) and Stripe (one soft layered shadow). It is still IMGUI.

Status: this is the **look** only. Layout and behaviour are unchanged on purpose; the density rules below are the target for the layout pass (what is not yet enforced is marked).

Proof screenshots: `Docs/ui/style_sample_1280.png`, `Docs/ui/style_sample_1920.png` (autotest `style_sample`).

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

**Chip** (hotbar). `Raised` plate, 1 px `Line`; caption: 13 px uppercase mono `Muted`; value: 17 px SemiBold mono Paper; rate: 13 px `Good` / `Bad`. Hover: `LineStrong` outline and the underline; every chip has a tooltip.

**Tooltip.** `Ink` plate, `LineStrong` outline, radius 6, shadow, Paper text 14 px, padding 12/8, at most 380 px wide, opens below-right of the mouse and flips above near the bottom edge.

**Progress bar.** Pill track (`Ink`, `Line` hairline), Paper fill; under 30 % the fill is `Danger`. The percentage is written next to the bar in mono, never on the fill.

**List row.** Hairline separator above a section (`Section()`), rows are labels plus buttons on one line; secondary columns `Muted`; a row that is a button follows the button spec.

**Toast.** `Raised` plate, `LineStrong` outline, shadow, 2 px Paper underline. In the game it stands in the free left rail above the event log (slide-out panels start to its right, so it never covers a panel title); on menus it stays top centre. Lasts 3 s.

**Text field.** `Ink` plate, 1 px `LineStrong` outline (Paper when focused), Paper text. **Scrollbar.** 10 px, `Ink` track, `LineStrong` rounded thumb (`Muted` on hover).

## 5. Rules

1. **Underline rule.** Active and hovered interactive elements get a 2 px Paper underline. Nothing else is underlined.
2. **Colour rule.** Interactive state = cream outline + underline + weight. Yellow / green / red are text tints only (plus the low-bar `Danger` fill); every colour-coded fact also has a sign, word or arrow.
3. **Emphasis rule.** Key numbers bold or Paper; secondary text `Muted`; nothing else changes colour.
4. **Size rule.** 13 px is the floor (checked on the 900-unit canvas, i.e. 10.4 screen px at 1280x720 and 15.6 at 1920x1080); contrast of text against its own ground is at least 4.5:1.

## 6. Density rules (hard check 3)

At most **one slide-out panel, one bottom panel and the hotbar** are visible at once.

* One slide-out panel (Government / Research / Diplomacy / Economy / Army / Fronts): opening another closes the first (already true).
* One bottom panel: the army panel *or* the "Form army" button *or* the army-general list (already true: the army bar replaces the "Form army" button).
* The **event log collapses to its last 3 lines until it is hovered**, then it shows the history. *Not yet implemented* (the log still shows 30 lines in a 140 px box): this is the first item of the layout pass.
* **Secondary information lives in tooltips.** Anything that is not needed to take the next decision (cost details, formulas, why a button is disabled, the long training / reinforcement lines) goes to a tooltip, with the first line of the row cut by an ellipsis. Already applied to the two long lines of the army panel.
* The toast and the tooltip never stand on a panel header; a tooltip is drawn last, above everything.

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
