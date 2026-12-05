# Icon draft: reference notes

Notes only. No reference image is stored in the repository, nothing was traced, no logo, mascot or distinctive artwork was copied. Every icon in `Tools/ui/icons/icons_def.py` is drawn from scratch as shapes on a 64x64 grid (regenerate with `python Tools/ui/icons/make_icons.py [--docs]`).

## How the references were gathered (honest account)

* **[seen]** = I looked at the image this session: Steam store screenshots of *Hearts of Iron IV*, *Civilization VI*, *Crusader Kings III*, *Victoria 3*, *Stellaris* and *Humankind*, cropped to their HUD strips (resource bars, button rows, clock, flag tile, portrait frames). These shots show **top bars and panels, not army orders, diplomacy screens or map-mode buttons**, so [seen] is limited to what those strips contain. They are also small, so I took silhouettes and layout habits, never pixel detail.
* **[memory]** = from my knowledge of the game or of the genre, **not checked against an image today**. This is the case for every army-order, diplomacy, map-mode and building icon, and for all *Age of Empires II* and *Anno 1800* entries (their store shots have no HUD in them). Treat [memory] references as the weak ones.
* **Not reachable:** the Paradox wikis answer automated requests with a client challenge and the Fandom wikis with HTTP 403. I did not try to get round that, so there was no per-icon lookup of the games' own icon files. A text web search returned descriptions of stats, no artwork.
* Net result: every icon has three references, but for about half of them the evidence is memory. If you want a stricter pass for some icon, send screenshots and I redo that row.

## What the [seen] strips showed (the visual habits I took)

* HOI4: tiny glyph + number chips in a dark bar, flag in a framed slab at the left, a row of nine cream/gold panel buttons, pause + arrows beside the date.
* Civ VI: yield glyph + number + `+rate` in coloured pills (gold in a yellow pill), round framed leader portraits, red X close button.
* CK3: coin pile, crown, cross beside values; commander shown as a portrait in a frame.
* Victoria 3: flag tile at the left, two rows of glyph + number (coin, book, chair, figures, fist, heart), a clock dial with play / pause.
* Stellaris: very small glyph + `+rate` per resource, orange pause button.
* Humankind: round emblem medallion, purple star beside influence, gold coin beside money, `+N per turn` text.

The shared habit: **one small single-metaphor glyph per stat, one accent colour, no text in the glyph, the rate as separate text**. Same here.

## Shared decisions (all icons)

* 64x64 grid, flat colours from `Docs/UI_STYLE.md` (Paper, Muted, Good, Bad, Warn plus ramps mixed towards white / Ink), a 1 px near-black outline, light from the top left, no gradients, no anti-aliasing.
* Warn (yellow) = money, XP, wheat, warnings, big city; Good (green) = supply, peace, plus; Bad (salmon) = war, attack, relations. Every icon also has its own silhouette, colour is never the only carrier.
* Icons placed straight on the map need a dark plate behind them: cream and yellow glyphs vanish on FES / FOR yellow (see `icons_draft_04_*`).

## Table: icon -> three references -> what is mine

| Icon | Reference 1 | Reference 2 | Reference 3 | What I drew |
|---|---|---|---|---|
| flag_frame | HOI4 [seen]: flag in a bevelled slab at the left end of the bar (took: a frame that is a separate object from the flag) | Victoria 3 [seen]: flag tile at the left of the bar, flag fills the tile (took: flag dominates, frame is thin) | Humankind [seen]: round emblem medallion with a rim (took: bevelled rim reads as "badge") | Square bevelled bar with four rivets and a transparent window; the real flag shows through |
| money | CK3 [seen]: coin pile beside the number (took: yellow coin = money) | Civ VI [seen]: gold coin in a yellow pill (took: rim plus raised centre) | Humankind [seen]: gold coin beside "751 +40" (took: the coin is the only yellow thing on the bar) | Faceted 12-slice coin with a recessed ring and a hex stamp |
| income | Victoria 3 [seen]: green / red signed rates above the totals (took: delta is its own element) | Civ VI [seen]: `686 +79.4`, the rate is smaller than the total | Humankind [seen]: `+40 per turn` with a small cycle glyph | The coin again, smaller, plus a tall green rising arrow |
| political_power | HOI4 [seen]: first chip on the bar, a tiny glyph I could not read (took: placement only) | CK3 [seen]: crown for prestige (rejected: crown = ruler) | Humankind [seen]: purple star beside influence (rejected: a star is XP here) | Gavel on a sound block: authority you spend on laws |
| stability | HOI4 [seen, tiny]: glyph beside a percentage (took: it lives beside a %) | Victoria 3 [seen]: a chair glyph beside a plain number (took: an object, not a face, can carry a social value) | Civ VI [memory]: amenities as a smiley (rejected: faces read as mood) | A cairn: three balanced pebbles, wide flat base |
| manpower | HOI4 [seen, tiny]: glyph beside `2.54M` | Victoria 3 [seen]: figure glyphs beside `35.7M` (took: head + shoulders = people) | CK3 [seen]: soldier portrait beside `204` | Two overlapping busts, front light, back dark; no helmet so it stays "people" |
| production | Civ VI [memory]: hammer for production (took: the yield is a tool) | HOI4 [memory]: factory / industry glyph (took: a building with a chimney) | Anno 1800 [memory]: factory buildings in the production chains | Saw-tooth factory with one chimney and smoke |
| food | Civ VI [memory]: wheat for food | CK3 [seen]: a red apple among the resource glyphs (took: a single food item, warm colour) | Stellaris [seen]: a small apple/leaf-like glyph for food | A tied bundle of three wheat ears |
| science | Civ VI [memory]: lab glass for science | Stellaris [memory]: atom-like glyph (rejected: too busy at 24 px) | HOI4 [memory]: research slots with a lab-style glyph | Erlenmeyer flask, green liquid, three bubbles |
| government | HOI4 [seen]: row of nine panel buttons with building-style glyphs (took: building = institution) | Victoria 3 [seen]: building glyph with columns in the bar (took: columns) | Civ VI [memory]: columned hall for government | Pediment, architrave, four columns, steps, a yellow gem |
| research | Civ VI [memory]: lightbulb "eureka" boost | Stellaris [seen]: glowing resource glyph | Humankind [memory]: bright single glow for discovery | Bulb with a yellow core and four rays |
| diplomacy | HOI4 [seen]: the button row has a handshake-like glyph (rejected: copying it would look like HOI4) | Victoria 3 [memory]: treaty / scroll | CK3 [memory]: seal and letter | Treaty scroll with a seal and ribbon tails |
| construction_economy | Anno 1800 [memory]: hammer-and-crane build menu | Victoria 3 [seen]: construction cluster beside buildings | HOI4 [seen]: gear/factory glyph in the button row | Tower crane with a crate on the hook |
| army | HOI4 [seen]: military button in the row (helmet / soldier-like) | Victoria 3 [memory]: soldier silhouette | AoE II [memory]: barracks-style emblem | Steel helmet, star badge |
| fronts | HOI4 [seen]: front lines drawn on the map between armies | Victoria 3 [memory]: front arrows | Civ VI [seen]: borders as coloured lines | Line with pointed teeth toward the enemy and a dashed own side |
| division | HOI4 [seen]: unit counters / flag banners on the map | Victoria 3 [memory]: army banner | AoE II [memory]: unit portrait tile | A counter plate with an infantry cross and three size dots |
| general | HOI4 [seen]: commander portrait with a frame | CK3 [seen]: commander in a framed portrait | Humankind [seen]: round framed leader portrait | Peaked cap with a yellow star, flared crown so it does not read as the helmet |
| training | AoE II [memory]: archery-range glyph | HOI4 [memory]: training slider beside a unit | CK3 [memory]: practice yard | Target with an arrow stuck in the bull |
| reinforce | HOI4 [memory]: replenish arrow next to a unit | AoE II [memory]: add unit plus sign | Victoria 3 [memory]: mobilise with a plus badge | Unit plate with a green plus badge |
| retreat | HOI4 [memory]: retreat order arrow | AoE II [memory]: move-back arrow | Civ VI [memory]: withdraw | A thick U-turn arrow, head pointing back |
| hold | AoE II [memory]: defensive-stance shield | HOI4 [memory]: defend order | CK3 [memory]: shield glyph for defence | Shield split in light and shade, cross bar, one star |
| attack | AoE II [memory]: aggressive stance | HOI4 [memory]: arrow toward the target | Civ VI [memory]: attack cursor | A solid forward arrow in the war tint; no sword so it stays apart from `war` |
| supply_point | HOI4 [memory]: supply hub / depot | Anno 1800 [memory]: warehouse crate | AoE II [memory]: storehouse | Isometric crate with a green pennant |
| supply_overlay | HOI4 [memory]: green supply map mode | Victoria 3 [memory]: shading around a hub | Civ VI [memory]: hex range shading | Three nested green hexes around a crate |
| trench | HOI4 [memory]: fortification bar | AoE II [memory]: palisade | Victoria 3 [memory]: fort glyph | Top view of an L-shaped ditch with a lip and sandbags |
| experience | HOI4 [memory]: stars / chevrons for XP | CK3 [memory]: commander skill ranks | Humankind [seen]: stars on the emblem | Three stacked gold chevrons and a small star |
| war | HOI4 [memory]: war state glyph | CK3 [memory]: crossed swords | Civ VI [memory]: crossed swords status | Two crossed swords in the war tint, gold guards (generic motif, own proportions) |
| peace | Civ VI [memory]: peace as a dove / olive | CK3 [memory]: white peace | Humankind [memory]: leaf motif | An olive branch with ten faceted leaves (no dove) |
| alliance | HOI4 [memory]: faction membership | CK3 [memory]: alliance as linked heraldry | Civ VI [memory]: alliance glyph | Two interlocked rings, one cream, one green |
| relations | CK3 [memory]: opinion heart | Civ VI [memory]: attitude | HOI4 [memory]: opinion value | A faceted heart |
| build | Civ VI [memory]: hammer builder | Anno 1800 [memory]: hammer in the build menu | AoE II [memory]: villager building tool | Hammer with a brick pair |
| recruit | HOI4 [memory]: recruit with a soldier | AoE II [memory]: train-unit buttons | Victoria 3 [seen]: figure glyphs for pops | One bust with a green plus badge |
| region | Civ VI [memory]: tile marker | HOI4 [memory]: state capital marker | Victoria 3 [memory]: state pin | A map pin standing on a territory slab |
| city | Civ VI [memory]: city skyline | Anno 1800 [memory]: row houses | CK3 [memory]: town | Three buildings: steeple, roofed house, block |
| big_city | Civ VI [memory]: capital with a star | Victoria 3 [memory]: metropolis skyline | Anno 1800 [memory]: high-rise tier | Dense skyline with a yellow star (big city = Warn in the style doc) |
| disband | HOI4 [memory]: disband / delete unit | AoE II [memory]: delete | Civ VI [memory]: disband | A unit plate torn in two |
| speed_pause / play / fast | HOI4 [seen]: pause + arrow buttons beside the date | Victoria 3 [seen]: clock dial with play / pause | Stellaris [seen]: orange pause, small speed arrows | Cream bars and triangles with shaded halves |
| close | HOI4 [seen]: X on the Production panel | Civ VI [seen]: round red X | CK3 [memory]: X | A thick cream X with shaded arms |
| warning | HOI4 [memory]: warning triangle | Stellaris [memory]: warning triangles | Anno 1800 [memory]: yellow triangle | Yellow triangle with a dark `!` |
| alert | CK3 [memory]: notification bell | Victoria 3 [seen]: round badge with a number beside the bar | HOI4 [seen]: small event icons under the bar | Bell with a salmon dot badge |
| map_political | HOI4 [seen]: globe dial at the right of the bar for map modes | Civ VI [memory]: border-colour lens | Victoria 3 [memory]: political map | Three bordered territories with capital dots |
| map_terrain | Civ VI [memory]: terrain peaks | CK3 [memory]: terrain mode | Humankind [memory]: mountain views | Two peaks with snow caps, green strip |
| map_regions | HOI4 [memory]: states mode | Civ VI [memory]: hex grid | Victoria 3 [memory]: provinces | Honeycomb of seven hexes, centre highlighted |
| map_supply | HOI4 [memory]: supply mode | Anno 1800 [memory]: trade routes | Stellaris [memory]: supply-range lines | Three nodes and a crate joined by green routes |
| map_resources | Civ VI [memory]: resource gems | Anno 1800 [memory]: raw goods | Stellaris [seen]: mineral-like glyphs in the bar | Rock with two green crystals and two gold nuggets |

## Revision 1 (user review, session 20)

Approved with corrections: disband (bin), trench (cross-section), map_supply (truck), stability (balance scale), income (chart + small coin), reinforce (plate + rising arrow; recruit unchanged), speed_play / speed_fast removed (speeds stay numerals, only pause is an icon), icons on the map get a dark rounded plate. The references of these rows in the table above describe the first draft; the new drawings are generic motifs (bin, scale, truck, bar chart) drawn from scratch. Before / after: `icons_revision.png`.

## Open questions for the user

* Money vs income: answered in revision 1 (income is a chart).
* `war` is the generic crossed-swords motif. Say if you want something stranger (burst, torn flag).
