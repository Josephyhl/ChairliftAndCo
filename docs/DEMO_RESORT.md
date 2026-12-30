# Demo resort

A fixed, ready-built ski area for testing and demos. It is a separate map: the seeded default mountain
and the inherited scenario are unchanged.

## Opening it

- Open `Assets/_Project/Scenes/DemoResort.unity` and press Play. On the first frame after the terrain
  appears, the **Demo Resort Builder** builds every lift and trail with the normal lift and trail tools,
  so each one passes the same checks a player's would. Building uses sandbox money: the resort's balance
  is not touched. The Console gets a report ("5/5 lifts, 24/24 trails, …").
- The scene is created or repaired by **Chairlift & Co. › Setup › Create or Update Demo Resort Scene**,
  and by `tools/verify.sh setup` (which also updates `Bootstrap.unity`). It is the bootstrap scene with
  the terrain set to **Demo resort** (`TerrainView` preset) and the builder added.
- `Assets/_Project/Scenes/StarterResort.unity` is the start of a new game on the same map (Step 8.2): only the
  Starter Double with First Tracks, Birch Run and Pine Hollow (`Core/Demo/StarterResortPlan.cs`).
- Turning off **Build On Start** on the builder shows the bare demo map for drawing your own runs.
- Its first day opens by itself (Step 8.3), and its trails are always well covered: real snow and the time of getting ready (M10) belong to a new game. Five lifts and 21 runs draw about 600 visitors at $75 a ticket, but the lodge and the
  lot are the inherited small ones: about 230 get in and the others are lost (measured in the M8 gate). Enlarging
  the lot and the lodge and building a rental shop and a restaurant are the first things to do there.
- Guests then arrive at the base, choose a lift (Step 6.5), walk — and ski a connector
  for the lifts too far to walk to (Step 6.5a) — queue, ride, unload and choose runs back to a lift. A board
  behind each lift's bottom station shows its current wait (Step 6.5b). The Summit Express is busiest; guests
  who like variety go round the other lifts. Only beginners would ride the Schoolhouse and Meadow Doubles, and
  since the long runs from the summit and the west shoulder are green (D118, D122) they prefer those: the two short
  beginner lifts stand empty while lines are short.

## Reference

Modeled relatively 1:1 on **Crotched Mountain** (Bennington, New Hampshire), a small ski area chosen by
the owner: real elevations, the same lift types and a layout that follows its published trail map by eye.
The reference is named only here and in code comments; in the game the map, lifts and trails have their
own names.

| Figure | Crotched Mountain | Demo map |
|---|---|---|
| Summit | 2,066 ft (629.7 m) | 629.7 m |
| Base | about 1,050 ft (320 m) | 320.0 m (base pad) |
| Vertical | about 1,000 ft (305 m) | 310 m |
| Lifts | 5: detachable quad (The Rocket), fixed-grip quad, triple, double, surface lift | 5: gondola, fixed quad, three doubles |
| Trails | 25: 28 % beginner, 40 % intermediate, 32 % expert (by count) | 21 runs: 52 % green, 33 % blue, 14 % black by count; plus 3 green connectors; 8 % black by length |
| Longest run | about 1.2 mi (1.9 km) | 2.2 km (Ridgeline) |
| Skiable area | 100+ acres, 80 of them glades | no glades (not in the game yet) |

Sources (read 2026-12-27): the resort's winter trail map and 2023/24 fast facts
(https://www.crotchedmtn.com/-/aemasset/sitecore/crotched/maps/20231031_CR_winter-trail_map_001.pdf,
https://news.vailresorts.com/press-kit?item=29991), https://www.onthesnow.com/new-hampshire/crotched-mountain/ski-resort.html
and https://en.wikipedia.org/wiki/Crotched_Mountain_Ski_%26_Ride. No elevation model (DEM) was used:
the terrain is hand-modeled to these figures.

## Terrain (`Core/Terrain/DemoMountain.cs`)

- `DemoMountain.Generate()`: 2 km map at 4 m, generator version 2 (level ground for the very large
  parking lot below the base pad, D75), `IsDemo` true; about 0.2 s.
- A curved crest from the west shoulder over the summit (map 776, 1636) down to the east, with an
  inverted-L skiable face to the south: steep upper headwalls, a mid-mountain bench, a second steeper band,
  then a long gentle runout to a wide base. Behind the crest the ground falls away to the north; a valley
  on the west and a backdrop hill in the north-west frame the view.
- Elevations are scaled so the base pad is exactly 320.0 m and the summit exactly 629.7 m. The base pad,
  lodge, lower station and parking use the same leveling as the seeded map (`MountainGenerator.LevelPad`),
  with the starter lift's lower station at map east 1,240 m. The parking lot's place, 180 × 80 m, is at map east
  1,004–1,184 m, north 304–384 m, just below the pad; no lift or run of the plan touches it.
- Slope of the land above the base: 37 % gentle, 51 % moderate, 12 % steep, 0.3 % extreme.
- Only IEEE-exact operations (no sine or exponent), so the map is identical on every runtime; checked by
  `DemoResortTests`.

## Lifts (`Core/Demo/DemoResortPlan.cs`)

Built in this order, so in the game they are **Lift 1–5** (lifts cannot be renamed yet); the plan's names
appear in the builder's report.

| # | Plan name | Preset | Length | Rise | Stands in for |
|---|---|---|---|---|---|
| 1 | Starter Double | Double | 600 m | 122 m | the triple (no triple preset); on the starter lift sites |
| 2 | Summit Express | Gondola | 1,226 m | 309 m | The Rocket, base to summit (a detachable quad there; a gondola here since D73, to show one) |
| 3 | West Ridge Quad | Fixed quad | 837 m | 139 m | the fixed-grip quad on the west side |
| 4 | Schoolhouse Double | Double | 230 m | 39 m | the beginner double |
| 5 | Meadow Double | Double | 247 m | 32 m | the surface lift (no surface lift preset) |

## Trails

A trail has the level with the largest share of its length (D122): the long runs are green or blue even where a stretch is steep.
Blacks are short shortcuts that leave another run (or the summit) and rejoin one lower down, as the owner asked:
no black runs unbroken from summit to base. Every trail leads to a
lift bottom and can be reached from a lift top; every lift has a run from its top.

| # | Trail | Rating | Width | Length | Drop | From → to |
|---|---|---|---|---|---|---|
| 1 | Birch Run | ■ blue | 24 m | 650 m | 120 m | Lift 1 top → Lift 1 bottom (its last stretch ends east of the Base Lodge, Step 7.3) |
| 2 | Pine Hollow | ■ blue | 20 m | 628 m | 119 m | Lift 1 top → Lift 1 bottom |
| 3 | Ridgeline | ● green | 20 m | 2,155 m | 294 m | summit → Pine Hollow (long eastern route) |
| 4 | Westward | ● green | 16 m | 2,043 m | 307 m | summit → Lift 3 bottom (western route) |
| 5 | Upper Traverse | ● green | 16 m | 718 m | 34 m | Lift 3 top → Birch Run (mid-mountain bench) |
| 6 | Headwall | ◆ black | 18 m | 472 m | 168 m | summit → Upper Traverse |
| 7 | Chimney | ◆ black | 18 m | 561 m | 171 m | summit → Upper Traverse |
| 8 | Sidewinder | ◆ black | 16 m | 394 m | 125 m | Ridgeline → Upper Traverse |
| 9 | Ledges | ■ blue | 16 m | 396 m | 104 m | Westward → Upper Traverse |
| 10 | Main Street | ■ blue | 30 m | 789 m | 138 m | Upper Traverse → Lift 2 bottom |
| 11 | Tamarack | ● green | 24 m | 889 m | 135 m | Lift 3 top → Lift 3 bottom |
| 12 | Hemlock | ● green | 20 m | 855 m | 138 m | Lift 3 top → Lift 3 bottom |
| 13 | Cascade | ■ blue | 20 m | 531 m | 114 m | Ridgeline → Pine Hollow |
| 14 | Steeple | ◆ black | 10 m | 265 m | 55 m | Main Street → Main Street (narrow shortcut) |
| 15 | Gunbarrel | ◆ black | 10 m | 397 m | 91 m | Upper Traverse → Birch Run (narrow) |
| 16 | Easy Street | ● green | 30 m | 314 m | 42 m | Lift 4 top → Lift 4 bottom |
| 17 | Mid Way | ● green | 14 m | 247 m | 14 m | Main Street → Easy Street |
| 18 | West Way | ● green | 14 m | 686 m | 55 m | Main Street → Lift 3 bottom |
| 19 | Schoolhouse Loop | ● green | 20 m | 416 m | 38 m | Lift 4 top → Lift 4 bottom |
| 20 | Meadow | ● green | 30 m | 296 m | 33 m | Lift 5 top → Lift 5 bottom |
| 21 | Meadow Loop | ● green | 20 m | 540 m | 35 m | Lift 5 top → Lift 5 bottom |

Connectors (Step 6.5a): short green trails across the gently sloping base area. The Summit Express and
West Ridge Quad stand 211 m and 346 m from the base pad, beyond the 100 m base walk. Each connector starts
on the uphill side of one bottom station and glides down to the next.

| # | Connector | Rating | Width | Length | Drop | From → to |
|---|---|---|---|---|---|---|
| 22 | Express Link | ● green | 10 m | 112 m | 2 m | Lift 4 bottom → Lift 2 bottom |
| 23 | Lodge Link | ● green | 10 m | 114 m | 1 m | Lift 2 bottom → Lift 4 bottom |
| 24 | Ridge Link | ● green | 10 m | 122 m | 1 m | Lift 2 bottom → Lift 3 bottom (one way) |

From the base: walk to Lift 4, ski Express Link to the Summit Express, and on along Ridge Link to the West
Ridge Quad. Back: Lodge Link to Lift 4, then walk.

Totals: 14,326 m of trails; 5 blue, 14 green (11 runs, 3 connectors), 5 black, no double black. Construction
worth $690,368 (sandbox money; the starter double alone is $48,669). The Base Lodge stands on its reserved place on the
base pad from the start (Step 7.3); no trail or lift runs into it. Since Step 7.7 the Base Lot (200 spaces open of 400, more with Step 8.7's upgrades) stands on
its reserved place below the pad too, and every arriving guest parks there.

## Differences from the reference

- 21 runs instead of 25, and no glades or terrain park (the game has neither yet). The base-area
  connectors stand in for the real area's short links between lift bases.
- Fewer black than the real map (owner's request), and more green: the map was drawn with more blue than the real one,
  but five runs are one level easier since the steepest stretch no longer decides (D118, D122). The blacks are shortcuts.
- Doubles stand in for the triple and the surface lift.
- Trail positions are approximate (drawn to the rated pitches on this terrain), not surveyed.

## Changing it

The lift and trail tables in `DemoResortPlan.cs` are the source; they were laid out once with a scratch
route planner (not kept) and are edited by hand now. `DemoResortTests` fails if a lift or trail stops
building, gets a different rating or end, or leaves a run unconnected, and prints the tool's reason.
Trail ends that join a lift must stay within 40 m of its terminal footprint (D50, D121); ends on another trail
snap to it (D38).
