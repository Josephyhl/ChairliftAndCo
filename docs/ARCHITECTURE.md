# Architecture

What is actually implemented, the decisions behind it and the fixtures in use.
Target boundaries are described in [Chairlift_and_Co.md §6](../Chairlift_and_Co.md#6-engineering-plan); this file records only what exists.

## Assemblies

```
ChairliftCo.Core (plain C#)  ←  ChairliftCo.Runtime (UnityEngine)  ←  ChairliftCo.Editor (editor only, + URP runtime)
        ↑                               ↑                                       ↑
        └──── ChairliftCo.Tests.PlayMode ┘          ChairliftCo.Tests.EditMode ──┘ (references all three)
```

| Assembly | Folder | In player builds | Rules |
|---|---|---|---|
| `ChairliftCo.Core` | `Assets/_Project/Core` | yes | `noEngineReferences: true`; no UnityEngine, no UnityEditor, no other project assembly |
| `ChairliftCo.Runtime` | `Assets/_Project/Runtime` | yes | UnityEngine + Core + `Unity.InputSystem` + `UnityEngine.UI` (pointer-over-UI check); no UnityEditor outside `#if UNITY_EDITOR` |
| `ChairliftCo.Editor` | `Assets/_Project/Editor` | no | `includePlatforms: Editor`; references Core, Runtime, URP Core/Universal runtime |
| `ChairliftCo.Tests.EditMode` | `Assets/_Project/Tests/EditMode` | no | Editor-only test assembly (`UNITY_INCLUDE_TESTS`) |
| `ChairliftCo.Tests.PlayMode` | `Assets/_Project/Tests/PlayMode` | no | Test assembly for the real Update loop (`UNITY_INCLUDE_TESTS`) |

`AssemblyBoundaryTests` enforces this: player assemblies must not be editor assemblies, must not
reference editor assemblies or `UnityEditor*` DLLs, and their compiled IL must not reference editor
code (the editor compiles player assemblies with UnityEditor available, so only the IL check catches
unguarded use). Core must reference nothing Unity. Editor and test assemblies must be absent from
the player assembly set. A deliberate violation was confirmed to fail the IL test.

## Coordinates and units

Implemented in `Core/Spatial` (`MapFrame`, `WorldPosition`, `MapPoint`, `GridPoint`, `GridCoord`).
Lengths are meters, time is seconds; Core uses doubles.

| Space | Type | Axes and range (default map) |
|---|---|---|
| World | `WorldPosition` | X east, Y up, Z north (same as Unity). Y is elevation above sea level. Map centered on the origin: X, Z in [−1000, 1000] m |
| Map | `MapPoint` | (east, north) meters from the south-west corner, in [0, 2000] m. No elevation |
| Grid | `GridPoint` (fractional), `GridCoord` (sample) | Sample (c, r) at map (4c, 4r) m; 501 × 501 samples including both edges |
| Sample storage | `int` index | Row-major from the south-west corner: `row × 501 + column` |

- `MapFrame.Default`: 2,000 m square, 4 m spacing, 400–1,100 m elevation (proposed gameplay defaults; a
  frame with other values can be constructed). Size must be a whole multiple of the spacing.
- `NearestSample` rounds exact halves toward the north-east and rejects points outside the map;
  bounds are inclusive.
- Precision: world → map → grid → world is exact for binary-exact values and within 1e-9 m otherwise.
  `Runtime/Spatial/SpatialConversions` converts to Unity's float `Vector3`, which resolves about 0.06 mm
  near the map edge.
- Compass conventions for later steps: north is +Z, east is +X. Slope, grade sign and aspect are defined
  in Step 1.6.

## Art direction

Owner's art requests and their status are tracked in [ART_REQUESTS.md](ART_REQUESTS.md).

Owner's target (2026-12-26): a bright, clean, cheerful miniature mountain. The feel matters, not any one
reference; every model, palette and interface stays original (design doc §1). Rules for each step:

- **Snow** — bright, nearly pure white in sunlight; shadows cool blue-violet and soft, never grey or
  dirty; smooth snow carrying wind-shaped relief (drifts, ridges, small bumps) so the mountain reads as a
  ski area from afar (owner A7, D53; the Step 2.1 facets stay available as a mode). Contrast is moderate: slopes are
  readable from shading alone, but the overall image stays light.
- **Light and sky** — a clear day by default: warm sun, cool skylight, a vertical sky gradient and
  soft shadows. Distance haze tints far terrain towards the sky colour so the mountain reads as large.
- **Rock and trees** — rock a muted warm grey-brown; conifers dark, saturated green, simple faceted
  shapes. Both give strong contrast with the snow and readable silhouettes at every zoom.
- **Guests** — small, rounded, chunky figures without facial detail; plain bright jackets and trousers
  from a varied palette, so each guest reads as a coloured dot on white from far away and as a
  character close up. Motion carries the life (turns, pole plants, chairs swinging).
- **Lifts and buildings** — simple, clear construction; mostly neutral (steel, wood, white) with one or
  two strong accent colours per kind (for example red chairs, a coloured roof).
- **Readability first** — anything the player manages (queues, runs, lifts, guests) must stand out
  against snow without overlays; decoration never hides it. Effects (fog, bloom, snowfall) stay subtle.

## Implemented systems

### Terrain grid and chunks (`Core/Terrain`, `Runtime/Terrain`)
- `HeightField`: one float elevation per `MapFrame` sample (251,001 on the default map), row-major in
  the frame's index order. This is the simulation terrain; meshes are derived from it, never written back.
  `NormalAt` uses central differences (one-sided at map edges) across chunk boundaries.
- `TerrainChunkLayout`: chunks of up to 50 × 50 intervals by default (10 × 10 chunks of 51 × 51 vertices);
  an uneven split makes the last chunk smaller. Chunks share their boundary row/column of samples.
  At most 254 intervals per side so a chunk fits a 16-bit index buffer.
- `ChunkMeshBuilder` → `ChunkMeshData`: chunk-local float positions (origin = the chunk's south-west
  sample at elevation 0; Y is absolute elevation), normals from the full field, and triangles
  (a, c, b), (c, d, b) per quad — clockwise from above, Unity's front face.
- `TerrainView` (on the bootstrap `Terrain` object) builds one child per chunk on `Start` with
  `HideFlags.DontSave`; nothing is stored in the scene. `TerrainMeshFactory` copies the data into a `Mesh`.
- Material: `Assets/_Project/Materials/TerrainSnow.mat` (shader `ChairliftCo/Terrain Snow`, Step 2.1),
  created by the bootstrap setup if missing and never overwritten (it replaced the URP Lit placeholder).
- Faceted snow (`Shaders/TerrainSnow.shader`): lighting uses flat facet planes on a coarse triangle
  lattice over the whole map — vertex (I, J) at sample (I, J) × `_FacetSamples` (default 8 = 32 m),
  moved by a fixed hash offset of whole samples (≤ `_FacetJitter` 0.25 × size, not near the map edge) so
  facets look irregular; each quad is split north-west/south-east like the mesh. Facet corners are real
  samples, read from `TerrainView.HeightTexture` (RFloat, one texel per sample, point-filtered) with each
  chunk's grid position in a `MaterialPropertyBlock` (`_ChunkGrid`), so chunks share one lattice and
  cannot disagree at borders. Geometry, shadows and `TerrainQuery` are unchanged: facets are lighting
  only. Sun side = main-light color, turned-away faces and cast shadows = blue `_ShadeColor`; `_Contrast`
  (1.6 since Step 2.6, was 2) raises the lambert term to a power so gentle facet differences read at mountain scale;
  `_Faceting` 0 returns to smooth vertex normals. Passes: forward (main-light shadows, fog),
  ShadowCaster, DepthOnly, DepthNormals. Per-renderer property blocks keep chunks out of the SRP
  Batcher (100 draws; revisit with batching in Step 2.7).
- Ski-area look (Step 5.2 art pass, owner A6/A7, D53): defaults `_Faceting` 0 and `_SnowDetail` 1. Six
  octaves of world-space gradient noise (wavelengths 150, 60, 26, 10, 3.5, 1.2 m; amplitudes 26 m down to
  5 cm; the 60 and 26 m octaves ridged with a soft crest, some stretched along one axis for wind drifts)
  give a height h and its gradient; each octave fades out where its wavelength is under a few pixels, so
  distant snow stays calm. The gradient tilts the normal (lighting only, geometry unchanged), `_Cavity`
  0.18 darkens hollows (h / 18 m), `_Wrap` 0.12 softens the terminator before `_Contrast` (1.5). Rock
  blends the bilinear rock cover with the facet value by `_Faceting`, adds the relief and a fine fray,
  sharpens ×3 and is dusted with snow where the relieved normal faces up, so rock edges wander instead
  of following the threshold as a line. Colours: snow (0.95, 0.96, 0.99), shade (0.50, 0.59, 0.84), rock
  (0.46, 0.39, 0.38) warmer. `_SnowDetail` 0 with `_Faceting` 1, `_Wrap` 0, `_Contrast` 1.6 is exactly the
  Step 2.1 look (the facet tests pin it).
- Art pass 2 (owner A9, D71) replaces the look described in the bullet above; the facet mode stays.
  - Relief: `TerrainRelief` bakes slope, crest/hollow and height of the cosmetic relief once per terrain
    (`TerrainReliefBake.hlsl`, pass `ReliefBake` of the terrain shader) into a mip-mapped 2,048² half-float
    texture: gullies down the fall line on steep ground, wind drifts everywhere. Near the camera
    `SnowNoise.hlsl` adds lumps, ripples and grain, each faded out before it is smaller than a pixel.
  - Light: the mountain's own form goes through a curve with a shoulder, so slopes facing the sun do not burn out;
    the relief is added on top at one strength (`_ReliefLight`) and its hollows take less sun (`_Cavity`), because
    the shoulder alone flattened it there.
  - Groomed snow: `GroomedSurfaceMap` (Core) paints trails and packed areas into a map-wide 2,048² field — signed
    distance to the edge, distance across, a wave along the run — joined by a smooth union of 6 m; stripes fade
    toward seams. `GroomedSurface` (Runtime, `TerrainView.Groomed`) keeps the named shapes and uploads the field
    before the next camera renders. The shader calms the relief toward the edge and draws corduroy, groomer
    passes and ski tracks inside, and stray tracks beside it. The edge has no outline (owner A10): the packed snow
    blends into the soft snow over about 2 m (`_EdgeSoftness`), strays in slow bends (`_EdgeWander`), and a low bank
    comes and goes along it (`_WindrowHeight`, `_WindrowWidth`). The run is told apart by its tone and its stripes.
    `TerrainView.PaintsGroomedSnow` is false for materials that cannot show it; then the ribbons draw the runs.
  - Edge and rock: `RockOutcrops` (Core, stream `Rocks` = 14) places crags and boulders on steep or sharp ground,
    off every exclusion zone and tree; `RockScatter` draws them instanced; `TerrainSkirt` draws the cut edge of
    the map. `ForestView` owns both, so clearings take rocks away with trees. Neither has objects or colliders.
  - Anti-aliasing: MSAA 4× in `Settings/PC_RPAsset.asset`.
- Exposed rock (Step 2.2, `Core/Terrain/RockCover.cs`): `RockSettings` (threshold 32°, blend 4°) give
  each sample a rock weight from the overlay's slope (8 m window): 0 below threshold − 2°, 1 above
  threshold + 2°, smoothstep between, exactly 0.5 at the threshold. A sample is rock when its slope is
  ≥ the threshold, so `RockCover.Coverage` at threshold t is exactly the share of samples at least t steep
  (blend only softens the look). The weights go into the green channel of `TerrainView.HeightTexture`
  (now RGFloat: height, rock); a facet mixes `_RockColor` in by the mean weight of its three corners, so
  rock follows the facets and edge facets read as snow-dusted rock. `TerrainView.SetRockThreshold`
  recomputes the weights and refills the texture without rebuilding meshes (also from the inspector
  while the terrain is shown). Default seed: 5.14 % rock at 32° (13.59 % at 28°, 0.90 % at 36°); the base
  pad stays snow.

### Mountain generator (`Core/Terrain/MountainGenerator.cs`, `Core/Randomness`)
- `MountainGenerator.Generate(frame, settings)` → `GeneratedMountain` (height field, seed, generator
  version, summit, peak elevation, ridge and valley end points). `MountainGenerator.Version` = 4 (1 = landforms only, 2 = with detail, 3 = with base pad, 4 = lower
  peak, summit further north, valleys fading in below the summit — for the M1 gate).
- Layout from the seed (`DeterministicRandom.ForStream(seed, RandomStreams.Terrain)`): summit near the
  north (u 0.5 ± 0.08, v 0.90 ± 0.02) at 940–970 m; 2 or 3 ridges running from the summit
  down to the south, with a valley between each pair. Valleys start 0.20 (400 m) south of the summit and
  deepen over the first 30 % of their length (smoothstep), so no wall forms just under the peak.
- Shape, in unit map coordinates (u east, v north): a broad massif bump around the summit, a regional
  rise toward the north, ridges added as the **maximum** of tapered crests (so they never stack into a
  spike at the summit) and valleys subtracted as tapered troughs. A mask flattens everything south of the
  base apron (`BaseApronFraction` 0.25, the southern 500 m), which only rises `BaseRiseMeters` (50 m)
  above the map minimum. Relief is scaled so the highest sample lands exactly on the chosen peak.
- Surface detail (Step 1.4, `ValueNoise`): smooth lattice value noise in [−1, 1] (quintic fade, so slope
  and curvature are continuous; axis slope ≤ 3.75 per lattice unit), 3 octaves of 256 / 128 / 64 m with
  halving weights, amplitude `DetailAmplitudeMeters` (15 m). It is added to the relief with weight
  relief / (relief + A): zero on the apron and valley floors, near 1 on the slopes, and never enough to
  push relief below zero (no clamping kink). The relief is then rescaled as before, so minimum, peak,
  summit and ridge layout are unchanged. The noise key is drawn after the layout, so amplitude 0
  gives exactly the landforms-only field.
- Base pad (Step 1.5, `BaseSite`, `BaseSiteSettings`, `Core/Spatial/MapRect`): along the pad's north (uphill)
  edge, east to west: lower station 16 × 12 m, lodge 32 × 20 m and 60 × 40 m of free ground (where the first,
  smaller lot was planned), 8 m clearance between them and to the pad edge (pad 140 × 56 m). The station is centered
  on the foot of the valley nearest the summit's east position (shifted only if the pad would leave the
  map); the pad's north edge sits at 400 m north, where the mountain starts rising.
- Ground for the very large lot (generator v5, D75, owner A12): `BaseSite.LowerGround`, level with the pad, starts 28 m
  below the pad's north edge and runs west: 260 × 96 m with the lot's place, 180 × 80 m, at its west end and an open
  square between its gate and the lodge. The pad itself, the lodge's and the station's places are where they were, so
  "the base" that guests walk to and from is unchanged. `BaseSite.DistanceTo(point)` measures to either area.
- Every sample in both areas is set to one height, the natural height at the middle of the whole (423.9 m on the default
  seed; the demo map keeps the height at the pad's own center, 320.0 m); a smoothstep ring of
  max(24 m, 1.5 × cut/fill ÷ 0.10) = 101 m (demo 64 m) blends back to natural terrain, staying between natural and
  pad height. Cut/fill ≤ 6.7 m over 60 seeds. Applied after scaling, so it never touches the peak or detail.
- Default seed 20261225: 3 ridges, 400.0–965.2 m, summit at map (964, 1,766) m, apron grade ≤ 10.7 %,
  slope (8 m window) p50 17° / p90 30° / max 40°; detail changes samples by at most 13 m. The pad stands
  at 423.9 m since version 5 (427.4 m before).
- Determinism: own SplitMix64 generator (not `System.Random`, whose algorithm is not guaranteed across
  runtimes); the generator uses only +, −, ×, ÷ and `Math.Sqrt` (IEEE exact) — no `Sin`/`Exp`/`Pow`.
  `HeightField.ComputeChecksum()` (FNV-1a 64 over the float bits) identifies a result; the default
  seed's version 5 checksums (full `0xE6472A30498C5029`, base off `0x7B3F6BD74BC7A3AF` and detail and base
  off `0x395DB8E5248426A3`, both as in version 4) were computed with .NET 10 and are reproduced in Unity (Mono). Earlier
  versions' terrain is not reproducible from the current code (the layout changed).
- `TerrainView` holds a serialized `seed` (default 20261225) and calls `Generate()` on `Start`; its
  `preset` (`TerrainPreset.Seeded` by default, or `DemoResort`) picks the seeded generator or the demo map.
- `GeneratedMountain` also stores the `GeneratorVersion` that made it and `IsDemo`. The base-pad leveling
  is shared as `MountainGenerator.LevelPad(frame, settings, field, stationEast, northEdge, reference)`; `reference` picks
  the point whose natural height the level ground takes.

### Downhill corridors (`Core/Terrain/DownhillCorridor.cs`)
- `DownhillCorridor.FindShortest(field, slopes, start, goal, capDegrees, maxClimbMeters = 0.5)`: Dijkstra
  over 8-connected samples (4 m / 5.66 m steps) that skips samples steeper than the cap in a
  `SlopeOverlayMap` and moves that climb more than 0.5 m; returns a `CorridorRoute` (samples, length,
  drop, steepest degrees, share per band) or null.
- `FindGentlest(...)`: bisects the cap (to 0.1°) for the lowest cap at which a route exists.
- Used with the 30 m trail window from the summit sample to the lower station's center sample to check
  the M1 gate. Default seed: steepest 26.4°, 2,259 m long, 540 m drop, average grade 23.9 % (v5), no
  double-diamond samples; seeds 1–10 are tested under 30° (preview over 63 seeds: worst 28.6°).
- It is a feasibility check, not trail design: trails, widths and grooming come in M5.

### Terrain queries (`Core/Terrain/TerrainQuery.cs`)
- `HeightAt(MapPoint)` interpolates on the same two triangles per cell that the mesh renders (diagonal
  north-west–south-east), so anything placed with it sits exactly on the visible surface; points outside
  the map throw (`TryGetHeight` returns false).
- `SlopeAt(point, windowMeters)` → `SlopeSample`: central differences of `HeightAt` over the window in
  each axis (shifted inward at the map edge), giving gradient east/north, unsigned grade, inclination
  in degrees (atan of the grade) and aspect. Default window 8 m (`TerrainQuerySettings`); trail rating
  will pass 30 m so a single noisy sample cannot decide difficulty. Exact on planes for any window.
- Aspect = compass bearing of the downhill direction (0 N, 90 E, 180 S, 270 W); undefined (NaN,
  `HasAspect` false) below 0.5 % grade.
- `GradePercent(from, to)` = 100 × (h(to) − h(from)) / horizontal distance: positive uphill, negative
  downhill; a zero horizontal span throws before dividing.
- `TerrainView.Query` wraps the displayed field.

### Camera (`Core/Viewing`, `Runtime/Viewing`)
- `OrbitCameraRig` (Core, engine-free): pose = focus point, yaw (clockwise from north), pitch (below
  the horizon) and distance — the same angles as `Quaternion.Euler(pitch, yaw, 0)`. Pan moves the focus
  along the ground relative to the view and settles it on the terrain; rotate wraps yaw and clamps pitch
  to 10–85°; zoom scales distance (25–3,500 m), and with a target scales camera and focus about that
  point so it stays under the pointer; reset returns to the home pose. The focus stays on the map. A zoom
  across a valley can leave it in the air: a pan brings it down along the way (to a third over a quarter
  of the distance) instead of at the first step, which jerked the view.
- `PanToHold` (D110): how far to pan so that the ground held in one line of sight comes to lie in another.
  The camera keeps its height over the ground at the focus, so it climbs and sinks with the slope there: a
  first guess on a plane tilted like that slope, then up to six corrections against the real ground. Toward
  the horizon, where a pixel is a mile, a drag moves the map by at most 15 × the distance for a radian of
  the view. Where the map ends the ground slips from the hand, and hold is taken anew.
- No clipping: after every operation the camera is kept ≥ 6 m above the highest ground within 4 m of
  it (near plane 0.5 m), by raising it straight up — steepening the pitch, and moving in at 85° if
  needed — while keeping the focus. Ground comes from a delegate (NaN off the map).
- `TerrainRaycast`: marches a ray in 2 m steps and bisects to ~1 mm; called through the shared
  `TerrainPicker` (zoom target, picking, inspection).
- `CameraInput`: one frame of commands in meters/degrees (reset → rotate → pan → zoom), so tests drive
  the rig and controller without devices.
- `OrbitCameraController` (Runtime, on `Main Camera`, `DefaultExecutionOrder(100)`): reads the Input
  System directly. Pan: WASD / arrows (Shift faster), left- or middle-drag (the ground that is held stays
  under the pointer). Rotate: right-drag, Option/Alt + left-drag (110° of turn and 90° of tilt for a drag as
  long as the screen is high, whatever its resolution), Q/E turn, R/F tilt. Zoom: scroll / two-finger swipe toward the
  pointer, Z/X or +/− toward the screen centre. Reset: Home or H. Home view: focus at map (1,000, 900) m,
  yaw 0, pitch 40°, distance 2,000 m — the whole mountain from the south. A drag belongs to where it began: one
  that starts on the interface never moves the camera, one that starts on the mountain goes on across the interface.
  Heading/north and a scale reference are in the inspection panel (Step 1.8).
- **Never read `Mouse.delta`**: on macOS it is a quarter of the pointer's way in points, an eighth of it in the
  pixels of a Retina screen (Unity UUM-148888, "as designed"). Drags take the difference of two `Mouse.position`s.
  `Steer(CameraPointer)` is that part without the mouse, so tests can drag; `Dragging` and `Turning` tell the
  game's pointer what is going on. `Mouse.scroll` is pixels of a swipe on a Mac's trackpad, but notches on Windows, 1
  each since the input system evens them out; `Swipe` counts such a notch for the system's 120 (not tried on a PC).

### Slope overlay and inspection (`Core/Terrain/SlopeOverlay.cs`, `Runtime/Inspection`)
- `SlopeBand` / `SlopeBands`: provisional bands from the design doc — gentle < 10°, moderate 10–20°,
  steep 20–30°, extreme ≥ 30° (each includes its lower bound).
- `SlopeOverlayMap.Compute(query, window)`: inclination and band of every sample from
  `TerrainQuery.SlopeAt` at the sample (≈ 90 ms for 251,001 samples). `TerrainView` builds it on every
  `Build` (window `slopeWindowMeters`, 8 m) and writes the band color of each sample into the matching
  mesh vertex (green, blue, near-black, orange-red), so the drawn color at a sample is that sample's
  query result.
- `Shaders/TerrainSlopeOverlay.shader` ("ChairliftCo/Terrain Slope Overlay"): URP vertex color with
  main-light diffuse; material `Materials/TerrainSlopeOverlay.mat` (created by setup).
  `TerrainView.SetSlopeOverlayVisible` swaps chunk materials; rebuilt chunks keep the current choice.
- `TerrainInspector.Inspect(query, point, window)` → `TerrainInspection`: point height (rendered
  surface), nearest sample, its elevation, slope (grade, inclination, aspect) and band.
- `TerrainInspectionPanel` (on `Terrain`, IMGUI development panel): picks the pointer through the shared
  picker (or reuses `TerrainPickingMode.Hover` when linked, plus Hover/Selected lines), shows the
  inspection, marks the inspected sample with a crosshair, shows view heading / where north is and a
  "100 px ≈ N m" scale, and the overlay legend. Keys: O overlay, I panel.

### Terrain picking and construction input (Step 3.1: `Core/Viewing/TerrainPicker.cs`, `Runtime/Construction`)
- `TerrainPicker` (Core, one per built terrain, `TerrainView.Picker`): `Pick(origin, direction, maxDistance,
  exclusions)` and `PickAt(mapPoint, exclusions)` → `TerrainPick`. A miss is an explicit invalid pick with
  a `PickFailure` (NoTerrain, Miss, BlockedByUi), never the previous result. A valid pick has world and map
  position, `Elevation` (= `TerrainQuery.HeightAt`, the rendered surface), `Normal` (the rendered
  triangle, `TerrainQuery.SurfaceNormalAt`), the panel's `TerrainInspection` (nearest sample, slope,
  aspect, band) and `Land` (open / protected / cleared + zone name from the exclusion mask). Valid means
  "hit the terrain", not "may build": protected land is pickable (`IsOnProtectedLand`). No allocation
  per pick (the ground-height delegate is cached).
- `TerrainPointer.Pick(terrain, camera, screen, exclusions)`: camera ray → picker, far clip as range.
  Used by `TerrainInspectionPanel.Pick`, the panel's scale line and the camera zoom target.
- `TerrainPickingMode` (Runtime, on `Terrain`, `DefaultExecutionOrder(200)` so it runs after the camera):
  input arrives as a `PointerFrame` per frame (`Step`), read from the Input System or built by tests.
  Hover is re-picked only when pointer, camera (pose, FOV, viewport) or terrain change. Click = press and
  release within `ClickSlopPixels` (6) with no Alt and neither end over UI; longer is a camera drag.
  Escape clears; an invalid click keeps the selection; a new terrain clears it. UI = the shown
  inspection panel's rect (`TerrainInspectionPanel.BlocksPointer`) or `EventSystem.IsPointerOverGameObject`.
  `SelectionChanged` event for later tools.
- `PickMarkers` (temporary): code-built ring (hover: white, red on protected land) and ring + upright pin
  (selection: orange), aligned to the pick normal, radius 1.2 % of camera distance (≥ 1.5 m);
  `Shaders/PickMarker.shader` draws unlit, faint where terrain hides it; `Materials/PickMarker.mat` from
  setup. No colliders; picking never uses physics. `ShowMarkers` turns them off.
- Shared pointer helpers (`Runtime/Construction/PointerTracking.cs`): `ClickTracker` (click vs drag),
  `HoverTracker` (cached hover pick), `PointerInput.Read` (devices → `PointerFrame`, incl. `Undo` =
  Backspace/Delete, UI check). Every construction tool uses them.

### Trail drafts (Step 3.2: `Core/Trails/TrailDraft.cs`, `Runtime/Construction/TrailDrawingTool.cs`, `TrailDraftView.cs`)
- `TrailDraft` (Core): ordered control points (map meters, start first). `Add` → `DraftEditResult`
  (Added / OutsideMap / TooClose < 2 m from the last point); `RemoveLast` keeps earlier points; `Move`;
  `Clear`; `Version` for change detection. Pure data: no trees, money or graph change until a later
  confirm step, so cancel has no side effects. Route rules (uphill, protected land) come in 3.7–3.9.
- `TrailDrawingTool` (Runtime, on `Terrain`, order 200): T toggles. Click adds at the end; press within
  12 px of a control point drags it (moves only after 6 px, so clicking a point changes nothing) while
  `OrbitCameraController.PrimaryDragCaptured` stops left-drag panning; Backspace/Delete undoes the last
  point; Escape cancels drag → draft → tool. Pauses `TerrainPickingMode` while active. Leaving the tool
  or a terrain rebuild discards the draft. `DraftChanged` event.
- `TrailDraftView` (temporary): `LineRenderer` through terrain samples every 4 m along straight segments
  (rebuilt only when `Version` changes, reused buffer), rings at control points (start green, active
  orange, others blue), all with the pick-marker material; no colliders. Draws the smoothed path (3.3).
- `TrailPath` (Core, Step 3.3, D31): centripetal Catmull-Rom (Barry–Goldman evaluation, mirrored end
  phantoms) through every control point; each span measured densely (≤ 0.5 m chords) and divided evenly
  by arc length into pieces ≤ `SpacingMeters` (2 m), so control points are kept exactly
  (`ControlPointIndices`) and `Distances` are arc lengths. Loop removal: a span whose curve meets another
  span (inclusive segment test, span bounding boxes first) is blended toward its chord in steps
  1 → ½ → ¼ → 0 until nothing crosses; `CrossesItself` remains true only if the control polygon crosses.
  Points clamped to the map. Reuses its buffers; `TrailDrawingTool.Path` rebuilds it when the draft's
  `Version` changes. Horizontal only; terrain projection is Step 3.5.
- Width (Step 3.4, D32): `TrailDraft.WidthMeters`, uniform per trail, proposed 8–60 m (default 24 m).
  `TrailCorridor` (Core) offsets every resampled sample by ± half width along the left normal (tangent from
  the neighbouring samples) and reports self-intersection three ways: `TooTight` (circumradius of three
  samples < half width, marked over the whole stretch), `EdgesCross` (any two non-neighbouring edge
  segments meet), `Overlaps` (two samples more than π × half width apart along the trail are closer than
  the width — near passes and crossing centerlines). Problem samples/ranges by centerline index;
  `EdgeLeavesMap` with clamping. `TrailDrawingTool.Corridor` rebuilds with the path; `[`/`]` change
  width; `TrailDraftView` draws both edges, a thin centerline, and red edge stretches over problems.
- Ribbon (Step 3.5, D33): `TrailRibbon` (Core) builds the trail surface between the corridor edges —
  one cross-section per resampled sample, vertices ≤ `CrossSpacingMeters` (2 m) across, shared between
  sections so the strip cannot gap. Vertices sit `BaseLiftMeters` (8 cm) above `TerrainQuery.HeightAt`;
  where the terrain rises above a triangle's plane between its corners (sampled at edge midpoints), that
  triangle's corners are raised by the bulge (each corner keeps its largest). Normals from
  `SurfaceNormalAt`; U 0–1 across, V meters along; clockwise from above. `TrailRibbonMesh` (Runtime) turns
  it into one Unity mesh; `Shaders/TrailRibbon.shader` draws it (lit like the snow but smooth, groomer
  bands and corduroy faded by pixel footprint, darker edges, `_Tint`, `Offset -1, -1`, queue
  Geometry+10). Since the Step 5.2 art pass (owner A6) the corduroy is relief: its across-gradient
  (ddx/ddy of U) tilts the normal by `_CorduroyRelief` 0.45, so the ridges read as lit and shaded stripes
  close up; wrap lighting and contrast as the snow; the trail band reads smooth against the off-piste relief.
  Clear boundary (owner A6, second reference): a groomer berm along both edges (`_BermWidth` 1.4 m, a
  sin-profile lip lit on one side and shaded on the other, faded by footprint) and an edge line
  (`_EdgeLine` 0.25 darker, `_EdgeLineWidth` 0.35 m but never under ~1.6 px), so the run's outline reads
  near and far; the old soft edge darkening is down to 0.06. `TrailDrawingTool.Ribbon` rebuilds with the path; `TrailDraftView` shows it cool-tinted.
- Building and clearing (Step 3.6, D34): Enter (`PointerFrame.Confirm`) → `TrailDrawingTool.TryConfirm`
  (refused with a reason by `ConfirmBlocker`: < 2 points, self-intersection, edge off the map). It makes
  `ExclusionZone.Path("Trail N", Clearing, centerline, width, feather 0)` and calls
  `ForestView.ClearTrees`, which removes `ForestClearing.FindCleared` trees from the current list (exactly
  what placing the forest again with the zone would remove, since a hard edge only zeroes the tree factor
  within the clearance) and rebuilds only the instanced draws; the zone joins `Clearings` so rebuilds
  reproduce it. `ClearingPreview` uses the allocation-free `FindCleared(trees, path, width, …)` overload
  (same `ExclusionZone.PathEdgeDistance`); `ForestView.HighlightTrees` draws those trees with a tinted
  material copy by zeroing their matrices in the normal draws. The confirmed trail becomes a `BuiltTrail`
  with an untinted `TrailRibbonMesh` under "Built trails"; discarded with their clearings when the
  terrain is rebuilt.
- Profile (Step 3.7, D35): `TrailMetrics.Compute(path, query)` reads the terrain under every centerline
  sample and reports lengths, drop, descent/climb, average angle, the steepest sustained pitch over a
  rolling `WindowMeters` (30 m, whole length if shorter) of horizontal distance along the trail, the
  steepest climb, and uphill stretches (> `UphillToleranceDegrees`, 2°) as sample ranges. Reused buffers;
  `TrailDrawingTool.Metrics` rebuilds with the path; `TrailProfile` is the frozen copy on `BuiltTrail`.
- Difficulty (Step 3.8, D36, D122): `TrailMetrics.Pitches` tells how steep every piece between two centerline samples is (over the 30 m
  around it) and `TrailProfile` keeps them; `TrailDifficulty.Rate(profile, width, settings)` adds up the length in each band and takes the
  level with the largest share → `DifficultyRating` (level, pitch level, its share, average and steepest pitch for information, `DifficultyFactor` Pitch or NarrowCorridor, band, `DecidingFactor()` text,
  `Name`, `Symbol` ● ■ ◆ ◆◆). `TrailDrawingTool.Rating` rebuilds with the path; `DifficultyLine()` for
  the panel. `TrailSigns` (Runtime) builds one vertex-colored sign mesh per level (tree shader) and
  places it with `TryPlacement` (beyond the left edge at the start, facing up the trail);
  `TrailDraftView` shows the draft's sign and colors its centerline; built trails keep theirs.
- Preview, quote, commit and removal (Step 3.9, D37–D39):
  - `Core/Economy/Funds`: whole-dollar cash (default $50,000), `TrySpend` all-or-nothing with an entry
    list, `Unlimited` sandbox. `Runtime/Simulation/ResortFunds` on `SimulationRoot` owns the session's
    `Funds` (starting cash and sandbox in the Inspector; the panel's sandbox button since 8.10); the tool's `funds` link, else its own default.
  - `Core/Trails/TrailCost`: `TrailQuote` = base $1,000 + grading $0.60/m² (surface length × width) +
    $40 per cleared tree; upkeep $0.008/m² per day and grooming $0.012/m² per night, charged since 8.8 (proposed defaults in `TrailCostSettings`).
  - `Core/Trails/TrailNetwork`: built trails with ids, names (`TrailNames`: trimmed, ≤ 32 characters,
    unique ignoring case; suggestions from an original list, then "Trail N"), `FindAt`, junctions
    (`TryFindJunction`: nearest centerline point of a trail whose surface covers the point),
    `Dependents`, and removal refused while another trail joins. `BuiltTrail` gains a mutable `Name`
    (its clearing keeps "Trail N"), `Quote`, and `Start`/`End` (`TrailEnd`: open, on a trail at a
    distance along it, or at a station site; open again once `TrailNetwork.LiftRemoved` tells that the lift there was taken down, D107); `IsOpen` stays false until lifts serve trails.
  - `Core/Trails/TrailSiteCheck`: station sites are the protected rectangle zones (base pad, top
    station); a centerline may start in one or end in one but not pass through or lie inside;
    protected corridors (lift line) and clearings may be crossed.
  - `TrailDrawingTool`: a new end point (click or drag of the first/last point) on a built trail's
    surface snaps to its centerline (`SnapToJunction`); `DraftStart`/`DraftFinish`, `Quote`,
    `EffectiveDraftName` (typed `DraftName` or the suggestion), panel lines `EndsLine`, `QuoteLine`,
    `BuildLine`. `ConfirmBlocker` order: points, shape, map, length ≥ 30 m, drop > 0, station sites,
    name, cash. `TryConfirm` checks everything first, then spends, clears and adds together.
    `RenameTrail` and `RemoveTrail` (surface and sign go; clearing stays; no refund; `TrailRemoved`).
  - Signs (`TrailSigns`): a horizontal panel on two posts in the difficulty color (black for black and
    double black) with a white rounded badge holding the symbol and the name in white bold letters on
    both faces, sized to the name. Letters are glyph quads from a dynamic OS font (CJK fonts in the
    fallback list) drawn by `Shaders/SignText.shader` (depth-tested, unlit, fogged; material
    `Materials/SignText.mat` linked by setup). Each sign owns its meshes (`Release`); glyph meshes
    rebuild when the font atlas does.
  - Panel: while drawing, a name field and the ends, cost, difficulty, profile and build lines; with the
    tool off, a selected built trail shows name, difficulty, open status, traffic (— until skiers),
    profile, width, cost and upkeep, ends, a rename field and a two-click Remove (deferred to the next
    layout pass). `UiFocus.IsTyping` mutes tool keys, T, O, I and camera keys while a field has focus.

### Lift terminal placement (Step 4.1: `Core/Lifts`, `Runtime/Construction/LiftPlacementTool.cs`, `LiftProposalView.cs`)
- Core, plain data, no Unity types:
  - `LiftAlignment.Between(lower, lowerElevation, upper, upperElevation)`: horizontal √(dx²+dz²), rise
    (upper − lower, negative when reversed), inclined √(h²+rise²) (straight chord: preliminary, not cable
    length), inclination atan2(rise, h) in degrees (0 for identical points), bearing and a unit direction
    (north when degenerate). Non-finite elevations throw; nothing returns NaN.
  - `TerminalFootprint`: a rectangle `width` across × `length` along the line, centered on the terminal and
    turned to face the other end (north while only the lower exists). Corners, containment, distance,
    inside-map, and overlap with another footprint or a `MapRect` (separating axes; touching is not overlap).
  - `LiftProposal`: the draft — lower, then upper; `Place`, `Move`, `RemoveLast` (upper first), `Clear`,
    `Version`. Never touches the world.
  - `LiftPlacementCheck.Check(lower?, upper?, query, mask, starter, trails, settings)` → `LiftPlacementReport`
    with footprints, alignment, issues (`Error` / `Warning` / `Info`, code, terminal, message) and trail links.
    Defaults (`LiftPlacementSettings`): footprints 16 × 12 m like the starter station reservations, minimum
    100 m horizontal; warnings for rise under 20 m, steeper than 30°, longer than 2,500 m, ground varying
    more than 4 m under a footprint.
  - Errors: off the map or over its edge, same spot, upper not higher, under the minimum, footprints overlap,
    on another reserved/protected area (the base pad is for the lower terminal and the starter top station
    for the upper; the wrong terminal there is an error), blocking the starter lift line, on the lodge or
    lot, over a built trail except at its start or end. A footprint on a trail end is an info line and a
    recorded `TerminalTrailLink`. A line crossing the starter lift line is a warning unless it is the
    starter lift itself. Nothing here says a proposal is buildable: clearance, towers and cost are later steps.
- Runtime: `LiftPlacementTool` (L toggles; switching to the trail tool or inspection ends it and removes its
  previews; it ends the trail tool first). Hover previews the next terminal, a click places it (same click
  slop, UI and camera-modifier rules as trails), a placed terminal can be dragged (Esc during a drag puts it
  back), Backspace removes the last terminal, Esc clears then leaves. The report is cached by proposal
  version, hover point and trail count. `LiftProposalView` drapes the footprint outlines on the ground with a
  direction arrow and center ring (lower blue, upper orange, red while in error), plus a line between the
  terminals 8 m up (green OK, amber warnings, red errors). The panel shows the mode line
  (`[INSPECT] · trail [T] · lift [L]`), status, metrics and up to 7 issue lines.
- Line clearance (Step 4.2, `Core/Lifts/LiftProfile.cs`): `LiftProfile.Sample(lower, upper, query, settings)`
  samples the ground every 2 m or less (the grid is 4 m) under a straight line 8 m above each terminal
  center (no sag: the cable comes in 4.4). Required clearance is 8 m, easing from the terminal line height
  over 40 m near each terminal when the two differ. Each continuous stretch short of it is a
  `ClearanceProblem` (start, end, crest, lowest clearance, shortfall; `GroundAboveLine` when the ground
  rises through the line). `LiftPlacementCheck` attaches the profile to the report (`Profile`, null until
  two separate terminals are on the map) and adds a warning per stretch, "ridge" or "low-clearance" (at
  most 3, then "clearance-more"). The view draws each stretch red on the line with a red post from the
  crest to the line; the panel adds a clearance line and a 420 × 90 profile chart (`LiftProfileChart`:
  ground silhouette, line in the status color, red columns where short).
- Towers (Step 4.3, `Core/Lifts/LiftTowers.cs`): `LiftTowerPlan.Place(profile, query, settings)` puts towers
  between the terminals so the line, straight from support top to support top (sag in 4.4), keeps the
  profile's required clearance everywhere. Limits (`LiftTowerSettings`): spans at most 100 m between support
  tops, supports at least 20 m apart (keeps towers off the terminal footprints), towers 8–20 m. Greedy and
  deterministic: from each support, the farthest sample a tower can reach with a clear span, at the lowest
  height that works; when stuck, the last tower is raised to its maximum once; otherwise the plan is
  incomplete with the distance and reason. Each `LiftTower` stands on the ground at its center
  (`BaseMeters` = terrain height there) and its foundation reaches the lowest corner of a 3 m footing turned
  to the line (`FootingLowMeters`, `FootingCorners`). The report carries `Towers`; a complete plan adds an
  info line (count, longest span, tallest tower) and turns the straight-line ridge findings into info; an
  incomplete plan is the error "towers-fail". The view draws the line over the tower tops, each tower as a
  pole from the lowest footing corner to the line with a cross-arm and the footing outlined on the ground,
  and the part beyond the last tower red; the chart draws the towers and the supported line; the panel adds
  a towers line.
- Cable loop (Step 4.4, `Core/Lifts/LiftCable.cs`): spans now sag as a parabola, 2 % of the span's horizontal
  length at mid-span (`LiftTowerSettings.SagRatio`, `LiftSpan.SagMeters`, `CableAt`), and placement keeps the
  clearance under the sagged cable. Towers get the standard height (10 m) when a lower one would do, so an
  even slope gives even towers; heights are measured from the ground at the tower center. The profile's
  ground is the highest of the ground under the line and under both strands (gauge 5 m), and the required
  clearance eases from 5 m right at a terminal (loading areas) to 8 m over 40 m. `LiftCableLoop.Build(plan)`
  (null for an incomplete plan) returns one closed list of `CablePoint`s: the up strand on the right of the
  line looking uphill, half a horizontal circle (radius = half the gauge, at the terminal line height)
  around the upper terminal, the down strand on the left, half a circle around the lower terminal ending on
  the first point. Strands pass exactly through the cross-arm ends at the tower tops; points every 2 m or
  less, 24 pieces per turn. The report carries `Cable` and an info line; the view draws the closed loop;
  the panel adds a cable line (lengths, turns, sag).
- Stations (Step 4.5, `Core/Lifts/LiftStation.cs`): `LiftStation.For(end, footprint, query, profile, settings)`
  turns a station to its line: the lower one faces uphill, the upper one downhill (`FacingDegrees`); the
  bullwheel sits at the terminal center at the line height with radius half the gauge (the cable's turns
  lie on it). Anchors (`StationAnchor`: kind, point, ground, facing, on map): lower Entry 3 m behind the
  back edge and Load 3 m in front of the bullwheel, both under the up strand and facing uphill; upper
  Unload 3 m before the bullwheel under the up strand and Exit 3 m beyond the up-strand side, facing away
  from the lift. The report carries `LowerStation`/`UpperStation` (also for a terminal still following the
  pointer); an anchor off the map is an error, an exit steeper than 30° a warning. The view draws each
  station's corner posts, roof outline and bullwheel, and each anchor as a post with a ring and a facing
  arrow (entry cyan, exit magenta, load/unload white); the panel adds a stations line.
- Built lifts (art pass 2, owner A8/A9, D71): `LiftModel` generates a built lift's towers, rope, stations, hut and
  line-up from its report with `PropMeshBuilder` (beveled boxes, tubes, lofts; vertex colors, the conifer
  material); `LiftProposalView` keeps the preview lines for proposals only and hangs the chairs from the model.
  `LiftDisplayLine` (Core) is where the rope is drawn: level at boarding height (3.4 m where the ground allows)
  through each station, then up to the nearest tower, and the checked line between the towers. Simulation,
  clearance, capacity and cost still use the checked line. Ropes and poles carry their radius and a least width
  in pixels (UV2), which `FacetedVertexColor.shader` keeps, so they stay lines at any distance.
- Lift models (D73, owner A11): `LiftPreset.All` lists Double, Fixed quad, Express quad, Express six and Gondola. A
  preset carries its `Carrier` (`Chair` or `Cabin`) and `Role`; `RoleLabel` is the advice on the card. `LiftCost` adds
  cabin factors for terminals, towers, seats and upkeep. `CabinMeshFactory` builds the gondola's cabin (doors shut or
  open, riders behind the glass); `LiftModel` its hall with a boarding deck, and wider stations for six seats. Accents:
  Double yellow, Fixed quad blue, Express quad red, Express six purple, Gondola teal.
- Drawing at stations (D73): `LiftDisplayPace` (Core) maps a chair's place in the simulation to where it is drawn on
  a detachable lift: about 1.3 m/s through the stations, a little over line speed between them, exactly right at the
  load and unload points, the same order and lap time. `CabinBoarding` (Runtime) stands the next cabinful on the deck and
  walks them in while the doors are open. Neither is read by queue, operation, capacity or cost.
- Choosing a model (D73): `LiftPicker` (canvas, owned by `TerrainInspectionPanel`) shows a card per model along the
  bottom while the lift tool is on: picture, name, role, seats, speed, riders per hour and the price on the line drawn
  (`LiftPlacementTool.QuoteFor`). A click or [C] chooses; the pointer over the cards does not place stations. `LiftPictures`
  renders the pictures one per frame from the real models on a small slope far above the map (layer 31).
- Snow on tree boughs is marked in the same UV set (y = −1): from far off the shader lets it sink into deep green,
  so a distant forest stays a dark mass that sets off the runs, and does not flicker.
- Chairs (Step 4.6, `Core/Lifts/LiftChairs.cs`, `Runtime/Construction/ChairMeshFactory.cs`): a `LiftPreset`
  names the model (seats, line speed, dispatch interval, detachable); chair spacing is speed × interval.
  `ChairLayout.For(seats)` (1–8) lists the boxes of one chair in its own frame (grip at the origin, +z the
  way riders face): hanger, two frame bars, footrest, and one seat cushion and back per rider, 0.58 m apart.
  `LiftChairSet.Place(loop, preset)` spreads `ceil(loop / spacing)` chairs evenly around the whole loop (4.8) and
  gives each a `ChairPose` (distance, grip point and height, heading, cable part). `ChairMeshFactory` turns a
  layout into one vertex-colored mesh (red seats, grey metal) for the faceted shader; the view keeps one
  mesh per seat count and a pool of chair renderers. The tool's preset defaults to the fixed quad and C
  cycles it; the panel adds a chairs line (model, speed, interval, spacing, chair and seat counts).
- Circulation (Step 4.7): `LiftCableLoop.Sample(distance)` gives the place on the loop at any distance
  (wrapped to one lap) with its heading. Every chair is clamped to the rope, so chair k is at
  `k × spacing + line speed × t` along the loop at simulation time t (`LiftChairSet.DistanceAt`, `PoseAt`,
  `PosesAt`); spacing along the rope is the same on the strands and in both turns, and the state is a
  function of time alone (no per-chair state to save). `HeadwaySeconds` and `LapSeconds` follow. The tool
  reads the scene's `SimulationClockDriver` (`clock`, linked by setup) and draws chairs at the clock's
  elapsed time plus the banked part of the next tick (`CirculationSeconds`), so motion is smooth between
  fixed ticks, stops when paused and scales with speed; the view moves the pooled chairs each frame.
- Dispatch and capacity (Step 4.8, `Core/Lifts/LiftCapacity.cs`): the chair set keeps the preset's dispatch
  interval exactly — whole chairs no farther apart than the preset's spacing, and the line slowed to
  spacing / interval (never above the rated speed). `LiftPreset.IdealRidersPerHour` = seats × 3,600 /
  interval. `LiftCapacity.For(chairs, lower, upper)` projects the lower load anchor and upper unload anchor
  onto the up strand (`LiftCableLoop.NearestDistance`) and gives the ride (meters, seconds), chairs riding up
  and riders aboard when full; `DispatchesBetween(from, to]` lists the chairs passing the load point in a
  time window, so consecutive ticks see each dispatch once. `ThroughputMeter` records boardings (time,
  riders) and gives riders per hour over a window: actual throughput, which M6 feeds from real boardings.
  The panel adds a capacity line (ideal, ride, speed, riders aboard).
- Quote and build (Step 4.9, `Core/Lifts/LiftCost.cs`, `LiftNetwork.cs`): `LiftCost.Quote(report, chairs, trees)`
  prices terminals (×2 detachable), towers (fixed + per meter of height), rope (whole loop), chairs (per seat,
  ×1.5 detachable) and lift-line trees, with a daily upkeep; null without a cable. `LiftBuildCheck.FirstBlocker`
  returns the one reason to show, ranked: place both terminals → the terminals (off map, edge, same spot) →
  the line (reversed, too close, overlap) → what they sit on (protected, reserved, lodge, lot, corridor,
  trail, other lifts) → station anchors → towers → anything else → cash. `LiftPlacementCheck.Check` takes the
  built `LiftNetwork`: a terminal on a built terminal ("lift") or within 8 m of a built line ("lift-line") is
  an error, crossing lines a warning. The tool quotes the complete proposal (trees counted under a
  terminal-wide corridor from footprint to footprint), and Enter builds it: spends the quote from the
  resort's funds, clears the trees (`ForestView.ClearTrees`, kept as a clearing), stores a `BuiltLift` (the
  checked report, chairs, capacity, quote, clearing) and starts a fresh proposal. Built lifts are drawn by
  their own views, also while the tool is off, with chairs on the clock. The panel adds cost and build lines.
- Operation (Step 4.10, `Core/Lifts/LiftOperation.cs`): each `BuiltLift` has a `LiftOperation` — state (Open,
  Closing, Closed, Stopped), rope travel, riders per chair, totals and a `ThroughputMeter` of boardings.
  `AdvanceTo(seconds)` moves the rope at line speed while open or closing and handles chairs passing the
  unload point (empty) and the load point (board, while open) in rope order via `LiftChairSet.PassesBetween`,
  so slicing does not matter; a closing lift stops exactly when its last rider unloads. Stop holds the rope
  and riders, resume restores the state before; removal is refused while anyone is aboard. Without guests
  (no `Riders` listener) riders are a development fixture (`SimulatedOccupancy`, default 75 % of seats
  spread evenly over dispatches); with guest traffic, guests board from the lift's queue (Steps 5.7–5.8,
  see "Lift queues, riding and descents"). The tool advances every built lift to the clock each frame and draws chairs at the rope's
  travel with placeholder riders (`ChairMeshFactory.CreateRiders`); the panel lists each built lift's
  status with Close/Open, Stop/Resume and Remove buttons. Removal destroys the lift's view, keeps the
  line cleared and refunds nothing.
- Loops (M4 gate, `Core/Lifts/LiftStationReach.cs`, `Core/Trails/LiftLoop.cs`): trail ends can sit at a
  built lift's station — `TrailEndKind.Lift` with the lift id, top or bottom, and a name ("Lift 1 top
  station"). `LiftStationReach.EndAt` finds the station a trail end joins, within 40 m of its footprint: a start
  joins a top station (riders unload there), else a bottom one (a connector); an end joins a bottom station
  (they board there), else a top one. A junction on a built trail wins, a protected station zone comes after.
  The trail tool finds the lifts through the `LiftPlacementTool` on the same object (or a `Lifts` override in tests).
- Which was built first makes no difference (D121): after a lift is built or taken down, and after a game is
  loaded, `TrailNetwork.JoinLifts(lifts)` joins every end that is free (`TrailEnd.IsFree`: in the open, or at a
  station site other than the base) to the station in reach. `LiftRemoved` frees the ends of a lift that is
  gone, and one beside it takes them over. This has to happen in the same step as the change of the lifts:
  `ResortGraphCache` builds a new graph only when lifts or trails were added or removed.
- An end is recorded at one lift only. What else is in reach, a second lift beside the first or an end that lies on
  another trail, the graph adds as walks (`ResortGraph.AddSteps`); `RunOptions.From` starts and ends runs over them.
- Magnets (D121): `TrailDrawingTool.SnapEnd` puts a first or last point near a station 6 m in front of it, unless the
  trail would have to climb more than 2 m to get there; a point that is no end any more goes back to where it was
  clicked. `LiftPlacementTool.SnapTerminal` puts a terminal onto a free trail end within 15 m, or within 40 m from a
  place it could not stand at, such as the trail itself, and leaves it where it is when it could not stand at the end.
  The tag at the pointer and the card name what will be joined. Between a station and an end that is more than
  6.5 m away the new lift fells the trees (not charged) and the snow is packed (`PackWays`).
- `LiftLoops.Find(lift, trails, graph)` looks for the way from the lift's top node back to its bottom node with the
  fewest trails, then the shorter ski, on the same graph the guests use, so the alert "no run back down" cannot
  say otherwise than what guests do. Without a graph it knows this one lift only. A loop is working while its lift is
  open. The panel adds a loop line under each built lift ("Loop      Lift 1 up, ski Homeward back down
  (618 m) · working", or what is missing) and the trail line names its service ("closed until skiers arrive
  · on Lift 1's loop").

### Conifers (`Core/Vegetation`, `Runtime/Vegetation`, `Shaders/FacetedVertexColor.shader`)
- `ConiferGenerator.Generate(variant)` → `ConiferMesh`: original low-poly conifers built from stacked,
  jittered cone tiers over a hexagonal trunk, in tree space (trunk base at the origin, Y up, meters).
  Each tier is a skirt of 4–7 drooping boughs with notches between them, a load of snow along every bough and
  a dark underside that dips upward (art pass 2; before, plain cones with a snow band near the apex); tiers get a
  random twist, bough length and angle jitter and a slight lean (≤ ~2.4°).
- Forms cycle by variant: Slender (12–16 m, 6–7 tiers, spruce-like), Broad (9–12 m, 3–4 wide tiers,
  fir-like), Windswept (10–14 m, bare lower trunk for ~35 % of the height, compact crown). The standard
  library is variants 0–5 (`StandardVariations`): 114–258 triangles each (budget 400), flat-shaded (one
  vertex per triangle corner, face normals), each triangle tagged `ConiferPart` (trunk, foliage, snow,
  underside) and colored per part (linear vertex colors; foliage RGB ≈ 0.05/0.12/0.08).
- Randomness: `RandomStreams.Vegetation` (cosmetic, never feeds the simulation). Shapes use Math.Sin/Cos,
  so they are reproducible per runtime but not part of the bit-exact contract; tree positions (Step 2.4)
  will be.
- `ConiferMeshFactory.CreateMesh` copies a `ConiferMesh` into a Unity `Mesh`. Shader
  `ChairliftCo/Faceted Vertex Color`: vertex color × (warm main light ↔ blue `_ShadeColor`), same model as
  the snow; casts and receives shadows; instancing enabled for Step 2.7. No material asset or scene
  object yet — trees are placed in Step 2.4.

### Forest layout (`Core/Vegetation/ForestLayout.cs`, `Runtime/Vegetation/ForestView.cs`)
- `ForestLayout.Generate(query, seed, settings)` → `PlacedTree` list (map position, elevation on the
  rendered surface, variant, yaw, scale). One candidate per 8 m cell (10 m in v2, 14 m in v1) at a random point in the
  middle 70 % of the cell (trees ≥ 2.4 m apart), kept with probability MaxDensity (0.92; v2 0.9, v1 0.85) × slope factor
  (full to grade 0.40 ≈ 21.8°, none from 0.60 ≈ 31°, below the 32° rock threshold) × elevation factor
  (full to 720 m, none from the 860 m treeline) × grove factor, each a smoothstep. Grove factor (v3):
  value noise at 240 m mixed 60/40 with a second layer at 70 m (lobes, bays, islands), ~50 % of the land
  in groves, edge ±0.08 noise units, so groves are dense with clean meadows between (v2: one layer, 65 %,
  edge ±0.25). Forms by height: mostly broad low down, slender mid-slope, windswept near
  the treeline (15 % → 52 % windswept on the default seed).
- Reproducible bit for bit: `RandomStreams.Forest`, grades instead of degrees, terrain height
  interpolation and value noise only (+, −, ×, ÷, sqrt). Every cell draws the same 7 random values kept or
  not, so thinning keeps a subset of the same trees and a local terrain change only moves nearby trees.
  `ForestLayout.Version` = 3 (clumped groves for the ski-area look, D53); default seed on terrain v5: 19,310 trees,
  checksum `0x21B64FDEEF7E5F37`; with starter sites 18,844 (`0x2047D94300E3A9F4`). On terrain v4:
  `0x2C439274DE3B5091`; with starter sites 19,066 (`0x676388BF28F91A2D`).
  Version 2 (M2 gate, D28): 17,968 trees, `0x25E0329443FCC9AA` (.NET 10 = Unity). Version 1 (Step 2.4):
  7,813 trees, `0x8E576B25103B2FD8`.
- `ForestView` (on the bootstrap `Terrain` object, added by setup with `Materials/Conifer.mat`,
  instancing on) rebuilds on `TerrainView.Built`: one runtime object per tree under a `Forest` child
  (`DontSave`), sharing six variant meshes and one material. Terrain + forest build ≈ 0.35 s.
- Batching (Step 2.7, `Core/Vegetation/ForestBatching.cs`): trees grouped by 500 m cell (4 × 4 over the
  map; 250 m and simpler trees far away since M13, see "Measuring, and what keeps many guests and trees fast"), then by variant, split at 1,023 instances → `TreeBatch` lists (default seed: 17,790 trees in 96
  draws). `ForestView` (default `ForestRenderMode.Instanced`) turns each into world matrices and bounds
  and submits them with `Graphics.RenderMeshInstanced` from `RenderPipelineManager.beginCameraRendering`
  for every game, scene-view and manual camera, with shadows; Unity culls each draw by its bounds. No
  scene objects. Without instancing support or with an instancing-off material it falls back to
  `PerTreeObjects` (Step 2.4's one object per tree), also kept for comparison. Instancing the trees as
  whole meshes was chosen over combining them: combined flat-shaded meshes would hold 3.2 M vertices
  (~90 MB). Home view, default seed (layout v2): draw calls 18,736 → 351, shadow casters 739 → 48,
  set-pass calls 217 → 210; triangles 3.56 M → 5.24 M because culling is per cell instead of per tree
  (layout v1 at Step 2.7: 8,262 → 348).

### Exclusion masks and starter sites (`Core/Spatial/ExclusionMask.cs`, `Core/Terrain/StarterSites.cs`)
- `ExclusionZone`: a named rectangle or straight corridor (segment + width, round ends), `Protected`
  (starter assets) or `Clearing` (cut land), with a feather width; `DistanceTo` is 0 inside (IEEE-exact).
  `ExclusionMask.TreeFactorAt(point, clearance)` = the smallest over zones of smoothstep(clearance,
  clearance + feather, distance): 0 inside a zone and within `ForestSettings.ExclusionClearanceMeters`
  (4 m, so no canopy overhangs it), 1 beyond the feather. `TryFindZone` reports protected zones first.
- `ForestLayout.Generate(..., exclusions)` multiplies the keep probability by the factor; the draws per
  cell are unchanged, so a mask only removes trees (unmasked forest and its golden value unchanged), and
  trees beyond every zone's clearance + feather are exactly the unmasked ones.
- `StarterSites.Plan(mountain)` (provisional defaults in `StarterSiteSettings`): the base pad (feather
  12 m); the level ground below it for the lot (`BaseGroundZone`, a clearing: free of trees, but runs, lifts and
  buildings may use it); the starter double chair's lift line, 20 m wide, straight north from the lower station center
  for 600 m (feather 6 m); the top station footprint 16 × 12 m with 8 m clearance (feather 10 m). Default
  seed: top at map (1,188, 986) m, 648.9 m, rise 225 m (seeds 1–10: 145–197 m). The top site is not
  levelled — that is construction (M4). The exact starter lift and runs come with Step 8.2.
- `ForestView` builds the mask from the starter sites (when the terrain came from the generator and
  `protectStarterSites` is on) plus `AddClearing` / `RemoveClearing` zones, which survive terrain rebuilds.
  Default seed (layout v2): 178 of 17,968 trees removed (17,790 left, checksum `0x09E89C8EED6197EE`,
  .NET 10 = Unity).
- The inspection panel shows "Land protected — <zone>", "cleared — <zone>" or "open" under the pointer.

### Sky, clouds, light and shadows (Step 2.6: `Shaders/SkyGradient.shader`, `Core/Sky`, `Runtime/Sky`, `Editor/Setup/SceneLook.cs`)
- Clear-day look per the art direction (D24, D26). `SceneLook` holds the values; setup applies them once,
  when the scene's skybox is not yet `Materials/Sky.mat`, so later edits in the scene survive reruns.
- Sky: `ChairliftCo/Sky Gradient` — pale horizon (0.78, 0.86, 0.96) to zenith blue (0.30, 0.52, 0.86),
  power 0.55; sun disc (1.4°) and soft glow around the main light; below the horizon the same pale haze
  colour, so the map's edge fades into the sky instead of a dark ground.
- Sun: warm white (1, 0.97, 0.92), intensity 1.05, 32° high from the east-south-east (Euler 32, −70; was
  45, −35 until the Step 5.2 art pass, D53), soft shadows at 0.8 strength. The low side sun rakes the snow
  relief in the home view. Setup moves a sun still at an earlier default (`SceneLook.PreviousSunEulers`)
  to the current one and leaves a hand-aimed sun alone. Ambient: trilight in pale blues (our shaders do not use it yet).
- Haze: only a faint linear fog from 2.5 to 9 km in the horizon colour — nothing over the map from the
  home view; it softens the far map edge and the clouds a little. Owner's choice: atmosphere comes from the
  sky and clouds, not fog.
- Shadows (PC quality, `Settings/PC_RPAsset.asset`): distance 50 m → 1,500 m, main-light map 2,048 →
  4,096, 4 cascades — trees now cast shadows across the mountain. The Mobile asset is unchanged.
- Snow retune (D24): snow (0.97, 0.98, 1.0), shade (0.56, 0.66, 0.88) on snow and trees, rock (0.37, 0.33,
  0.30) warm grey-brown, contrast 1.6. Shader defaults and `TerrainSnow.mat` / `Conifer.mat` changed alike.
- Clouds (`CloudGenerator`, cosmetic, `RandomStreams.Sky` = 6): 8 original low-poly fair-weather shapes —
  3–6 faceted, jittered lumps in a row on a shared flat base, 190–320 m long, ≤ 252 triangles; white on
  top, blue-grey underneath (vertex colours, `Materials/Cloud.mat` = faceted vertex colour with a light
  shade). `CloudLayout`: 16 clouds spread evenly round a ring 1.8–3.2 km from the map center (never over
  the map, whatever their size), base 750–1,250 m, scale 0.9–1.8, long axis along the ring. `CloudView`
  (on the `Sky` object) builds them at runtime (`DontSave`, no shadows) and drifts them round the ring at
  4 m/s. Camera far clip raised to 8 km. Overcast, rain and snow clouds come with the weather system.
- Not yet: land beyond the map (the 2 km square still ends in pale haze); post-processing.

### How the winter is drawn (M10 art: `Runtime/Winter`, `Shaders/Winter*.hlsl`; see `docs/M10_ART.md`)
- One component, `WinterStage`, reads `IMountainConditions` (D109) and drives the rest. It hands plain numbers to the shaders as globals; terrain,
  meshes and materials are never written. It moves and colors the scene's directional light and haze, and gives them back as they were when disabled.
- `Winter.hlsl` (light of the hour, lamps, thaw), `WinterGround.hlsl` (cover and seven surfaces) and `WinterSky.hlsl` are included by the existing
  shaders behind one test each: without the globals they draw what they drew before M10.
- What is baked from the snow is baked when `SnowVersion` changes; particles are computed from the vertex number in the shader, so there is no
  particle system, and a frame allocates nothing.

### Guest roster (`Core/Guests/GuestRoster.cs`, `Runtime/Simulation/ResortGuests.cs`)
- Step 5.1: `GuestRoster(seed, settings)` generates guests with `Generate(count)`: ids from 1, sequential and
  never reused (departed guests stay listed). Each guest's attributes come from its own sequence
  `DeterministicRandom.ForItem(seed, RandomStreams.Guests, id)`, so a guest is the same however the roster
  grows (`GuestRoster.Create(seed, id)` gives it directly); the jacket color comes from the cosmetic
  `RandomStreams.GuestLooks` stream the same way and never shifts simulation attributes.
- Step 6.1 (D61, `Core/Guests/GuestProfile.cs`, `GuestMix.cs`): `GuestRosterSettings.Profiles` lists the
  kinds of visitor (`GuestProfileKind`: first-timer, day visitor, passholder, enthusiast) with a weight
  and their distributions. A guest's sequence picks its profile first, then from that profile: skill
  (weights), equipment (snowboard share), `Admission` (day ticket or season pass, share), `OwnsGear`
  (share; `NeedsRental` otherwise), `Budget` (whole dollars for the day: triangular between the profile's
  bounds, rounded to $5), `PatienceSeconds` (longest acceptable queue wait, even, whole seconds, for 6.5)
  and `Variety` (0–1, value of runs not yet done today, even, for 6.4). Defaults (`GuestProfile.Defaults`):

  | Profile | Weight | Skill B/I/A/E | Snowboard | Pass | Own gear | Budget | Patience | Variety |
  |---|---|---|---|---|---|---|---|---|
  | First-timer | 0.20 | 85/15/0/0 % | 35 % | 0 % | 5 % | $90–180 | 6–15 min | 0.0–0.2 |
  | Day visitor | 0.35 | 15/55/25/5 % | 30 % | 5 % | 55 % | $70–160 | 5–12 min | 0.2–0.5 |
  | Passholder | 0.30 | 5/40/40/15 % | 30 % | 95 % | 95 % | $10–50 | 3–8 min | 0.3–0.7 |
  | Enthusiast | 0.15 | 0/10/50/40 % | 25 % | 50 % | 95 % | $60–140 | 4–10 min | 0.6–1.0 |

  Overall about 24/36/28/12 % beginner to expert. Settings are validated (`GuestProfile.ValidateSet`: at
  least one profile, each kind once, shares in 0–1, min ≤ max). `GuestMix.Of(guests)` (`roster.Mix()`)
  counts profiles × skills, passes, renters and $50 budget bands and gives budget quantiles; the panel
  shows its profile, budget and budget-band lines under the skill mix, and `Table()` prints the whole
  breakdown for logs. The visit history (6.4) and hunger, energy and requests (6.6, see Guest needs and
  requests) change during the day; starting hunger and energy come from their own `RandomStreams.GuestNeeds`
  stream, so they never shift the other attributes or `Checksum()`.
- Every guest is in exactly one `GuestState` (Expected, Walking, Queueing, Riding, Skiing, InService,
  Departed); only `SetState` changes it and keeps a count per state, so totals cannot drift
  (`RecountStates` checks them); a departed guest stays departed. `Checksum()` hashes ids and attributes.
- `ResortGuests` on SimulationRoot creates the roster on first use from the linked terrain's seed with 100
  expected guests, the day's potential visitors (`Settings` sets what they are drawn from; fixture until demand, M8); the panel shows "Guests    100 · 100 expected · 0 at the
  resort · 0 departed" and the skill/equipment mix. Setup adds it and links terrain and panel.

### Guest movement (`Core/Guests/GuestRoute.cs`, `GuestMovement.cs`, `Runtime/Guests/GuestTraffic.cs`)
- Step 5.3 (D54): `GuestRoute` is a map polyline with cumulative horizontal distance (repeated points
  dropped): `Sample(d)` gives point, unit direction, heading (clockwise from north) and segment, clamped
  to the ends; `TurnRadiusAt(d)` is the signed radius from the heading change over ± 4 m (positive right,
  infinite on straights). `FromTrail` follows a built trail's centerline start to end.
- `GuestMovement(tickSeconds)` holds every moving guest (sorted by id): `Begin(id, route, speed, start)`,
  `Tick()` adds speed × tick to each distance, clamps at the end and reports arrivals in id order with
  the exact arrival time (tick start + remaining / speed), then drops them; `Stop`, `StopWhere`,
  `SetSpeed`. The distance before the tick is kept, and `InterpolatedDistance(alpha)` draws between ticks
  with `SimulationClock.InterpolationAlpha`. Because it advances only on clock ticks, positions and
  arrivals depend on the tick count alone, not on frame rate or clock speed.
- `GuestTraffic` (on SimulationRoot, after the clock driver: execution order 50) runs the clock's ticks
  of the frame: departures, then movement, then arrivals. Each built trail gets a route (rebuilt when
  trails change; guests on a removed trail go back to Expected); the next expected guest (lowest id)
  leaves the top of a trail every 4 s while fewer than 12 are on it, at 8 m/s, and is `Skiing` in the
  roster; at the bottom it returns to Expected (development loop while no lift is built; with lifts,
  guests queue, ride and descend, see "Lift queues, riding and descents"). `DrawFrame(alpha)` places each figure on the trail surface (terrain height +
  8 cm), heading along the route, pitched by the descent over ± 2 m and leaning by `GuestLean` from speed
  and turn radius. The panel shows "Skiing    N guests on M trails · K runs finished". Setup adds and
  links it (clock, roster, trail tool, terrain, the conifer material shared with chairs).
- Turns (Step 5.4, D55, `Core/Guests/GuestTurns.cs`): each guest's line is a sideways offset from the
  centerline, offset(s) = e(s) · (c + A · ((1 − w) sin(k₁ s + φ₁) + w sin(k₂ s + φ₂))): a preferred
  lane c, a main turn (wavelength 24–56 m × skill factor: beginner 1.3, intermediate 1, advanced 0.85,
  expert 0.72) and a slow drift (2.5–4× longer, weight ≤ 0.35), eased in from the top and out to the
  centerline at the bottom with smootherstep over max(15 m, ¾ wavelength, √(23.1 |c| R)). Bounds:
  |c| + A ≤ half the trail width − 1.2 m (`GuestRoute.WidthMeters` from the trail), so the line never
  comes closer than 1.2 m to the edge; A · ((1 − w) k₁² + w k₂²) ≤ 1 / 9 m, so no turn is tighter than
  9 m radius away from the ends. Seeded per guest (`RandomStreams.GuestTurns` = 8, same draws on any
  width). Positions offset along `GuestRoute.SmoothDirection` (the ± 1 m chord), so polyline corners do
  not make guests jump. `GuestMovement` advances the centerline by speed / stretch, where stretch is the
  ground length of the guest's own line per meter of centerline (± 0.5 m, taken at the tick's midpoint),
  so guests cover their speed in ground on any line; poses use the line's heading, descent and
  three-point radius. `GuestTraffic.TurnsEnabled` (default on) switches back to the centerline.
- Speed (Step 5.5, D56, `Core/Guests/GuestPace.cs`): routes built with the terrain carry the ground
  elevation at each centerline point (`GuestRoute.FromTrail(trail, query)`, `ElevationAt`, `PitchAt` = drop
  over a 10 m window, positive downhill). A guest's line pitch is the route pitch flattened by its turns'
  stretch, atan(tan p / stretch), so swinging wide is slower. Target speed = min + (max − min) · x^0.5 with
  x = (line pitch − 2°) / (full-speed pitch − 2°) clamped to [0, 1]: flat and uphill give the minimum (never
  stopping), steeper than the full-speed pitch holds the maximum. Limits by skill (min–max m/s, full-speed
  pitch): beginner 1.5–6.5 at 12°, intermediate 2–10 at 18°, advanced 2.5–13 at 24°, expert 3–16 at 30°;
  each guest's maximum is a seeded 80–100 % share of its skill's (`RandomStreams.GuestSpeed` = 9). Each tick
  `GuestMovement` first moves the speed toward the target (+1.2 m/s² speeding up, −2.5 m/s² braking, always
  inside the guest's [min, max]), then moves at that speed for the tick. Guests leave the top at their
  minimum. `GuestTraffic.SpeedByTerrain` (default on) switches back to one fixed speed; the panel's skiing
  line ends with the mean speed in km/h.
- Spacing (Step 5.6, D57, `Core/Guests/GuestSpacing.cs`): on map positions, so guests on different routes
  that share snow (a merge) keep apart too. Guest B is in A's way when it is ahead along A's direction,
  within A's lookahead (3 m + speed × 1.2 s, at most 24 m) and less than
  2 m to the side; A's speed for the tick is then held to B's speed + (gap − 3 m) / 1.2 s, never below a
  1 m/s floor (nobody stops, so queues drain). When each is in the other's way (converging at a merge), only
  the one further behind gives way. A guest held behind one slower than it would like to go (by 0.5 m/s)
  steps sideways away from it at 1.2 m/s (toward the middle when exactly behind) and drifts back at 0.4 m/s
  once clear; the shift adds to its turns' offset, clamped inside the trail (`GuestTurns.PointOn(route, s,
  shift)`, `GuestProgress.InterpolatedPoint`). Limits come from everyone's state at the tick's start, so
  the result does not depend on processing order. Giving way may go below the skill minimum of 5.5 (down
  to the floor); free skiing stays within it. `GuestMovement.Spacing` (null = off),
  `GuestTraffic.SpacingEnabled` (default on); the panel line counts guests giving way.

### Lift queues, riding and descents (Steps 5.7–5.9: `Core/Lifts/LiftQueue.cs`, `LiftOperation.cs`, `Core/Guests/GuestDescent.cs`, `Runtime/Guests/GuestTraffic.cs`)
- `LiftQueue` (on every `LiftOperation`): first in, first out; a guest is in it at most once; join time
  kept, waits of everyone who boarded summed (mean, longest); `Leave` for closures (6.8), `Clear` on removal.
- Boarding (D59): with `LiftOperation.Riders` (an `ILiftRiders` listener) set, each chair passing the load
  point while open takes guests from the front of the queue into its empty seats, seat 0 first, at most one
  guest per seat (`GuestOnSeat`, `TryFindRider`); the listener hears every `Boarded` and `Unloaded`
  (`LiftRider`: guest, exact pass time, chair, seat). Closing stops boarding, the queue waits; riders still
  unload and are heard.
- Descents: since Step 6.4 (D64, replacing the 5.9 seeded draw of D60) the guest chooses a way down
  (`RunChooser`, see "Run choice") and `GuestDescents.FromOption` turns it into legs, one per stretch of a
  trail, ending at the destination lift's queue (null lift at the base). The route is one polyline: unload anchor, exit anchor, each trail piece, then the next lift's entry
  anchor; ground elevation at every point; turns bounded by the narrowest trail.
- `GuestTraffic` with a lift tool and at least one lift: each tick, every lift runs to the tick's end (on
  the clock's time), the next expected guest appears at the base (one per `DepartureSpacingSeconds` divided
  by the open lifts with a way down, development arrivals) and chooses a lift (Step 6.5, see "Lift choice and
  waits"), guests move, and arrivals at the end of a route (a descent or a walk) are taken in order of exact
  time, then guest id. At the end of a descent the guest chooses the lift to queue for next from where it
  stands; walking there sets Walking, joining a queue sets Queueing. Boarding sets Riding, unloading
  starts the descent (Skiing). Lifts advanced by the lift tool each frame to the interpolated time see the
  same queues, so results do not depend on the frame rate (tested at 30 and 144 fps). Queued guests stand
  in lanes of 8 at 1.1 m back from the entry anchor, switching back away from the station at 1.4 m; riders
  are drawn by the lift's rider meshes. Removing a lift sends its queue back to the expected pool;
  removing a trail ends the descents over it; a guest walking to a lift that closed or went chooses again
  from its bottom station (back to the expected pool when nothing is left). `LiftStatusLine()`: "Lifts     12
  queueing · 20 riding · 37 loops · mean wait 34 s". Without lifts, the 5.3 trail loop runs as before.

### Resort graph (Step 6.2: `Core/Routing/ResortGraph.cs`)
- D62: `ResortGraph.Build(trails, lifts, basePad, settings)` turns the built network into directed edges.
  Nodes (`ResortNode`): the base (node 0, the base pad's center), each lift's bottom and top station, a
  junction for every place inside a trail where another trail starts (fork) or ends (merge), each protected
  station site that a trail touches (one node per site name; the base pad is the base), and an open node
  for each trail end on open terrain. Edges (`ResortEdge`): one `Lift` edge per lift, bottom to top; `Trail`
  pieces along each trail, top to bottom, from its start's node through its junctions (by distance) to its
  end's node, with `FromMeters`/`ToMeters` along the centerline; `Walk` edges both ways between the base and
  every lift bottom within `BaseWalkMeters` (100 m since Step 6.5a, D66; 400 m before) of the base pad or on
  it, and between stations of different lifts within `StationWalkMeters` (60 m) not already joined through
  the base. A connector trail (Step 6.5a) starts at a lift's bottom-station node instead of a top.
- A junction at a trail's very start or end is that end's own node, so chains of forks at a start resolve to
  one place and no piece has zero length. Trails meet only through `TrailEnd` junctions: two trails that
  merely cross share no node, so no route turns from one to the other.
- Built in a stable order (base, lifts by id, junctions by trail id and distance, then end nodes), so the same
  resort gives the same graph. `OutOf`/`Into` per node, `LiftBottom`/`LiftTop(liftId)`, `PiecesOf(trailId)`,
  `SummaryLine()` ("Network   29 places · 5 lifts up · 43 trail pieces · 6 walks · 0 open ends" on the
  demo since its connectors, Step 6.5a). The panel shows that line, rebuilding the graph only when trail or lift counts or next ids change.
- Reach and routes (Step 6.3, D63, `Core/Routing/ResortRoutes.cs`): `ResortReach.Of(graph, start, goal,
  allowed)` (`FromBase` for a visit) spreads forward from the start and backward from the goal over the edges
  the filter allows; `Reaches(node)`, `Returns(node)`, `Stranded()` (reachable, no way back). `Issues(trails,
  lifts)` lists, lifts then trails by id, each one the filter allows that is `Unreachable` from the start or
  has `NoWayBack` from its end, with the disconnected exit as `Place` and a reason: "ends on open terrain",
  "ends at the Starter top station, which has no lift", "joins Birch Run, which leads nowhere back", "has no
  run from its top station", "has no way back to the base from its top". A lift or trail the filter leaves
  out (closed, too hard) is not reported itself, only what it cuts off. `SummaryLine` gives "Routes    from
  the base: 5 lifts and 24 trails, all lead back" or "Routes    1 cut off: Lift 5 has no run from its top
  station" (panel, under the network line, with open lifts only).
- `ResortPaths.Shortest(graph, from, to, allowed, cost)`: Dijkstra, cost in meters unless given (negative costs
  refused), ties by node index, null when there is no route; `ResortPath.Describe` reads "walk to Lift 2
  bottom station → ride Lift 2 → ski Westward → walk to Base". Filters: `OpenLifts(lifts)` (lift edges of open
  lifts only), `TrailsUpTo(trails, level)` (trail edges rated that level or easier), `Both(a, b)`.
- Not yet used by guests: 5.9 descents still walk the trail ends themselves; run choice (6.4) moves onto
  the graph.

### Run choice (Step 6.4: `Core/Routing/RunChoice.cs`, `Core/Guests/GuestHistory.cs`)
- D64: `SkillComfort.Hardest(skill)`: beginners ski green, intermediates up to blue, advanced up to black,
  experts anything. `Preference(skill, level)` (green, blue, black, double black): beginner 1/0/0/0,
  intermediate 0.6/1/0/0, advanced 0.3/0.8/1/0, expert 0.15/0.5/0.9/1.
- `RunOptions.From(graph, start, trails)`: every way down from a place along trail edges, depth first by
  edge index, each ending at a lift's bottom station or the base (ways into open terrain or a station site
  without a lift are not options); at most 256 options of 64 pieces. `RunOption`: pieces, piece levels,
  destination, `Hardest` (and its first trail), trail ids, meters, `Describe` ("Ridgeline → Cascade → Pine
  Hollow to Lift 1 bottom station"). The demo has 2, 22, 10, 2 and 2 ways down from Lifts 1–5.
- `RunChooser.Choose(guest, options, seed, decision, from)`: an option with a run harder than the guest's
  skill is rejected ("too hard: black on Headwall"); the others score preference (length-weighted liking)
  + 0.6 × variety × novelty (share of meters on trails not skied today) + 0.3 × a draw from
  `RandomStreams.GuestRoutes` per guest and decision (drawn for every option in order, so the draws never
  depend on which are suitable); the highest wins, ties to the earlier option. With nothing suitable the
  guest takes the easiest way (lowest hardest level, then fewest meters at it, then shortest) and the choice
  is `Forced`. `RunChoice` keeps every option's score or rejection, the chosen one and `Describe` ("…
  (best of 9 suitable; 4 too hard)") for the guest inspector (6.9).
- `Guest.History` (`GuestHistory`): runs per trail (each trail once per descent), descents, forced descents
  and the last choice. `GuestTraffic` lists the options from each lift top once per graph
  (`OptionsFromTop`, graph from a `ResortGraphCache` shared with the panel), chooses at unloading
  (`ChosenDescents`, `ForcedDescents`, `LastChoice`) and shows "Runs      630 chosen · 0 forced · last: guest
  49 (intermediate) Easy Street to Lift 4 bottom station (best of 2 suitable)" in the panel.
- `RunChooser.Appeal(guest, option)` (preference + 0.6 × variety × novelty, no draw), `Rejection` and
  `Easiest` are shared with the lift choice (6.5). The run choice itself ignores where the run ends and how
  long it is; the lift choice at its bottom weighs walks, waits and lengths. Needs (6.6) are not in either
  score yet.

### Lift choice and waits (Step 6.5: `Core/Routing/LiftChoice.cs`)
- D65: `LiftWaits.Seconds(ahead, seats, dispatchSeconds, arriveInSeconds)`: standing in line now, a guest with
  `ahead` guests in front boards the (⌊ahead / seats⌋ + 1)-th chair, the first half a headway away on
  average, every seat filled while anyone waits; chairs passing while the guest is on the way take those in
  front; never less than half a headway (empty quad, 6 s headway: 3 s; 40 in front: 63 s; 40 in front after a
  30 s walk: 33 s). `Label` gives "~45 s", "~4 min", "~1 h 05 min".
- `LiftCandidate`: a lift's id and name, meters on foot to its queue (0 when the guest stands there), open or
  not, guests in line, guests heading there who arrive first, seats per chair, dispatch interval, ride
  seconds and the ways down from its top; `WaitSeconds` after the walk (infinite while not boarding).
- `LiftChooser.Choose(guest, candidates, seed, decision, from)`: a lift is rejected when it is "closed", has
  "no way down from the top" or "nothing suitable from the top: black on Cliffs", and "too long: ~6 min wait
  (patience ~4 min)" when the wait after the walk is beyond the guest's patience (6.1). For each way down the
  guest can ski, rate = appeal × meters / (walk + wait + ride + meters at the guest's planning speed, 0.6 of
  its skill's top speed); the best way sets the lift's rate (enjoyed meters per second of the round); score
  = rate × (1 + 0.1 × a draw from `RandomStreams.GuestLiftChoices` per guest and decision, one per candidate in
  order). The highest-scoring lift wins; when every lift the guest can ski from is too long it takes the best
  of those and the choice is `Impatient` (a deduction for 6.7). `LiftChoice` keeps every option (rate, round
  seconds, best way down or rejection), `Here` (the lift at the decision point) and `Describe()`: "Lift 2:
  walk 337 m · ~3 s wait · 2263 m run (best of 5 lifts; here ~10 min)" or "nowhere to go: Lift 1 closed; …".
- How a guest gets to a lift's queue is a `LiftApproach` (Step 6.5a replaced the 6.5 walks): see "Connector
  trails" below. Walking speed 1.3 m/s.
- `GuestTraffic.ChooseLift(guest, from, dropOff)` builds the candidates — every lift the guest can get to on
  foot or along connectors it can ski (`ApproachesFrom`, cached per graph and skill), with
  `HeadingTo(lift, approachSeconds)`: guests skiing a descent that ends there or on their way there who arrive
  first at their current speed — and chooses without changing anything; `GuestHistory.Record(LiftChoice)`
  counts lift choices, choices that left the lift here, impatient choices and meters walked. A chosen lift
  elsewhere is reached by a trip of walk and ski legs (below). Without walks from the base (no starter pad),
  arrivals are dropped off at the lift they choose. Panel: "Waits     Lift 1 ~45 s (12 in line) · Lift 2 ~3 s · …" (a guest joining now) and "Lift picks
  626 · 140 for another lift · 0 over patience · 3 walking · 188 by connector · last: guest 44 (advanced,
  patience 5 min) Lift 2: walk 158 m, ski Express Link 112 m · ~3 s wait · 2263 m run (best of 5 lifts)".
- Not yet: closures that empty a queue (6.8), needs (6.6), and waits measured from the queue history next to
  the estimates (11.5).

### Connector trails (Step 6.5a, owner 2026-12-27: `Core/Trails/BuiltTrail.cs`, `Core/Routing/LiftChoice.cs`, `Runtime/Guests/GuestTraffic.cs`)
- D66: a trail may start at a lift's bottom station: the trail tool resolves a draft's first point within
  40 m (15 m until D121) of a bottom-station footprint (and of no top station) to that station, and `BuiltTrail.IsConnector` is
  true for such a trail. It is built, rated, priced and named like any trail, runs one way downhill, and must
  end at a different lift's bottom station or on another trail ("a connector leads to another lift — end it
  at a different lift's bottom station" otherwise). In the graph it is a trail edge out of the bottom-station
  node. Automatic base walks now reach only lift bottoms within 100 m of the base pad (station walks stay at
  60 m), so lifts farther out need a connector, as at a real base area.
- `LiftApproaches.From(graph, from, trails, skill)`: for every lift bottom, the quickest way from `from` without
  riding, over walk edges (1.3 m/s) and trail pieces the skill may ski (`SkillComfort.CanSki`) at
  `LiftChooser.SkiSpeed(skill, trail)`: by the trail's average pitch, the skill's slowest (skating) speed on a
  flat connector, rising like `GuestPace.TargetSpeed` toward 0.9 of its top speed; the planning speed without
  a profile. `LiftApproach`: the path, meters walked and skied,
  ski seconds, `Seconds`, trail ids and a note ("walk 158 m, ski Express Link 112 m"; null when the guest is
  at the lift). A lift whose bottom is `from` has a way with no edges.
- `LiftCandidate` takes the approach's path, ski seconds and note: `ApproachSeconds` = walk + ski seconds is
  the time to the queue in the wait estimate and the round time; `Describe` uses the note ("Lift 3: ski
  Ridge Link 122 m · ~3 s wait · 1147 m run (…)").
- Trips (`GuestTraffic`): the chosen approach becomes legs, each run of walk edges one straight-line walk
  (state Walking, 1.3 m/s, no turns) and each run of trail edges one route along those trails built like a
  descent (`GuestDescents.LegsOf`/`RouteThrough`, state Skiing, the guest's own turns and pace); the last leg
  ends at the lift's entry anchor, legs under 1 m are skipped. The guest joins the queue after the last leg
  (or chooses again from that bottom station if the lift stopped boarding or was removed); a connector leg
  is not a run (`CompletedRuns`, `RunsOn` unchanged). Removing a connector stops the trips that ski it and
  returns those guests to the expected pool. `TripCount`, `WalkingCount`, `TripTo(route)`, `IsWalk(route)`,
  `ConnectorTrips`.
- Not yet: connectors drawn differently from runs on the map or the signs, walking paths (7.3), and choosing
  a connector by preference rather than time.

### Lift wait boards and spreading guests (Step 6.5b, owner 2026-12-27: `Runtime/Guests/LiftWaitBoards.cs`, `Core/Routing/LiftChoice.cs`)
- `LiftWaitBoards`: a dark board on two posts behind each lift's bottom station (3 m clear of the footprint,
  away from the cable, across the station from the queue entry), facing down the lift line, with the lift's
  name in white and the wait for a guest joining now in amber: "Wait < 1 min", "Wait ~4 min" (whole minutes),
  "Wait ~1 h 05 min", or the state of a lift not boarding ("Closed", "Closing"). `GuestTraffic.DrawFrame` brings
  them up to date every frame (`WaitBoardsEnabled`, on by default): boards appear with new lifts, go with removed
  ones, and are relettered only when the text changes. Lettering comes from `SignLettering`, the glyph-quad code
  the trail signs use (extracted from `TrailSigns`, unchanged output), with the trail tool's sign text material.
  The panel's "Waits" line stays for exact seconds.
- D67: lift novelty. `GuestHistory.ChoicesOf(liftId)` counts the lifts chosen today;
  `LiftChooser.LiftNovelty(guest, liftId)` = 1 − that lift's share of the guest's choices (1 before the first).
  The score is rate × (1 + 1.5 × variety × novelty) × (1 + 0.1 × draw): a guest who likes variety rates a lift
  it has not ridden today up to 2.5 times one it rode every time, a loyal guest keeps to its best lift, and a
  new guest is unaffected (every lift equally new), so the 6.5 comparisons stand. `LiftOptionScore.LiftNovelty`.
- Beginner lifts: `LiftChooser.IsBeginnerLift(waysDown)` (ways down, every one green). A guest above beginner
  rejects such a lift with "a beginner lift (green runs only)" while another lift suits it; with only green lifts,
  or every other line beyond its patience, it takes one after all. `LiftOptionScore.BeginnerLift`.

### Guest needs and requests (Step 6.6: `Core/Guests/GuestNeeds.cs`, `Runtime/Guests/GuestTraffic.cs`)
- D68: every guest has `Needs` (`GuestNeeds`): `Hunger` 0–1 (starts 0–0.3) and `Energy` 0–1 (starts 0.85–1.0),
  drawn per guest from `RandomStreams.GuestNeeds`. They change only while the guest is at the resort, by state,
  per hour (`GuestNeedsSettings`, a starting set):

  | State | Hunger | Energy |
  |---|---|---|
  | Skiing | +0.10 + 0.08 | −0.30 × effort (beginner 1.3, intermediate 1.1, advanced 1.0, expert 0.9) |
  | Walking | +0.10 + 0.08 | −0.25 |
  | Queueing | +0.10 | 0 |
  | Riding | +0.10 | +0.06 |
  | In service (M7) | +0.10 | +0.40 |

- Requests (`GuestRequest`: kind, simulation time, intended dollars, status). On the first tick at the resort a
  day-ticket guest asks for a ticket ($75) and a guest without gear for a rental ($40); once a day, so the
  development loop's re-arrivals ask for nothing. A meal ($20) is wanted when hunger reaches 0.65 (or, since the 7.8
  balancing, from the guest's own lunchtime once hunger reaches 0.30 if it has not eaten yet; see D82) and a rest
  ($0) when energy falls to 0.30; a want is made once and re-arms only after the need falls back 0.15 past its
  threshold (after eating or resting, M7). A request whose price the rest of the budget does not cover is
  marked `OverBudget` and not counted, so `IntendedSpend` (the sum of pending requests) never exceeds `Budget`.
  Nothing is charged: requests stay `Pending` until the services of M7 fulfil them and charge once, then.
- `GuestTraffic` advances every guest's needs at the end of each tick (after arrivals, in id order) and logs the
  requests in the order made (`Requests`, `RequestCount`, `IntendedDollars`). The panel's "Needs" line shows the
  mean hunger and energy of the guests at the resort, how many are hungry or tired, the requests and intended
  dollars by kind, those over budget, and "nothing charged". `GuestNeeds.Describe()` gives one guest's line for
  the inspector (6.9).
- Choices do not weigh needs yet: there is nowhere to eat or rest until M7. Satisfaction (6.7) and exits (6.8)
  read them.

### Guest satisfaction (Step 6.7: `Core/Guests/GuestSatisfaction.cs`, `Runtime/Guests/GuestTraffic.cs`)
- D69: every guest has `Satisfaction` (`GuestSatisfaction`), 0–100, starting at 70. Each experience adds a
  `SatisfactionEvent` (driver, points, simulation time, reason), so the score is always the start plus the
  events (clamped to 0–100) and every deduction says what happened. Drivers and rules (`SatisfactionSettings`,
  a starting set):

  | Driver | When | Points |
  |---|---|---|
  | Runs | a descent finished | +2 × 0.9^(runs before) × (0.5 + 0.5 × liking): at most +20 a day |
  | New runs | the same, by the share of its meters new today | +1 × variety × new share |
  | Waits | boarding, wait beyond comfort (half the guest's patience) | −1 per minute beyond, at most −8 |
  | Impatience | queueing although every line was beyond patience | −2 |
  | Walks | setting off on a walk longer than 250 m | −1 per 100 m beyond, at most −3 |
  | Forced runs | a way down above the guest's skill (nothing suitable) | −6 |
  | Hunger, fatigue | every 30 min hungry (or tired) with nowhere to eat (or rest) | −2 |
  | Over budget | a want the rest of the budget does not cover | −3 |
  | No way down | unloading at a top station with no way down | −10 |

  Reasons read "waited 9 min for Lift 2 (comfortable up to 3 min)", "walked 420 m to Lift 3 (fine up to 250 m)",
  "hungry for 1 h 00 min with nowhere to eat", "could not afford a meal ($20; $5 left)", "forced down Headwall to
  the base: too hard for an intermediate, nothing suitable". `Total(driver)`, `Count(driver)`, `MainDeduction`
  (the driver that took the most: the departure reason of 6.8) and `Explain()` ("81 · start 70 · runs +14.2 ·
  waits −2.0 (1) · hunger −4.0 (2)") summarize a guest.
- `GuestTraffic` records the events where they happen: the wait at boarding (from the time the guest joined that
  queue), impatience and walks at the lift choice, forced runs and no way down at the top station, runs at the end
  of a descent (from the run choice's liking and novelty), unaffordable wants and time hungry or tired with the
  needs each tick. The panel's "Mood" line shows the mean of the guests at the resort, how many are below 50, and
  each driver's total over every guest who arrived.

### Arrivals, closures and exits (Step 6.8: `Core/Guests/ResortDay.cs`, `Runtime/Guests/GuestTraffic.cs`)
- D70: the operating day (`ResortDaySettings`, a fixture): the clock's 0 is opening, 9:00; the day ends at 16:00
  (`CloseSeconds`); `TimeOfDay` gives "11:42". Each guest has an `ArrivalSeconds`, drawn from its own sequence of
  `RandomStreams.GuestArrivals` within the bands of `GuestArrivalSettings`: 40 % in the first hour, 30 % the next,
  15 % the third, 15 % until 13:30.
- `GuestTraffic.TimedArrivals` (on by default; the older demo tests turn it off for the development loop):
  - Arrival: every expected guest whose time has come, in arrival order, is admitted if it can afford admission
    (`ResortDaySettings.Unaffordable`: a day guest the ticket, and a rental without gear) and some lift it can ski
    from is open; it then chooses a lift from the base as in 6.5. Otherwise it is turned away with the reason
    ("cannot afford a ticket and a rental ($115; budget $90)", "nothing to ski (…)").
  - Exits: wherever a guest would choose a lift (end of a descent, a trip to a lift that closed, a drained queue),
    it goes home instead once the day is over, its energy is at 15 % or below, or its satisfaction is below 40
    (`LeavingReason`), or when no lift suits it. Going home: depart at the base; else walk and ski there
    (`LiftApproaches.ToBase`, the same walks and skiable trails as the approaches); else ride the open lift with the
    quickest way home it can ski (`HomeOptions`: ways down to the base or to a lift bottom with a way to the base)
    and take that way down at the top; else staff bring it back (a recovery, an unresolved route, logged with where:
    −10 satisfaction). A guest decided to leave keeps its reason; a leaving guest who unloads takes a way home.
  - Closures: a lift that is closing or closed has its queue drained at the next tick, in queue order — each guest
    taken out once, with "Lift 2 closed while it queued (after 3 min)" (−4) — and chooses again from that bottom
    station (or goes home). Riders aboard ride on and unload as usual (the lift is Closed once its chairs are empty);
    nobody joins a lift that is not open. A guest walking to a lift that closed chooses again on arrival (−4). A lift
    removed with a line sends its guests on as if from the base; a removed trail under a guest is a recovery.
  - Departures (`GuestDeparture`): when, how (turned away, left, recovered), the main reason, where (recoveries),
    satisfaction, intended spend, runs, time waited (`GuestHistory.WaitedSeconds`) and the driver that took the most.
    `Account()` (`GuestAccount`) counts every guest once: expected, at the resort, turned away, left, recovered.
- Panel: "Day       11:42 (lifts 9:00–16:00) · 62 arrived · 8 turned away · 3 left · 0 recovered · 54 here · 30
  expected · last: guest 12 left at 11:40: exhausted (energy 14 %) · satisfaction 78 · …".

### Guest inspector (Step 6.9: `Core/Guests/GuestInspection.cs`, `Runtime/Guests/GuestTraffic.cs`, `Runtime/Inspection/TerrainInspectionPanel.cs`)
- `GuestTraffic.InspectGuest(id)` gives the inspector's lines:
  - who the guest is (`GuestInspection.Profile`);
  - "Now" and "Heading" (`Whereabouts`): queueing for a lift (place, time joined) → its top station; riding → its top
    station; skiing a run (share done) → where the run ends; walking or skiing to a lift → its queue; going home →
    the base; expected (arrival time) → the base; gone → its departure line;
  - "Leaving" with the reason when it is heading home;
  - "Decided": the last decision (`GuestHistory.LastDecision`) with every alternative it weighed, the one taken first
    (✓), the others by score (·) or rejected with the reason (✗), at most six and "… and N more"
    (`GuestInspection.LiftAlternatives`, `RunAlternatives`); "Before": the other kind of decision, in one line;
  - "Needs" (6.6) and "Mood" (6.7), with the three latest deductions and their reasons.
- `PositionOf(id)` (on its line, or its place in a queue) and `NearestGuest(point, meters)` find guests on the map.
  The panel selects a guest with [G] (nearest the pointer within 25 m), [,] and [.] or ◀ ▶ (previous or next guest at
  the resort by id), and shows the inspector in a box beside it (`GuestArea`) until closed.

### Facility footprints (Step 7.1: `Core/Buildings`, `Core/Spatial/OrientedRect.cs`, `Runtime/Construction/FacilityPlacementTool.cs`, `FacilityFootprintView.cs`)
- `FacilityCatalog` (Core): the facilities in the order [C] cycles through them, each a `FacilitySpec` (width along the
  entrance side × depth, entrance width, approach depth, services in words). The lodge and the lot have the sizes
  reserved at the base (Step 1.5; the lot very large since D75); the others are provisional defaults:

  | Facility | Footprint | Entrance | Approach | Services |
  |---|---|---|---|---|
  | Lodge | 32 × 20 m | 6 m | 8 m | ticket window · rental desk · kitchen · dining room |
  | Ticket office | 8 × 6 m | 3 m | 6 m | ticket windows |
  | Rental shop | 16 × 12 m | 4 m | 6 m | rental counter and racks |
  | Restaurant | 24 × 16 m | 4 m | 8 m | kitchen · dining room |
  | Parking lot | 80 × 180 m | 12 m | 6 m | car spaces (400); guests walk out through the gate |

- `FacilityFootprint`: spec, center and facing — the compass bearing the entrance looks along (0° north, 90° east),
  normalized to [0, 360). `Body` is an `OrientedRect` (depth along the facing, width across); the entrance is the middle
  of the front side (`Entrance`, `EntranceEnd(±1)`); `Approach` is the strip straight out in front of it (the entrance
  plus 1 m each side, the spec's approach deep) and `ApproachPoint` its far end. `Rotated(steps)` turns about the center
  in 15° steps; `InsideMap` needs body and approach on the map. `OrientedRect` (Core/Spatial) is a general turned
  rectangle: corners, containment, distance, inside-map and overlap by separating axes (touching is not overlap).
- `FacilityPlan`: the placed footprints (`FacilitySite`: id, name, footprint) in placing order. Ids are never reused;
  names count each kind ("Lodge 1", "Lodge 2") and are not reused either. `FacilityDraft`: the kind and facing the
  next click places, kept between placements; starts with the lodge facing south. `At(center, baseSite)` gives the
  footprint: a parking lot whose center is inside the place reserved for it takes exactly that place, its gate toward the
  lodge (east), so the player need not line up 180 m by hand.
- `FacilityAccess.For(footprint, query, target)` → `FacilityAccessReport` for the preview: ground at the entrance
  and at the approach's far end, the approach grade, and the straight way from the approach to the target (the base
  pad's center): meters, height difference, and the angle between the facing and the way to the target (the entrance
  "faces it" within 90°). Nothing here refuses a placement.
- Runtime: `FacilityPlacementTool` on the terrain object beside the trail and lift tools (one construction tool at a
  time; each ends the others and picking pauses while one is on). [B] toggles it ([F] tilts the camera), [C] the next
  facility (Shift+C back), [ and ] turn the footprint 15°, a click places it, Backspace removes the latest, Esc leaves.
  Since Step 7.2 every candidate is checked (next section); in 7.1 the only refusal was leaving the map. Since D75
  buildings stand on placed footprints ("Facility buildings" below); the outlines show only while the tool is on, and both
  are cleared when the terrain is rebuilt. `FacilityFootprintView` drapes each outline on the ground
  in its kind's color (lodge orange, ticket office yellow, rental shop violet, restaurant pink, lot blue-grey), the
  entrance as a bold white bar with an arrow out across the approach, and the approach as a thinner outline; the
  candidate is faint (red when it would leave the map) and draws its way to the base (cyan when the entrance faces the
  base, amber when it faces away). The panel adds "facility [B]" to the mode line and, while the tool is on, the
  status, kind, access and placed lines.
- Setup adds the tool to both scenes' terrain object and links it to the terrain, camera, panel, picking mode and the
  pick-marker material, and the panel back to it.

### Facility placement check (Step 7.2: `Core/Buildings/FacilityPlacementCheck.cs`)
- `FacilityPlacementCheck.Check(footprint, query, baseTarget, plan, lifts, trails, mask, starter, settings)` →
  `FacilityPlacementReport`: the access report (7.1), the lowest and highest ground under the body (a grid at most
  2 m apart), whether it stands on the base pad, and every `FacilityIssue` (severity, stable code, message), errors
  first, then warnings, then context. `HasErrors`, `FirstError` and `Has(code)` for the tool and tests. Everything
  but the footprint and the terrain may be left out.
- Errors (the footprint cannot be placed):

  | Code | When | Message |
  |---|---|---|
  | edge | body or approach off the map | it would leave the map |
  | uneven | ground under the body varies by more than 4 m | the ground under it varies by 9.6 m (at most 4 m) |
  | steep-entrance | approach steeper than 15 % | its entrance is too steep: the approach runs at 18 % (at most 15 %) |
  | overlap | body over another facility's body (touching is fine) | it overlaps Lodge 1 |
  | blocks-entrance | body over another facility's approach | it would block Lodge 1's entrance |
  | entrance-blocked | approach into another facility's body or a lift terminal | its entrance would open into Lodge 1 |
  | lift | body over a built lift's terminal | it overlaps Lift 2's lower terminal |
  | lift-line | body within 8 m of a built lift's line between its terminals | it would stand under Lift 2's line |
  | trail | body within a built trail's half width of its centerline | it would sit on Home Run (a built trail) |
  | protected | protected land other than the base pad, or a protected corridor or path | it would block the Starter lift line |
  | reserved | body over the starter lift's reserved lower station | it overlaps the place reserved for the starter lift's lower station |

- Warnings (allowed): `grading` (ground varies by more than 2 m), `sloping-entrance` (approach steeper than 8 %),
  `entrance-trail` (the approach reaches a built trail: skiers pass there). Context: `base-pad` (on the base pad,
  level ground). A body that overlaps a facility reports only the overlap for it. Limits live in
  `FacilityPlacementSettings` (provisional; M8 balances them).
- Runtime: `FacilityPlacementTool.Report` checks the candidate against the plan, the lift tool's built lifts, the
  trail tool's built trails, the forest's exclusion mask and the starter sites, cached by draft, pointer point,
  terrain, plan version and lift and trail counts; `Check(footprint)` checks any footprint now. `CandidateFits` is "no
  errors": the candidate is red otherwise, the status line gives the first error ("Restaurant can't go here — it
  overlaps Parking lot 1") and a click is refused with it. The panel adds a ground line ("Ground    320.0–321.2 m
  under it (1.1 m) · on the base pad") and up to six warning and error lines ("✗ …", "! …") under the access line.
- Trees under a footprint are not an obstacle: building clears them as trails and lifts do.

### Facility buildings (D75, owner A12: `Runtime/Construction/FacilityModels.cs`, `FacilityMeshes.cs`, `ParkingLotMesh.cs`, `BuildingKit.cs`, `BuildingProps.cs`)
- `BuildingKit` is what every building is made of: walls faced with field stone, logs, siding, shingles, metal seams or
  cut blocks, each piece its own beveled tile with its own tone; upright boards with battens; windows, doors, roofs with a
  soft quilt of snow, icicles and rafters; chimneys, railings, decks, steps; snowbanks and heaps; signs in stroke letters.
  `BuildingProps` holds what stands around: fir trees (the forest's own model) with lights, parasols, ski racks, tables,
  lanterns, flags, firewood, ten kinds of cars, coaches and a snowplow. All meshes are built in code with
  `PropMeshBuilder`, colored by vertex and drawn with the conifer shader; no textures, no imported models.
- `FacilityMeshes.Create(kind)` gives a building's `Parts`: `Solid` (what shows from afar), `Detail` (small things),
  `Yard` (what stands on the snow around it, with the place on the ground that carries each point) and where its chimney
  smokes. Model space: the middle of the footprint on the ground, +Z out through the entrance. Triangles:

  | Facility | Look | Solid + detail + yard |
  |---|---|---|
  | Lodge | timber hall with a glazed gable between two log wings, stone base, terrace with red parasols | 77,315 + 21,800 + 14,788 |
  | Ticket office | yellow kiosk under a steep roof, three windows, ropes to line up | 9,759 + 2,226 + 1,539 |
  | Rental shop | violet barn, skis in the shop windows and racks | 26,379 + 4,680 + 1,935 |
  | Restaurant | chalet with a balcony, winter garden, terrace with rose parasols | 54,248 + 23,186 + 7,770 |
  | Parking lot | plowed asphalt, four lanes A–D, walkway to a timber gate, coach stop, 400 places | 82,605 + 40,928 |

- `FacilityModels` (owned by the placement tool) puts a building on every placed footprint and shows the one under the
  pointer, tinted red where it cannot stand. Buildings of a kind share their meshes; below 5.5 % of the screen's height a
  `LODGroup` leaves out detail, yard and smoke. A building stands at the height of its entrance (`LevelOf`), raised if the
  ground behind rises more than 0.6 m above it; its stone foundation and the boards under its deck go 4.4 m down, so they
  meet the snow on any site the check allows.
- On uneven ground `Lay` gives the lot, and the yard of a building, a copy of their own whose points go up or down with
  the snow (2 m grid; flags, racks and trees move as one piece). Moving the lot's preview costs about 3 ms per new place
  (Mono, M1 Pro), the others under 0.7 ms.
- A placed facility packs the snow around it (`GroomedSurfaceMap.SetArea`, "facility <id>") until it is removed; its trees
  are cleared by the placement tool (Step 7.3, below). The inherited Base Lodge stands as a building from the start.
  Chimney smoke is ten puffs placed by the time alone.
- Cosmetic only: no colliders, nothing is read by checks or the simulation. The cars in the lot (108, always the same)
  stand for guests' cars until parking is simulated (Step 7.7).

### Base lodge, building and walking paths (Step 7.3: `Core/Buildings/FacilityPaths.cs`, `DiningRoom.cs`, `FacilityObstacles.cs`)
- The inherited resort starts with the **Base Lodge** (`StarterFacilities`): a lodge on the base pad's reserved lodge
  place, entrance facing south onto the pad, already paid for. `FacilityPlan.PlaceStarter` adds it under its own name
  (player lodges are still "Lodge 1", "Lodge 2"); `Remove` and `RemoveLast` never take it. The facility tool adds it
  whenever the map (terrain and base pad) changes, so both scenes, the demo and the tests have it from the start.
- Placing a facility **builds** it: `FacilitySpec.BuildDollars` is spent from the resort's funds (refused with
  "needs $60,000, have $50,000" when short; the candidate is red), and the trees under its body and approach
  (`FacilitySite.Clearing`, a turned strip named "Facility 3 site") and along its walking paths (3 m) are cleared.
  Backspace sells the latest building for half of what it is worth (since 8.10) and gives its ground back to the forest; the Base Lodge stays.

  | Facility | Build cost | Seats |
  |---|---:|---:|
  | Lodge | $150,000 | 96 |
  | Ticket office | $15,000 | — |
  | Rental shop | $35,000 | — |
  | Restaurant | $60,000 | 64 |
  | Parking lot | $20,000 | — |

  Provisional; M8 balances them and adds the daily cost (design §4, restaurants kept simple).
- **Walking paths** (`FacilityPaths.For`): from the approach's far end straight to the base pad's center when the
  approach is within 100 m of the pad, and to every lift station (bottom or top) within 80 m, base first, then lifts by
  id. `FacilityPlacementCheck` lists them for the candidate (`Report.Paths`, panel "Walk      Lift 4 top station 49 m")
  and warns `no-path` ("too far to walk") when the base is known and none reaches it. The tool keeps every building's paths
  (`FacilityPlacementTool.Paths`, recomputed when the plan or the lifts change). Nothing is drawn for them: within that
  reach guests walk straight over the snow (owner, 2026-12-27; 7.3 first drew them as tan lines).
  Paths are not yet edges of `ResortGraph`: guests start walking them with meals (7.4).
- **Seats** (`DiningRoom`): a facility with seats has a dining room — the seat count, a seat point for each (rows over
  the room 2 m inside the walls, the front row by the entrance) and who sits where. `Take(guest)` gives the first free
  seat (or the one held), −1 when full; `Release(guest)` gives it back; taken plus free always equals the seats.
  `DiningRoomSet.Sync(plan)` keeps one room per facility with seats, keeping guests in rooms that stay. Seats are the
  restaurant's real limit (owner, 2026-12-27); the tool exposes `DiningRooms` for 7.4.
- **Buildings stand in the way** (`FacilityObstacles`): the trail tool refuses a trail whose surface (half its width
  either side) covers a building ("can't build: it runs into Base Lodge"; crossing an approach is allowed), and the lift
  tool adds errors for a terminal on a building (`facility`) or a line within 8 m of one (`facility-line`).
- Panel while placing: status ("building Restaurant — click to build"), kind, "Build     $60,000 · 64 seats · have
  $1,000,000", ground, access, paths, issues; always: "Built     Base Lodge (starter), Restaurant 1 · 160 seats · 3
  walks". Setup links the tool to the resort's funds.
- Demo resort: Birch Run's last stretch moved about 12 m east so it reaches the starter lift's station clear of the
  Base Lodge (650 m; construction $690,368 with the base ground of D75).

### Parking (Step 7.7: `Core/Buildings/Parking.cs`)
- The inherited resort has the **Base Lot** (`StarterFacilities.Lot`), a parking lot on the place reserved for it
  beside the base (D75), gate toward the lodge, added with the Base Lodge and never removed (the design's "basic lot").
- `Parking` (`FacilityPlacementTool.Parking`, synced with the plan) keeps every lot's spaces (200 each when built, up to
  the 400 marked places of D75 with its size, 8.7), open lots ordered by the walk from their gate to the base pad's center. `Park(guest)` puts one car per guest
  in the nearest lot with a free space; every full lot nearer the base counts as having sent it elsewhere; null when
  all are full. `Leave(guest)` frees the space. A removed lot takes no new cars and goes once its last car has left.
- `GuestTraffic` (timed arrivals, facility tool linked): parking is the first check on arrival. When every lot is full,
  the guest is turned away "every parking lot was full", counted (`TurnedAwayFull`) and leaves a bad review
  (`SatisfactionDriver.Parking`, −15, so its departure's main deduction is parking); with no lot at all, "no parking
  lot". An admitted guest parks before buying its ticket and renting; departing frees its space.
- Panel, with the guests: "Parking   87 parked · 0 to another lot · 0 turned away (full) · 200 of 200 spaces free ·
  Base Lot 200/200".

### Ticket windows (Step 7.5: `Core/Buildings/TicketWindows.cs`)
- `TicketWindows` (`FacilityPlacementTool.TicketWindows`, synced with the plan) has a window in the base lodge and in
  every ticket office. `Admit(guest, kind, price, now, funds)` gives each admitted guest exactly one `AdmissionRecord` for
  the visit (numbered, with guest, kind, dollars, time and window) at the window that has admitted the fewest so far
  (the lodge first on a tie): a day guest pays its ticket there (`Funds.Receive`, "Ticket: Base Lodge"), a passholder is
  scanned for $0. A second admission of the same guest throws; records survive a demolished window. Paid visits,
  passes scanned and ticket revenue are counted.
- `GuestTraffic` (timed arrivals): an admitted guest makes its arrival requests at once (ticket, rental) and, with the
  facility tool linked, is admitted at a window; the day guest's ticket request becomes Served (paid once). A guest turned
  away gets no record; one who leaves early keeps its paid visit (nothing is refunded, design §5 "Arrival"). With the
  facility tool linked but no window, arrivals are turned away ("no ticket window").
- Panel, with the guests: "Tickets   46 tickets sold $3,450 · 38 passes scanned · Base Lodge 84".
- Since 7.8 day guests buy through a line (`TicketPoint`, below) and the record is made when the sale completes;
  passholders are still scanned at once with `Admit`.

### Rental desks (Step 7.6: `Core/Buildings/Rentals.cs`)
- `Rentals` (`FacilityPlacementTool.Rentals`, synced with the plan) has a `RentalDesk` in the base lodge (60 sets) and in
  every rental shop (120). Each set is on the racks or out with a guest, so available + out = sets at every desk, and
  rented today = out + returned.
- `Rent(guest, price, funds)` takes a set from the open desk with the most left (the lodge first on a tie), received
  once ("Rental: Base Lodge"); null when every open desk is empty; a guest rents at most one set a day. `Return(guest)`
  puts it back at the desk it came from, free: a return is never a second sale (design 8.6). A demolished shop closes:
  it rents nothing but takes its sets back, then disappears.
- `GuestTraffic` (timed arrivals, facility tool linked): a guest without gear is turned away "no rental sets left" (or
  "no rental desk") when nothing is on the racks, before it buys a ticket; otherwise it rents on admission (its rental
  request Served) and returns the set when it departs, however it leaves.
- Panel, with the guests: "Rentals   22 rented $880 · 18 out · 4 returned · 42 of 60 sets available · Base Lodge 42/60".
- Since 7.8 guests rent through a line at the desk's counters (`Join`/`Advance`, below); `Rent` stays for instant rentals
  (tests, group bookings) and refuses a guest standing in a line.

### Restaurants (Step 7.4: `Core/Buildings/Restaurants.cs`, `Runtime/Guests/GuestTraffic.cs`)
- `Restaurants` keeps one `Restaurant` per dining room (`FacilityPlacementTool.Restaurants`, synced with the plan). Each
  has the owner's **meals per day** (lodge 60, restaurant 40 by default; − and = change the one under the pointer by 10
  while the facility tool is on, from the next opening) and the day's figures: prepared, sold, left, wasted, seats in
  use, the line, guests sent elsewhere and guests who left hungry.
- **The day**: `OpenDay(funds)` prepares each restaurant's meals and charges their ingredients ($7 each) and the
  building's day of staff and energy (`FacilitySpec.DailyDollars`: lodge $400, restaurant $250) with `Funds.Charge`,
  which may take the balance below zero (running costs are owed; construction still uses `TrySpend`). More than the usual
  meals only within the cash (D107): `FacilityPlacementTool.AdjustMeals` refuses the rest, and `FoodBlocker` holds the opening
  back when the cash went elsewhere since. A meal is paid
  when the kitchen hands it over (`Funds.Receive`, $20; since 7.8, see "Facility operations and queues"). `CloseDay` wastes what is left, so prepared = sold + wasted, and
  sends the lines home. A restaurant built while the day is open opens at once.
- **Choosing** (`Visit(guest, choices, now)`): the choices are the restaurants within reach and their walks; the guest
  takes a free seat at the nearest with food left, else at the next with a free seat (every full room it passed counts
  as having sent it elsewhere), else waits in the line of the nearest with food; with no food anywhere in reach it is
  sold out. `Advance(now)` ends meals (walk there + 30 min + walk back), moves the line into freed seats, and sends
  away whoever waited its patience (15 minutes until the 7.8 balancing, now 5–20 min by guest) or whose restaurant ran
  out of food; events say who, where and why.
- **Guests** (`GuestTraffic`, timed arrivals, `facilityTool` linked): restaurants open at the first tick and close at the
  end of the day. Where a guest would choose a lift (the base, a lift's bottom station) or a run (a lift's top), a
  hungry guest with a pending meal it can pay for looks among the restaurants whose walking paths reach that place
  (`RestaurantsFrom`: path to the base, or to that station; one with a path to the base also serves the lifts whose bottom
  stations are at the base, D95). Seated or in line it is `InService` (needs recover energy
  there) until its meal ends or it gives up, then carries on from the same place. A served meal is charged once
  (`GuestNeeds.Serve`: the request becomes Served, hunger goes to 0, `Spent` grows); a guest sent away hungry has its
  request Unserved (out of the intended spend), stays hungry and gives a bad review (`SatisfactionDriver.Service`,
  −5: "Base Lodge had sold out", "waited 15 min for a seat at Base Lodge", "Base Lodge closed while it waited").
- Panel: facility tool "Food      Base Lodge 60 meals/day (− =) · 60 meals · 12 sold · 48 left · 96 seats, 9 in
  use"; guest lines "Meals     36 served · 0 to another restaurant · 0 left hungry · 1 restaurant · 60 meals · 36 sold ·
  24 wasted · 96 seats, 0 in use · profit −$100". Setup links the traffic to the facility tool.

### Facility operations and queues (Step 7.8: `Core/Buildings/FacilityOperations.cs`, `TicketWindows.cs`, `Rentals.cs`, `Restaurants.cs`, `Core/Guests/GuestVisit.cs`, `Runtime/Guests/GuestTraffic.cs`)
- **Automatic staffing (D81, owner 2026-12-28)**: the player manages buildings, capacity, guest experience and profit, not
  people. There is no hiring, scheduling, individual employee or staff screen. `FacilityStaffing.Of(site, ops, food)`
  derives each building's staff from its configuration: a ticket office has exactly 1 administrator (its automated
  machines sell); the base lodge has 1 ticket clerk per window, 1 rental attendant per counter (2), 1 cook per kitchen
  station (4) and 1 floor attendant per 32 seats; a restaurant 3 cooks plus floor staff; a rental shop 4 attendants;
  parking lots and other buildings none. `FacilityStaff` holds the counts by role; their wages are part of the building's daily cost (8.7).
- **Settings** (`FacilityOperationsSettings`, validated; one instance shared by tickets and rentals): 45 s per ticket sale,
  4 machines per new ticket office (more with its size, 8.7), 1 lodge window, 120 s per rental fitting, 2 lodge and 4
  shop counters, 32 seats per floor attendant. Kitchens (`RestaurantSettings`): 4 stations in the lodge, 3 in a
  restaurant, 60 s to plate an order.
- **Patience by facility** (7.8 balancing, D82): how long a guest waits before giving up depends on the facility and on
  the guest. Ranges: tickets 15–30 min (`TicketMinWaitSeconds`/`TicketMaxWaitSeconds`), rentals 20–40 min, restaurants
  5–20 min (`RestaurantSettings.MinWaitSeconds`/`MaxWaitSeconds`). `ServicePatience.Of` places the guest's own patience
  (its lift patience, 3–15 min across the profiles) within that range, so a patient guest is patient everywhere
  (`GuestTraffic.WaitFor`). The same figure is the scale of the wait deduction for tickets and rentals.
- **`ServiceQueue(servers, serviceSeconds, maxWaitSeconds)`**: one first-in, first-out line with several servers working
  at once. `Advance(now, canStart)` is an exact event loop: a service ending, the front guest starting (at the second a
  server came free, never before it joined) or any waiting guest giving up (joined + its own patience, given at `Join`;
  the queue's longest wait when none), whichever is first,
  until `now`; results do not depend on tick size. `canStart` may refuse the front guest's start when its resource is
  gone (`Unavailable`). A guest is never in a line twice (`Join` throws). `EstimatedWait(now)` simulates the line ahead
  with fixed service times (∞ without a server). Served, abandoned, unavailable, average and longest waits are counted.
- **Ticket points** (`TicketPoint`, one per lodge and ticket office): the line's servers are the lodge's window or the
  office's machines, so the machine count sets throughput. `TicketWindows.Join(guest, now, price)` puts a day guest in
  the line with the shortest expected wait (plan order on a tie); `Advance(now, funds)` makes the admission record and
  takes the payment when a sale completes; a guest whose patience runs out leaves unpaid. Capacity is servers × 80 sales
  an hour (45 s each): 400 for the lodge window and 4 machines, 720 with 8. A removed office finishes the sale in
  progress; its line moves to the other points keeping the time each guest joined, or is told the window closed.
  A larger building has more windows or machines (8.7).
- **Rental counters** (`RentalDesk.Queue`): a guest joins the desk with sets and the shortest expected wait; a set leaves
  the rack when a counter starts fitting the guest (so a set is never promised twice and available + out = sets
  throughout) and is paid when the fitting ends. A guest who reaches a counter with no set left moves once to another desk
  with sets, keeping its join time; with none it goes without (`NothingLeft`, unpaid). A removed desk's line moves the
  same way.
- **Kitchens** (`Restaurant.Stations`): a guest is seated only when a seat, a meal and a free station are all there; the
  station plates the order for 60 s, then the meal is handed over (`MealEventKind.Served`) and paid once. A room with
  seats and food but a busy kitchen keeps the guest in its line rather than sending it elsewhere. Kitchens are fixed by
  building size, so the owner's lever stays "build another restaurant" (owner 2026-12-27). A guest evicted before its
  meal comes pays nothing and leaves hungry.
- **Lunch** (7.8 balancing, D82): every guest has its own lunchtime (`GuestNeeds.LunchSeconds`, three more draws of its
  needs stream after hunger and energy, so those keep their values): around noon, 10:30–13:30 by three even draws, kept
  within 11:00–14:00 (`LunchPeakHours` 3 h after opening, `LunchSpreadHours` 1.5, `LunchEarliestHours`/`LatestHours`).
  From then, a guest that has not eaten wants a meal once hunger reaches 0.30. A hungry guest at a lift's top chooses
  among the ways down that end where a restaurant can be reached on foot, when there are any (as a guest heading home
  does for the base).
- **Giving up on a restaurant** (7.8 balancing): a guest whose patience runs out in a restaurant line, or whose
  restaurant sells out or closes while it waits, tries each other restaurant it can reach from the same place once
  (`TryAnotherRestaurant`); with none left it goes on hungry with the bad review and carries on skiing. It does not
  go home for it (it leaves only for the day's usual reasons). The visit records "gave up waiting 9 min for a seat at
  Base Lodge".
- **Guests** (`GuestTraffic`, timed arrivals, facility tool linked): after the arrival checks an admitted guest parks, is
  `InService`, a passholder is scanned at once, a day guest joins the ticket line; once served a renter joins a rental
  line; only then does it choose a lift from the base (or go home if the day is over or nothing suits it). The lines run
  every tick (`AdvanceServices`), lifts or not, so nobody waits forever. A wait counts against satisfaction as a lift wait
  does (`Waited`, "a ticket at Base Lodge"). A guest who gives up, finds no set or loses its service point goes home:
  that request and the rental it never reached become Unserved (nothing charged), a bad review (`Service`, −5) and
  `GaveUpWaiting`. A ticket already bought is not refunded. Without the facility tool the old instant path is kept.
- **For M8**: `GuestTraffic.CompletedServices` lists every completed service once (day ticket, pass scan, rental, rental
  return, meal) with guest, building, time, dollars and wait; `FacilityStaffing.Total(plan, …)` gives the automatic staff.
- **Visits** (`GuestVisit`, `GuestTraffic.VisitOf`): each guest's stages in order with time and detail: arrived, parked,
  ticket or pass, rental, boarded, run, meal, returned, gave up, departed. The guest inspector shows it folded ("Visit
  arrived by car · parked Base Lot · ticket Base Lodge (waited 47 s, $75) · rental Base Lodge (waited 0 s, $40) · 32 rides,
  32 runs · meal Base Lodge · returned Base Lodge · departed …"); "Now" reads "in line for a ticket at Base Lodge (3
  waiting)", "being fitted at Base Lodge", "eating at Base Lodge".
- Panel: with the facility tool on, the building under the pointer: "Ops       Ticket office 1 · staff 1 (1 administrator)
  · tickets 8 machines · 0 serving · 0 waiting · next wait 0 s · 7 served · avg wait 0 s"; for the lodge also its
  rental counters and "kitchen 2/4 stations busy · 36 served · 9/96 seats"; − and = change the nearest restaurant's
  meals. "Staff     automatic 10 (1 ticket clerk, 2 rental, 4 kitchen, 3 floor) · buildings cost $1,800 a day, wages
  included". Tickets and Rentals lines add "N in line" and "N gave up waiting".

### Economy settings and model (Step 8.0: `Core/Economy/EconomySettings.cs`; owner's M8 brief, 2026-12-28)
- **Audit of M3–M7.** What moved or named money before M8, and what became of it:

| Found | Problem | Now |
|---|---|---|
| Meal price in `GuestNeedsSettings` and again in `RestaurantSettings` | Two prices that could differ | One `PriceList`, quoted to the guest and paid at the handover |
| Build and daily costs in `FacilityCatalog`; private `LiftCostSettings` and `TrailCostSettings` in each tool | Balance spread over five classes | `EconomySettings`, read through `Funds.Settings` |
| `LiftQuote.DailyUpkeep`, `TrailQuote.DailyMaintenance` | Shown before building, never paid | Charged from Step 8.8 |
| `Funds`: whole dollars, free text, no time, source or key | Nothing to report by, and a repeated event would pay twice | Ledger behind it in Step 8.1 |
| Restaurants pay their daily cost and the day's food at opening; other buildings pay nothing | Cost of food not split into eaten and wasted; idle buildings free | Food in Step 8.5, facility costs in 8.7–8.8 |
| `CompletedServices` lists the same sales that `Funds` receives | Two records of one sale | The ledger takes each completed service once (8.1) |
| Parking free, passes never sold | No income from either | Steps 8.4 and 8.6 |

- **One configuration.** `EconomySettings` holds starting cash, the reference prices, ingredients, and lift, trail and facility costs; `Validate` names the first bad value. `EconomySettingsTests` scan Core so that no other class can quietly keep a price again. Everything is a gameplay default, not an industry figure.
- **Proposed model** (built in 8.1–8.10):
  - *Income*: day tickets (paid when the ticket is issued), passes (cash at purchase, revenue spread over the season), meals (at the handover), rentals (when fitted, never on return), parking (per car, free by default).
  - *Costs*: food used and wasted; each facility's daily cost by kind and size with **wages included**; lifts (fixed maintenance, energy by running time); trails (upkeep and nightly grooming by area); depreciation of what the player builds; loan interest below operating profit.
  - *Not profit*: construction and upgrades are cash now and depreciation later; loan principal never counts as income; a pass sale is not income until its days pass.
  - *Demand*: the design's price formula (§4) times what the resort offers, its reputation, and calendar and weather factors that stay at 1 until M9.
  - *Pace*: compressed on purpose. A well-run starter resort should earn a few thousand dollars a day, so that a trail is some days away, a lift one or two weeks.

### Financial ledger (Step 8.1: `Core/Economy/Ledger.cs`, `Funds.cs`, `Core/Buildings/ServiceLedger.cs`)
- **One record.** `Ledger` holds every amount once, in integer cents: number, unique key, day and simulated second, category, source (building, lift, trail, passes, bank or the resort), description, amount and balance after. Entries never change; a mistake is taken back by a linked, equal and opposite entry (`Reverse`). `Funds` is the account on top of it: it answers what is affordable (sandbox included) and posts; it keeps no figures of its own.
- **No duplicates.** The key names the event ("d1:ticket:17", "d1:meal:17:10860.5", "build:lift:3"); posting it again changes nothing, returns false and is counted. Events that happen once a day carry the day (`Ledger.Today`).
- **Cash and profit apart.** `LedgerCategories` is the only place that says how a category moves cash and profit, and what is held or owed when they differ:

| Section | Categories | Cash | Profit | Difference held as |
|---|---|:-:|:-:|---|
| Revenue | Day tickets, food, rentals, parking | + | + | |
| Revenue | Season passes earned | | + | Passes owed − |
| Operating expense | Facility operations (wages included), rental gear upkeep, lift energy, lift maintenance, grooming, trail maintenance, overhead | − | − | |
| Operating expense | Ingredients used, food wasted | | − | Food in stock − |
| Operating expense | Depreciation | | − | Assets − |
| Financing | Loan interest (below operating profit) | − | − | |
| Capital | Construction, upgrades | − | | Assets + |
| Balance | Passes sold, ingredients bought, loan drawn, loan repaid | ± | | Passes owed, food in stock, debt |

- **Services.** A ticket, rental or meal is posted by its service point the moment it completes, through `ServiceLedger`; the matching `CompletedService` has the same key, so `ServiceLedger.Check` compares the day's services with the ledger both ways and posting a record again is refused. Pass scans and returns never post.
- **Reconciliation.** `Ledger.Check` recomputes everything from the entries: running balances, unique keys, days in order, and opening cash + profit = cash + assets + food − passes owed − debt.
- Prices and costs are still quoted in whole dollars (`Funds.Format`); cents appear with interest, depreciation and passes. `Funds.Balance` rounds down.

### Starting resort (Step 8.2: `Core/Demo/StarterResortPlan.cs`, `Runtime/Demo/DemoResortBuilder.cs`, `Funds.TryInvest`)
- **What a new game inherits**: $50,000 cash (`EconomySettings.StartingCashDollars`), the Starter Double running on its reserved line, three marked runs from its top to its bottom (First Tracks, green; Birch Run and Pine Hollow, blue), and the Base Lodge and Base Lot the facility plan always starts with. `StarterResortPlan` holds it; the scene is `Assets/_Project/Scenes/StarterResort.unity`.
- **Already paid for**: the builder uses sandbox money, so the player's cash and ledger are untouched and none of it has a book value. Everything goes through the same tools and checks as the player's own building.
- **On the hand-modeled map** (D85): on the seeded default mountain nothing under 13 degrees leaves the reserved top station, so a beginner would have no way down. First Tracks averages 9.4 degrees over about 1,190 m.
- **All or nothing**: `Funds.TryInvest` makes and pays for an investment together. Unaffordable or already paid: nothing is touched. Construction that fails halfway is undone (object, clearing) and not paid. The lift, trail and facility tools build only through it; Step 8.7's upgrades do too.
- **Sandbox** (`ResortFunds.Sandbox`): nothing is refused for lack of money; the books still show what it would have cost.

### Ticket price, demand and the operating day (Step 8.3: `Core/Economy/Demand.cs`, `BusinessDay.cs`, `Core/Guests/VisitorDay.cs`, `Runtime/Simulation/ResortBusiness.cs`, `Runtime/Inspection/BusinessPanel.cs`)
- **Day by day** (D86). `ResortBusiness` runs the resort in days. *Planning*: the clock stands still; the player builds, sets prices, looks at the forecast and opens the day ([N] or the button). *Open*: 9:00–16:00 as before; the day is over at the tick when the lifts have closed and the last guest has gone. Closing takes the guests' opinions into the reputation, adds a `BusinessDay` to the history and moves the ledger to the next day, so what is built while planning belongs to the day it is built for. A day closes once. Anyone still on the hill at 19:00 (a stopped lift, say) is brought home, so a day always ends.
- **Each day starts clean.** Every queue, desk, restaurant, lot and lift has `StartDay`; new guests come from `DeterministicRandom.DaySeed(seed, day)` (day 1 uses the game's seed). The same seed, prices and buildings give the same days, whatever the frame rate.
- **Demand** = ordinary day × price × reputation × calendar × weather, `DemandModel` (design §4). The ordinary day comes from the regional
  market since Step 9.4 (below). The other figures sit in `DemandSettings`:

| Part | Default |
|---|---|
| Ordinary day | `Awareness.Demand` × `OpenShare` since Step 9.6 (below); nothing without an open lift and a run down |
| Price | (price ÷ $75) ^ −1.3, held in 0.25–2.0; free entry counts as 2.0 |
| Reputation | 1 + 0.015 per point above or below 75, held in 0.3–1.4 |
| Calendar, weather | `DemandModifiers`: the date (Step 9.5) and the weather (1 until Step 9.8), for day guests and passholders alike |
| The day itself | ± 5 % at most, by seed and day only, so two prices on one day compare like for like; day guests and passholders alike |

  With an elasticity above 1 a dearer ticket always takes in less at the gate, but it also means shorter lines and less food; the money is in the balance.
- **Reputation** starts at 75 and moves a quarter of the way each evening to the average satisfaction of the guests who left. A visitor refused, priced out or sent home counts with the low opinion it leaves with.
- **Prices are locked at opening** (`Posted`); a change during the day is for tomorrow. Day guests pay the posted price once, when their ticket is issued (7.5). Guests come knowing the price: their budget has room for what the ticket costs above the reference (`VisitorDay.BudgetFor`), so a dear ticket keeps people away instead of sending them home from the window.
- **What the player sees** (`BusinessPanel`, top right, [M] hides it): day, time and cash; the ticket price with − and +; the forecast factor by factor, with how many stay away because of the price and because of the reputation; and the last day: visitors, day tickets, lost visitors by cause, satisfaction.
- **Speed.** Guest movement took 93 % of a simulated day. The stretch and target speed of a guest's line are worked out once a tick, route lookups start where the last one ended, and neighbors come from a sweep sorted by north instead of a grid. Every position stays the same to the last bit; a starter day of 126 visitors went from 45 s to 17 s in the editor.

### The regional market (Step 9.4: `Core/Economy/RegionalMarket.cs`, `Interface/Windows/MarketPage.cs`)
- **Demand comes from a region that can run out of skiers** (D99), not from adding up what is built. `ResortRegion.Market`, one per map:

| Figure | First map | Meaning |
|---|---|---|
| `StartingDemand` | 250 | Guests on an ordinary day at the resort the player takes over: passholders included, usual prices, neutral reputation. Not a promise |
| `MatureDemand` | 1,500 | What the best resort there could be would have on an ordinary day; demand closes in on it and never gets there |
| `DailyCap` | 3,000 | The most who set out on any day, after everything that brings more: holidays, weather, prices, reputation, passholders |

- **The curve**: `DemandAt(s) = 1500 × s^1.6 / (s^1.6 + 1500/250 − 1)`, where the strength *s* is 1 for the inherited resort and 0 with nothing
  to ski. Smooth, and flatter with every step from about there on. What makes up the strength is in the section on appeal (Step 9.6, which
  also replaced the first curve of 9.4 by this one).
- **One pool for everybody.** Passholders come out of the same region: day guests = ordinary day − passholders who would come on one. More
  passes therefore mean fewer day tickets, not more people. Ticket, rental and parking prices and the reputation move the day guests only; a
  parking fee also keeps passholders away (Step 8.6). New pass sales grow with the ordinary day.
- **From wanting to being there**, each figure has its own name:

| Figure | Where |
|---|---|
| Regional capacity | `RegionalMarket.MatureDemand`, `DailyCap` |
| Baseline demand and its share of the region | `DemandForecast.Baseline`, `RegionalMarket.Penetration` |
| Expected on this day | `DemandForecast.Total` (`Expected` day guests + `PassVisits`, held at the cap) |
| Set out | `DemandModel.Visitors` and `SeasonPasses.OpenDay`, with the day's own ± 5 % |
| Admitted | `VisitorStats.Admitted`: tickets sold and passes scanned |
| Lost, and why | `VisitorStats.Lost`, by cause; `SeasonSummary.Lost` for the winter |

  Nothing turns the one into the other but the simulated resort: parking spaces, ticket and rental lines, sets, the last admission.
- **On the screen**: the *Market* page of the Winter window. On the left who wants to come, from the region down to this day; on the right who
  came, who got in, and each reason why others did not, with what would help. A click on a reason opens the panel where that is done.

### Appeal and awareness (Step 9.6: `Core/Economy/ResortMeasures.cs`, `ResortAppeal.cs`, `Interface/Windows/AppealPage.cs`)
- **What there is** (`ResortMeasures.Of`, from `GuestTraffic.Measure`), counted so that only what guests can use counts:

| Measure | How it is taken |
|---|---|
| Terrain, length | Ground of the runs guests can reach from the base, on a grid of 8 m cells: ground two runs share counts once. A run under 100 m counts nothing, one of 400 m or more in full. Connectors are ways, not runs |
| Vertical | From the lowest lower station to the highest upper station in use |
| Variety | For each of the four difficulties up to 1, reached at one hectare |
| Lift capacity | Riders an hour of the lifts in use, but no more than 400 for each hectare of runs |
| Lift network | For each lift up to 1, by the hectares it leads to that no earlier lift does |
| Tickets, food, rental, parking | Servers, seats, sets and spaces against what the mountain's crowd needs: 1 for 300 guests, 0.25, 0.35 and 0.5 each. More than needed adds nothing |

- **From measures to strength** (`ResortAppeal`, D101). A measure *x* earns `weight × f(x) / f(x of the inherited resort)` with `f(x) = x / (x + half)`:

| | Terrain | Length | Vertical | Variety | Lift capacity | Lift network |
|---|:-:|:-:|:-:|:-:|:-:|:-:|
| Weight | 28 | 16 | 8 | 12 | 20 | 16 |
| Half | 250 ha | 130 km | 1,500 m | 12 | 60,000/h | 50 |

  Each kind of service adds up to 7 % of the mountain's points. The sum against that of the inherited resort is the strength, and the regional
  market turns it into the **target**: guests on an ordinary day once everybody knows.
- **Where that puts a resort**: inherited 250; with a second chair on its own run about 300; a meadow side 390; two or three lift areas 450–550;
  3.2 times the inherited measures 770, 5 times 990, 9 times 1,220. The owner's bands: 400–600, 650–900, 900–1,200, 1,200–1,500.
- **Awareness**: the baseline of an ordinary day moves 20 % of the way to the target each evening, up and down. It starts at 250.
- **At once, not by awareness**: prices, reputation, date and weather (`DemandModel`), and what is closed. `OpenShare` is the target with only the
  lifts that run against the target with all of them; closing half the mountain keeps people away the same day, and does not make the region forget it.
- **Counted once.** Reputation is not part of the appeal: it acts on day guests in `DemandModel`, and satisfaction acts through it. Prices touch day
  guests only.
- **On the screen**: the *Appeal* page of the Winter window: worth and awareness with their share of the region, guests by reason, what changed
  over seven days, and up to four pieces of advice with the guests each would bring (tried on the resort as it is); a click opens the panel where it is done.

### Weekdays and holidays (Step 9.5: `Core/Seasons/DemandCalendar.cs`, `Interface/Windows/CalendarPage.cs`)
- **One factor a day** (D100): that of the holiday the date belongs to, else that of its weekday. They never come on top of each other. Where two holidays
  overlap the first in the list counts. `ResortRegion.BusyDays`, one set per map:

| Mon | Tue | Wed | Thu | Fri | Sat | Sun |
|:-:|:-:|:-:|:-:|:-:|:-:|:-:|
| 0.90 | 0.65 | 0.75 | 0.80 | 1.15 | 1.80 | 1.50 |

| Holiday | Days | Factor |
|---|---|:-:|
| Thanksgiving | the 4th Thursday of November and the Friday | 1.50 |
| Christmas | December 24–30 | 2.00 |
| New Year | December 31 and January 1 | 2.00 |
| MLK Weekend | Saturday to the 3rd Monday of January | 2.20 |
| Presidents' Day Weekend | Saturday to the 3rd Monday of February | 2.20 |

- Dates come from the real year through `DateRule`. A winter has 17 holidays, and its days average 1.18–1.20 of an ordinary one.
- **The forecast is for a date**: `ResortBusiness.ForecastFor(day)` says who would come on any day to come if nothing but the date changed;
  `Forecast()` is that for the day being planned (tomorrow, once the resort is open). `DemandForecast.ByPrices`, `ByReputation`, `ByCalendar` and `ByWeather`
  are the steps from an ordinary day to this one, in guests, and add up. `FixedModifiers` gives tests and trials the same factor every day.
- When guests arrive during the day is as before (design §4): the factor changes how many, not when.
- **On the screen**: the *Calendar* page of the Winter window (a click on the date opens it): a month at a time, weekends teal, holidays gold with a
  star, the guests each day brought or should bring; a click on a day shows its kind, factor, guests, and once it is over what it earned; the
  holidays ahead with the days until then. The date line names the holiday, the market and price pages have a line for the date.

### Weather (Step 9.7: `Core/Weather/`, `Interface/Hud/WeatherStrip.cs`)
- **One weather a day for the whole map** (`DayWeather`): lowest and highest temperature, snow in cm, rain in mm, average wind and strongest gust in km/h,
  how cloudy it is, and when the wind is strongest. Whole numbers, so that what the player reads is what the rules use. No exposure, no direction,
  no differences between places (D102).
- **Where it comes from** (`WeatherSequence`): the map's `ClimateSettings` (`ResortRegion.Climate`), the date, the day before and the stream
  `RandomStreams.Weather`, one sequence for each date. A winter is worked out in one go from three weeks before its first day, and kept: the same seed
  gives the same winters in whatever order they are asked for, and asking changes nothing. No other stream is touched.

| Part | How | Default |
|---|---|---|
| Temperature | Usual low and high of the month, evenly between mid-months, plus a deviation that lasts | Jan −12.5 / −2, Feb −11.5 / −0.5, Mar −6.5 / 4.5, Nov −4 / 3.5, Dec −9.5 / −1 °C (−2.5 / 6 and −8.5 / 0.5 until D117); spread 4.6 °C, 72 % of it kept to the next day |
| First great snowfall (D117) | Every winter, on three days running that begin on one of November 21 to 27, at least 0.7 spreads colder than usual; day and amount from the stream `RandomStreams.FirstStorm`, one draw a winter | 36–54 mm of water, a quarter, a half and a quarter of it: about 40–60 cm of fresh snow, the middle day a heavy one |
| Clouds | Bring low and high closer together | wet days 70–100 %, dry ones anything |
| Wet days | Likelier after a wet one | 38 % of the days |
| Amount | Lognormal, as water | median 2.7 mm, spread 1.2 |
| Snow or rain | By the mean of the day: all snow to −1 °C, all rain from 2.5 °C, both in between; 7–14 cm of snow for 10 mm, more in the cold | |
| Gusts | Lognormal, partly kept to the next day, up to a quarter stronger in storms | median 25 km/h, spread 0.46, at most 140 |

- **What that gives** (60 seeds, the first winter from Thanksgiving on): lows of −11 °C in January and −5.5 °C in March; 270 cm of snow, 337 cm from November 1 on; 37 clear and 43 cloudy days, 27 with light
  snow, 5 with 8–15 cm, 4.3 with 15–40 cm, 0.7 with more, 6 with rain, 0.5 with 15 mm or more; gusts from 80 km/h on 0.58 % of the days.
- **Through the day** the temperature goes from its low at 6:00 to its high at 14:00 and back; the gusts rise to the day's strongest at its hour and fall
  to 55 % of it, over 2 to 5 hours.
- **Tests and trials** set `ResortBusiness.FixedWeather`.
- **On the screen**: one row in the status panel (sign, temperature now, range, snow or rain, average wind and gusts, amber from 45 km/h and red from
  65); a click unfolds all of it above the row.

### What the weather does (Step 9.8: `Core/Weather/WeatherEffects.cs`, `Core/Lifts/LiftWind.cs`, `Interface/Kit/WindWords.cs`)
- **Demand** (`EconomySettings.Weather`): the day's factor is snow × rain × lowest temperature × strongest gust × powder, and it multiplies the calendar's
  (D103). Only days up to today have one; `ImpactOn(day)` gives the parts.

| Table | Factors |
|---|---|
| Snow today, cm | 0: 1.00 · over 0: 1.05 · 3: 1.15 · 8: 1.30 · 15: 0.95 · 25: 0.80 · 40: 0.45 · 60: closed |
| Rain, mm | 0: 1.00 · over 0: 0.85 · 2: 0.70 · 5: 0.45 · 15: 0.20 · 30: closed |
| Lowest temperature, °C | below −30: 0.50 · −30: 0.80 · −20: 0.95 · −15: 1.05 · −5: 1.00 · over 0: 0.90 · 2: 0.75 · 5: 0.55 · 10: 0.30 |
| Strongest gust, km/h | 0: 1.00 · 35: 0.95 · 50: 0.85 · 65: 0.65 · 80: 0.40 |
| Powder: snow of the day before, cm | 5: 1.10 · 10: 1.20 · 20: 1.35 · 30: 1.50 · 50: 1.60; gone with 5 mm of rain or a high above 6 °C; one day only |

- **A closed day** (`ResortBusiness.OpenDay`): the player still presses the button, the day is charged and settled in the same call, and the next one is
  planned. Fixed costs, the passes' share and the interest are posted as on any day; no grooming, food, lift power, guests or opinions. The forecast's
  weather factor is 0 whatever else would have drawn guests, so `BusinessDay.KeptAway` is the whole demand of the day.
- **Lifts** (`EconomySettings.LiftWind`, D104): limits by kind for the gusts, the same everywhere on the map.

| Kind | Reduced speed from, km/h | Wind hold from, km/h |
|---|---|---|
| Magic carpet · T-bar | 70 · 65 | 90 · 85 |
| Double, triple | 45 | 65 |
| Fixed quad, gondola | 50 | 70 |
| Express quad | 55 | 75 |
| Express six and eight | 60 | 80 |
| 3S gondola | 80 | 100 |

- **Reduced speed** is 60 % of the rope's speed: chairs come and arrive that much slower, so 60 % of the guests an hour follow from it and are not taken off
  a second time. **Wind hold** (`LiftState.WindHold`) lets nobody on; the rope goes on until the last rider is up. A lift returns to more only after the
  gusts have allowed it for 20 minutes. What the owner set (open, closed, stopped) is kept underneath.
- **Guests** (`GuestTraffic.FeelTheWind`, at the start of a tick): the line of a held lift looks for another; `LiftsRunning` are the lifts that can be reached
  over running ones. With none left (`AdmissionsSuspended`) arrivals turn around, those waiting for tickets or gear are sent home, and skiers go home; diners
  finish. The reason is "every lift was on wind hold". Arrivals are let in again once a lift runs.
- **`LiftWindDay`** works out the same rules for a day ahead, minute by minute, for planning and the forecast.

### The forecast (Step 9.9: `Core/Weather/WeatherForecast.cs`, `Interface/Windows/ForecastPage.cs`)
- **An ensemble** (`EconomySettings.Forecast`): for each date the stream `RandomStreams.ForecastError` gives one shared error and one for each of 40 members,
  for temperature, gusts, what falls and whether anything falls. Scaled by how far away the day is (20 % of the full uncertainty for tomorrow, 100 % on the
  seventh day) and added to the weather that will be, they are the ways the day could go. The weather itself is only read (D105).

| Uncertainty on the seventh day | Standard deviation, shared and again for each member |
|---|---|
| Temperature | 2.6 °C |
| Gusts and what falls | 0.24 and 0.55 of the logarithm |
| Wet or dry | 0.85 against a distance of 1 |

- **`DayForecast`**: the ranges run from the lower to the upper tenth of the members, chances are shares of them, `Likely` is their middle. Each member goes on
  from the same member of the day before, so powder follows from the storm that is only possible. `Factor`, the average of what the members do to the
  demand, is the weather factor of a day to come in `ResortBusiness.ModifiersOn`; beyond a week it is 1.
- **It ends** after seven days and with the winter. Today is not forecast: the page shows it as it is, in its own color and under its own heading.

### What the mountain looks like: the contract with the art (M10, D109: `Core/Snow/IMountainConditions.cs`, `Core/Sky/Daylight.cs`)

`ResortBusiness.Mountain` is the one thing the visuals read about snow, light, weather and snow equipment. It is an engine-free interface, read-only, and
nothing drawn may change what it says. The simulation behind it can change without the art noticing, and the art can be built before the simulation is.

| Member | What it tells | When it changes |
|---|---|---|
| `SnowVersion` | Something about the snow is different: rebuild what was baked from it | at most once a simulated hour, and when a trail is built or given up |
| `SegmentsOf(trailId)` | Each stretch of about 50 m: from–to along the centerline (horizontal meters from its start, as junctions are measured), condition, natural and made snow in cm, bumps 0–1, share groomed tonight, whether it has snowmaking | with `SnowVersion`; `GroomedTonight` with the hour |
| `NaturalDepthCm`, `NaturalCover` | Snow on open ground at any point, and how white it is (0–1) | with `SnowVersion` |
| `Date`, `HourOfDay`, `Daylight` | The time through day and night; sunrise, sunset, the sun's height and direction, light 0–1 | all the time |
| `Weather`, `TemperatureAt`, `SnowfallCmPerHour`, `RainMmPerHour` | The day's weather, and the air now at a height above sea level | all the time |
| `Snowmakers` | Every gun: stable id, trail and stretch, level 1–3, place at the trail's edge, direction it throws, output 0–1 | when bought; output by the hour |
| `Groomers` | Every snowcat: stable id, kind, parked, driving or grooming, place, heading, trail, share of its night's work done | all the time |

- **Rules for whoever draws**: bake from the snow only when `SnowVersion` has changed; ask for equipment once a frame; keep no reference to a returned list
  beyond the frame; never deform the terrain (heights, routes and picking stay as they are).
- **Directions** are compass degrees: 0 north, clockwise. North is +z in the scene, east +x (`MapFrame.MapToWorld`).
- **`SampleMountainConditions`** stands in for the simulation: all seven conditions along every trail, guns beside the first trail and a snowcat on it from
  18:00 to 2:00. Date, hour, weather and depth can be set, so every look can be made without playing. `MountainConditionsTests` holds it to the contract.

### Snow (Steps 10.1 and 10.2: `Core/Snow/SnowSettings.cs`, `SnowPack.cs`, `TrailSnow.cs`, `MountainSnow.cs`, `MountainOperations.cs`)
- **`SnowPack`** is the snow in one place: natural snow with its loose part, machine-made snow (cm), and a surface of four figures 0–1: wet, ice, bumps, corduroy.
  Everything that can happen to snow is a method of it (weather, runs, a snowcat, a gun), used alike for trails and open ground.
- **Centimeters for the player, millimeters of water for the books**: a centimeter of loose, settled and made snow weighs 1, 2.2 and 4.5 mm. Settling changes the
  depth, never the weight. Fallen + made − melted − carried off by skis = what lies there, to the last digit (`SnowTests.NoWaterIsLost…`).
- **Trails** have a stretch of their own every 50 m or so (`TrailSnow`), cut along the centerline as junctions are measured, with height, slope, sun exposure and area
  fixed when it is built. Its areas add up to the area the trail was quoted with. A trail built later inherits the natural snow of its ground and nothing more.
- **The rest of the mountain** needs no grid: the weather is the same everywhere, so open ground differs only by height and exposure. A table of 25 m bands × 5 exposures
  stands for all of it (some 70 packs), read by interpolation at any point.
- **Weather by height**: 0.65 °C colder and a tenth more snow every 100 m above the base; rain comes down as snow where it freezes. Melt comes from warmth, from the sun by
  its height, the clouds and the slope's aspect, and from rain. Machine-made snow is twice as dense and melts slower, so it lasts longest.
- **Time** (`MountainOperations`): hours since the midnight before operating day 1, 24 to a day. The work of an hour is done when it is full, and only then, so real time,
  420× and one leap over the night give the same snow. Nothing runs per frame.
- **A winter's start** is worked out from the three weeks of weather before it (`WeatherSequence.Before`), so the first morning is bare, dusted or white by the seed.
- In the game: `ResortBusiness.Operations` (null without `SimulateSnow`) is made when the map is up and starts its first winter with the weather of the three weeks before. `OpenDay` lets the night before pass first, a day the resort stays shut passes with the next opening, and every tick of `GuestTraffic` hands it the time, so the hours come to the same at any speed. `SimulateSnow` off is the resort of M1–M9: always groomed, nothing melts. The tests of those milestones and their experiments keep it off as the baseline.

### Conditions, wear and what guests think of it (Steps 10.3 and 10.4: `SnowPack.Condition`, `MountainSnow.Opinion`, `GuestTraffic`)
- **One name for each stretch**, the first that applies: thin cover (less than the trail's *fair* depth), slush, powder, icy, moguls, groomed, hardpack. Too little snow counts
  before everything, then what the weather did, then what guests and snowcats did. All thresholds are in `SnowSettings`.
- **Wear comes from the runs that were skied**: when a descent (or a connector on the way to a lift) ends, every stretch it crossed counts one run; the next full hour packs the
  loose snow, wears the corduroy off, raises bumps on steep ground and takes a little snow away. Per run and by width, so narrow trails suffer more. Nothing is worked out per guest and frame.
- **Taste** (`SnowSettings.Liking`): each skill has a figure from -1 to 1 for each surface, 0 for a groomed one. The mean over a way down adds to its appeal when a guest chooses
  (`RunOption.SnowAppeal`, looked at again when the snow has changed) and to the satisfaction after the run (driver *Snow*, at most 1.2 points a run). Groomed snow is worth nothing extra: that is
  what M6–M9 were balanced on.
- **On the screen**: map views *Snow* (a color for each condition) and *Snow depth* (against what the trail needs), and both on the trail's card.

### Snowmaking and the reservoir (Steps 10.5 and 10.6: `Core/Snow/Snowmaking`, `TrailCare`, `SnowmakingSettings`)

- **Decisions of the player** for a trail are plain fields in `TrailSnow.Care` (`TrailCare`): the level of the gun at each stretch, target depth, priority. Everything
  else runs by itself. **Guns are off until the player says how deep** (`SnowmakingSettings.AtFirst`, D127), those taken over with the resort as well as those bought later; a saved game keeps what it had. The
  window, the toast after buying and an alert (*Snow guns are off*, while such a trail has a thin cover or none) say so. One gun stands at each equipped stretch (about 50 m), on alternating sides; the player never places one.
- **An hour's work** (`Snowmaking.Work`, called by `MountainOperations` after the weather): the reservoir takes in a 24th of its daily refill; then the guns run where
  snow is missing to the target. A stretch's own temperatures of that day decide: highest below 0 °C 100 %, lowest up to 0 °C 70 %, else nothing. Guns of a trail with
  guests wait until 16:00; on a closed trail, or on a day the resort stays shut, they run day and night.
- **Who comes first**: High, Normal, Low. Each gets what those before it leave, and those before set aside what they will still need in the next 12 hours, so that a
  trail with priority has water all night. The least of water, daily limit and cash decides; guns do not run on credit. The limit counts from 16:00 to 16:00.
- **Amounts**: a gun of level 1 makes 10 m³ of snow an hour for 100 m of trail; a cubic meter takes 0.45 m³ of water and costs 70 cents (electricity 34, labour 18,
  maintenance 10, water 8) times the level's unit cost. What leaves the reservoir lies on the trail as water: tests hold the balance to half a cubic meter in 15 days.
- **Money**: category `Snowmaking`, one entry a trail, in the morning for the night and at closing for the day; what is less than a dollar stays on the bill. Guns are
  assets (`LedgerSourceKind.Snowmaking`, source id = trail) and wear out like buildings. A better gun costs the difference in price to the one that stands there;
  the reservoir grows one size at a time at the listed price.
- **Estimates** (`MountainOperations.SnowmakingAhead`) run the same rule (`Snowmaking.Run`) on copies of the depths with the forecast's likeliest temperatures. `Opens`, set by the
  business, tells on which days guests are expected; before the season's opening and on days the resort stays shut the guns are counted by day as well.
- **What a resort inherits**: guns of level 1 on First Tracks and Birch Run (`DemoTrail.SnowGuns` → `BuiltTrail.InheritedSnowGuns`), the small reservoir, full.

### Grooming (Step 10.7: `Core/Snow/Grooming`, `SnowcatRoute`, `GroomingSettings`)

- **The fleet** starts with one used snowcat; every further one is an asset (`LedgerSourceKind.Snowcat`, id = the snowcat's). At most eight. They park at the
  northwest corner of the base pad.
- **The evening's plan** (at 19:00): trails that are due by their policy, first by the player's priority, then by need (nights overdue, or for "when it helps" how much
  better those the trail is made for would like it groomed: `SnowSettings.Liking`, so moguls stay on a double black), then by id. A trail without enough snow to open is
  left alone by "when it helps". The cheapest snowcats that manage the ground together go out; what they cannot do is named (`LeftOver`) and is more urgent the next night.
- **Work and way**: a snowcat drives from the garage along trails and walks (`SnowcatWays`, the resort graph without its lifts, both ways), then up and down the trail in
  lanes of at most 5.5 m, and home. Its pace on the snow is its area a night over ten hours; the drives come on top, so it is back long before opening. Position,
  heading, lane and progress follow from the jobs and the hour alone; only the jobs need storing.
- **Effect**: when the last lane has passed over a stretch, at the next full hour, `SnowPack.Groom`: moguls and ice go, loose snow is packed, no snow is added. Stretches
  with less than 8 cm are left out.
- **Money**: each snowcat that goes out costs its nightly price, one entry a morning in `Grooming`. The old charge by area (`OperatingExpenses.ChargeGrooming`) only
  remains for a resort without simulated snow.

### Day and night (Step 10.8, D109)

A day has 24 hours. The operating day runs on the tick clock as before (9:00 to 16:00 and until the last guest has gone); the rest belongs to
`MountainOperations`, which works at full hours only. After the evening's accounts `ResortBusiness.IsNight` holds until the next opening, and the
player has three ways through it that come to the same snow, water and ledger, to the cent (`ANight_ComesToTheSame_WatchedSkippedOrSleptThrough`):

- watch it: `TimePasses` with the speeds of the day, `NightPace` (10) times as fast, so the night takes a quarter of a minute at 420×;
- skip it: `SkipToMorning()`;
- open the next day: `OpenDay()` works through what is left of the night first. One click a day is still enough.

All of them go through `PassNight(hours)`. The night's bill is posted when it is morning, at second 0 of the new day. No night passes while a bill is
overdue, just as no day opens. A day the weather keeps the resort shut leaves 24 such hours.

- The ledger's day turns with the evening's accounts, the date of the mountain at midnight. The status panel keeps showing the day being planned
  ("the evening before", with the clock) and only the temperature and wind of the moment come from `WeatherNow`.
- The tick clock stands still by night: no lift turns and nobody skis. There is no night skiing.
- The light follows `Date`, `HourOfDay` and `Daylight` (sunrise and sunset by date) of `IMountainConditions`: `WinterStage` turns the scene's one light into sun and moon.

### Trails open and close with their snow (Step 10.9: `TrailSnow`, `MountainOperations.Assess`, `GuestTraffic.OpenGraph`)

The thinnest stretch decides, by the minimum of the trail's difficulty in `SnowSettings`. `Assess` looks every full hour: below the minimum a trail
closes, at the minimum it opens again. While guests are here it needs 2 cm more (`ReopensAboveCm`), so a trail at the limit does not open and close
all day; `LeastToOpenCm` is the figure that counts now, for the rule and for what the player reads. The player's own closure (`TrailCare.Closed`, "Keep closed" on the trail card) comes on top and is never lifted by snow.

- **Guests.** `OpenGraph` is the resort's graph without the closed trails; every choice of a trail, a lift or a way home reads it. Whoever is on a
  trail when it closes skis to its end. Whoever is on a chair picks among the open trails at the top; if none is left they take the old way down.
  Whoever stands somewhere the only way home has closed takes that way still, and staff bring back those without any.
- **Lifts.** A lift takes guests only while an open trail starts at its top and leads back to the base over open trails and running lifts
  (`TakesGuests`). At the others nobody queues or boards.
- **The day.** Without any open trail the resort does not open: the day passes closed (`DayClosure.NoTrail`), the fixed costs are owed, and the guns
  run by day as well as by night. "The next day opens by itself" waits for the player then. If the last one closes at noon, admission stops and everybody gets home; guests are let in again if snow opens a
  trail before the last admission. Weather and wind closures (Steps 9.7, 9.8) are unchanged and are told first.
- `HasSnowToOpen` is a state, not a calculation: it depends on whether the trail was open before, so a saved game has to keep it.

### The mountain and its reservoir (Step 10.10: `IMountainConditions`, `StarterSites`, `DemoMountain.ReservoirAt`)

- `NaturalCover` and `NaturalDepthCm` answer for any point of the mountain, `SegmentsOf` for each stretch of a trail with its natural and its made
  snow apart. The terrain itself never changes: snow is a figure, not a height.
- `Reservoirs` gives the reservoir's id, size (1–3), middle, uphill direction and level. It lies on the ground as it is. The demo map keeps gentle
  ground for it east of the base, a circle of 65 m radius, enough for the largest size, so that enlarging never fails for lack of room. The
  circle is a protected zone like the base pad: no trail, building or lift station fits on it, and a lift line above it is only warned about. A
  seeded mountain has no such place; its water exists, but there is nothing to see of it.
- Asked for by the art and left out: a gun that is out of use (nothing breaks in M10) and the direction of the wind (it has no effect in the game).
- **The winter's stage**: `Prefabs/Winter/WinterStage.prefab` stands once in every scene (`BootstrapSceneSetup.EnsureWinter`, marker `bootstrap.winter`), linked to the business,
  the tools, the clouds, the light and the camera. It reads `ResortBusiness.Mountain` and nothing else of the simulation. Turning the object off gives the look of M9 back.
- **Colors of the seven surfaces** are defined once, in `Runtime/Winter/SnowStyle.cs`; map views, legend, signs and cards take color and icon from there.

### The snow window, map views and alerts (Step 10.11: `Windows/SnowWindow.cs`, `World/MapViews.cs`, `Hud/ResortWatch.cs`)

- **Snow window** (J), four pages about one chosen trail (`SnowFocus`): the overview (trails open, depth, the next 24 hours' cost, what was done since
  last evening and, by trail, surface, thinnest and average depth, what it needs to open), snowmaking, snowcats, reservoir. Costs ahead come from
  the same code as the night itself (`SnowmakingAhead`, `GroomingAhead`), fed with the forecast; costs behind from `NightLog`.
- **Previews before buying**: rings in the strip where new guns would add levels, output now and then, price of the snow still missing; what the fleet
  would groom against what is due.
- **Map views**: surface, depth, snow guns (level by color, how many run or why none does) and grooming (done, due next night, no time). "Next night" is
  the next time the snowcats go out, also while they are out.
- **Alerts** lead to the page that helps: trails closed for lack of snow, thin cover, guns short of water, limit or cash, snowcats short of time.
  Warm weather is no alert: nothing can be done about it, and the forecast page says what the guns can do on each day.

### Snow in the books and in the guests' minds (Step 10.12: `MountainDayTests`)

Nothing new was needed: each effect has one way into the economy, and the tests hold it to that.

- **Money**: guns, reservoir and snowcats are assets like lifts, with their price in *Investment* and their wear in *Depreciation*. What they use every night stands
  under *Snowmaking* and *Grooming* alone. Their unit prices contain the labour and the maintenance, so no other line may charge those again. A trail's daily upkeep
  (Step 8.8) is for the ground, not for the snow.
- **Demand**: closed trails take their part out of what the resort can offer (`OpenShare`, D101), at once. The quality of the snow has no factor of its own: it works
  through satisfaction, then reputation (Step 10.4). The weather's factors (Step 9.8) stay as they were, and fresh powder is worth something to demand only there,
  so one snowfall is never counted twice.
- **Before buying**: every purchase shows its price and what it changes at night; the snow window shows the next 24 hours' cost ahead of time.
- **Settings**: `SnowSettings`, `SnowmakingSettings`, `GroomingSettings` and `EconomySettings` hold every figure. The 250 guests of an ordinary day and the 3,000 of the
  region are those of M9.

### Skipping a day and waiting one out (D120: `ResortBusiness.Skip`, `WaitADay`; `SimulationClockDriver.FlatOut`)

- **The fastest speed** is 420×: from opening to closing in a minute. The computer has to keep up for that; if it cannot, time runs slower and the picture goes on
  moving (D126, "Clock driver" below).
- **Skipping an open day** goes to the evening's accounts or through the night to the next morning. The clock then runs `FlatOut`: each frame gets as many simulated seconds
  as filled a tenth of a second last time, so the picture still moves and the buttons answer. On an M1 Pro a day of the first resort takes about 23 s. The same ticks
  run as when it is watched. The pause or a speed ends it; a bill that is overdue or the end of the winter stops it in the evening.
- **Waiting a day** (`WaitADay`) lets a day go by with the resort closed, before the season's opening and after it. After it such a day is `DayClosure.ByChoice` and is
  settled like one the weather closes: the whole overhead, the costs of closed buildings, upkeep and interest; passes earn their day and still sell; it counts for the
  goal. On a day that is shut anyway the reason stays what it is. Nothing comes up over the next morning but a word with the result.
- **A second click** within 0.8 s after the night is taken for one that was still meant for the night: it must not cost a day of an open winter.
- **Drawing must not move the simulation.** Until D120 `LiftPlacementTool` ran every lift on to the moment being drawn, between two ticks, and in the evening on to a clock
  that was further than the lifts. The rope then stopped a hair's breadth elsewhere, or its chairs began the next day somewhere else, and once in a while a guest got another chair: the
  same day could come out a little differently by how often it was drawn. Lifts now run in whole ticks and only while time passes; the picture adds `MetersIn` of its own.
  The states of a game run at once and of one watched in frames are the same in every field.

### Preseason and opening (Step 10.13, D111: `ResortBusiness.Preparing`, `OpeningChecks`, `OpeningPlan` in `Windows/SeasonWindow.cs`)

Every winter runs from November 1 to March 31. It begins closed, and the player opens it on whatever morning they like; Thanksgiving is when guests of New England expect
it, nothing more. One number tells where a winter stands: `OpenedOn`, the day the last opening took place. `Preparing` is true while that day belongs to an earlier winter.

- **What opening needs** (`OpeningChecks`): a lift that runs, an open trail from its top back to the base, tickets and parking, and a day the weather lets the resort open.
  *Open for Season* starts that day at once.
- **A day before it** is settled like a day the resort stays shut (`DayClosure.Preseason`), at 9:00, and leaves 24 hours to watch or to skip (*Wait a day*). Guns that are turned on run
  by day and by night. Watching goes on from one day to the next until the resort can open or the cash is gone; it never opens by itself.
- **It costs** a twentieth of all fixed costs (`EconomySettings.PreseasonCostShare`, D116): the overhead and what closed buildings, lifts and trails cost, each rounded to whole dollars. Wear, interest and the
  snow that is made come on top. For the resort of a new game that is about $345 a day before the snow; until D116 it was $2,418, a quarter of the overhead and all the rest in full.
- **What stands still**: demand, reputation, how well the resort is known, and the seven days of the goal, which count from the opening. Averages of a winter are over the
  days since the opening (`SeasonSummary.OpenDays`).
- **Season passes** go on sale with the opening. Old holders renew on that day. Sales shrink with the days that are left, against a full season of 130 days (or a shorter
  calendar): an opening by November 22 loses nothing. A pass earns its price over the days from its sale to March 31.
- **Summer** clears the snow; the next November starts from its own weather. Everything else is kept, the trails' snow care included.
- **Never opening** is possible: the winter then ends on March 31 with its costs, and the bank's rules (Step 8.10) apply all along.
- **Scenes**: only a new game (`StarterResort`) has a preseason and real snow. The demo resort and the plain seeded map are for building and looking; they are always
  snowed in and open by themselves (`BootstrapSceneSetup.EnsureDays`). With `Preseason` off a resort is open from its season's first day, as the tests of M8 and M9 have it.

### What a saved game keeps of M10 (for M12: `Core/Snow/MountainState.cs`)

`ResortBusiness.Operations.Capture()` returns a `MountainState`, `Restore(state)` puts it back. It is the whole of the mountain in plain public fields (numbers, arrays,
structs, all `[Serializable]`), so any serializer can write it. Writing files, versions and the rest of the resort are M12's. One warning for them: Unity's `JsonUtility` rounds a
`double` in its last digit or two. The snow then differs by nothing anybody could see, but a loaded game is no longer the same to the last bit; a serializer that writes
them in full ("R" or "G17") keeps that.

- **Kept**: the time and the hours worked; every pack of snow with its surface, on open ground and on each stretch of each trail; runs not yet counted; when and whether
  each stretch was groomed; what the player wants for each trail (`TrailCare`: guns, target, priorities, policy, closure); whether it has snow to open, which depends on what
  was before; reservoir size and water, daily limit, what was spent and is unpaid; the fleet and the jobs of its night; what is owed for grooming; the night's figures.
- **Not kept**, because it follows from the rest: the snowcats' ways and places, conditions, what is open, gun places, estimates, daylight, and the weather (seed and date).
- **Order of loading**: map and settings, trails with their old ids, lifts and buildings, the ledger, then `Restore` instead of `StartSeason`. A trail whose length has
  changed is refused; one the state does not know gets the natural snow of its ground.
- **Ids**: trails `BuiltTrail.Id`; snowcats `Snowcat.Id`; a gun is trail id × 1000 + stretch; the ledger names equipment by the same ids (`LedgerSourceKind.Snowmaking`, `Snowcat`,
  `Reservoir`). None is ever given twice while its owner exists.
- **Outside of it**: `ResortBusiness.OpenedOn`, the day of the last opening (Step 10.13), is the only other new state of M10. It belongs to the business, like the days, the
  passes and the reputation. Preseason days are ordinary entries of `Days` with `DayClosure.Preseason`.
- **Exactly**: from the first morning, with guests on the snow, with the snowcats out or after midnight, ten more days come to the same snow and the same bills
  to the last digit (`SnowStateTests`).

### Saves and the menus: the contract (M12.8, D112: `Core/Saves/ICampaign.cs`, `Core/Companies`)

M12 was built in two branches at once: worlds, saves and restoring on `feature/m12-core`, the main menu and everything seen on `feature/m12-ui`. `ICampaign` is all that
stands between them. How the menus are made is in [M12_UI.md](M12_UI.md).

- **Where it is**: `Campaign`, a component beside `ResortBusiness` in the starter scene and beside the title screen in the title scene, so the interface asks `GetComponent<ICampaign>()`. Null
  means a scene without saves (the demo resort and the seeded map): a menu as before. `SampleCampaign` is one in memory with every kind and condition of save, to build and test menus with.
- **Two scenes.** The program begins in the title scene, where `AtTitle` is true and no company is. `StartNew` and `Load` load the resort's scene, also when it is the one that runs; what it begins with is
  handed over. `ReturnToTitle` goes back, and so does a game that could not be put back together: there `Loading` is the task that failed, to be told once.
- **Loading** has two halves. The save is read and checked while the old game stands: a failure there changes nothing. Then the scene is loaded, and `Loading` is still the same task in the new
  one until everything stands. A curtain is closed at `Load`, closed from the first frame when `Loading` is not null, and opened at `Finished`.
- **Tasks** (`SaveTask`) always end, with `Succeeded` or with a `Problem` for the program and a `Message` for the player, on the main thread. Whoever listens late is told at once.
  `Progress` is NaN when nobody knows it; it is never made up. `SaveStarted` tells of every save, automatic ones too (`Automatic`), which need a word only when they fail.
- **Pictures**: `TakePicture` is asked at every save on the main thread, so automatic saves have one too. PNG or JPEG, 16:9, 512 KB at most.
- **Time**: the menu holds it while it is open and says so with `TimeHeld`, so a save made from there goes on as the player had it, running or paused.
- **Unsaved progress**: `HasUnsavedProgress` stays true after a save that failed. Before `StartNew`, `Load`, `ReturnToTitle` and `Quit` the menu asks; "save first" is `SaveAutomatically` or `Save`, then
  the call once it has succeeded. When the window is closed the game saves by itself and quits; only if it could not, `QuitAsked` comes and the game stays open.
- **Names**: `NewCompany.ProblemWithName`, also for saves. Saves are told apart by `Id`, companies by `CompanyId`; two may be called the same.
- **Difficulty**: all figures are in `DifficultyPreset.All`; the menu shows them from there. Regions are in `WorldRegion.All`, with what a company starts with.
- **Files**: `Export` and `Import` take paths. Unity has no file dialog in a player, so there is `SharedFolder`, where exports go and imports are looked for.
- **Automatic saves**: `Autosave` and `AutosaveMinutes` are the player's, not the company's. Whether the minutes are shown in the settings is the menu's decision.

### A saved game (M12.1–12.5, D114: `Core/Companies/CompanyState.cs`, one `…State.cs` beside every domain)

A save is one company: its name and id, difficulty, first year and seed, its money, its part of the world, the clock, its resorts and where the player looks.

```
CompanyState
├─ Finance      the ledger, every entry with the resort it belongs to; loans are entries like all others
├─ World        world id; the regions it knows with id, place and whether they are its own
├─ Clock        ticks, what is left over of one, speed, paused            (the day is the ledger's)
├─ View         where the camera looks and from where
└─ Resorts[]    id, name, region
   ├─ Ground      seed, generator version, checksum of the heights        (generated again, then compared)
   ├─ Clearings   what was felled; Trails, Lifts, Buildings with their ids, names, inputs and orders
   ├─ Business    phase, prices, reputation, awareness, solvency, passes, assets, days, the day's forecast
   ├─ Mountain    M10's MountainState
   └─ Traffic     guests, their ways, lines, chairs, orders, meals, seats, requests, timers
```

- **Rule**: kept is what somebody decided or what chance has brought. What follows from it is worked out again: ground, forest, snow nets, graphs, conditions, statistics, the weather (seed and date), the
  models. Chance needs no state of its own: every draw comes from the seed, the day and the thing it is about (`DeterministicRandom`).
- **States** are plain `[Serializable]` data with public fields. A class that has something to keep is `partial`; `Capture()` and `Restore(state)` or `Of(state)` stand in the `…State.cs` beside it, as M10 began it. What is
  only looked up (dictionaries) is written in the order of its keys, so the same game is always the same bytes.
- **Order of loading** (`ResortBusiness.Restore`): economy and ledger, clearings, ground and its checksum, lifts, trails, buildings, prices and all the business remembers, the mountain, the guests. Nothing is paid, felled,
  opened or announced again: the constructors that charge are not called, and the ledger's keys would refuse a second charge.
- **More resorts, more regions**: the ledger tells entries apart by resort, `FinancialReport` and `AssetRegister` read one resort's or the whole company's, ids of regions never change. This version shows one resort; a file with more is refused with a
  sentence instead of losing one. Only `Resorts[active]` is read into the scene, so a region can later be loaded by itself.

### Files of saved games (M12.2, M12.7: `Core/Saves/StateFormat.cs`, `SaveFile.cs`, `SaveStore.cs`, `Core/Companies/CompanyFile.cs`)

- **`StateFormat`** writes the states as binary, every number to the last bit, little-endian. The names and kinds of all fields come first, once: a field that is new keeps its default, one that is gone is passed over, and no type is ever
  named in the file, so a file can make nothing but the state that is asked for.
- **`SaveFile`**: a mark, versions, lengths, SHA-256 of the head and of the body, then the summary, the picture and the game (Deflate). Lists of saves read the head only.
- **Versions**: `SaveSchema.Current` goes up only when a field changes its meaning; `CompanyFile.Upgrades` then takes an older state there. The file it came from is not touched. Newer files are shown and refused. `Tests/EditMode/Saves/noon-v1.chairlift`
  is a game of version 1 that every later version has to read.
- **Writing**: into a `.tmp`, read back and checked, then put in the place of the old one, which stays as `.backup`. Whatever is interrupted leaves the old save or the new one; the next start puts right what is left over.
  A leftover that another program holds on to waits for the next time and hinders nothing.
- **Foreign files**: before a game is played or taken in, `CompanyFile` looks through it: names, enums, years, ids that point at nothing, points off the map, figures that are none, numbers of everything there can be many of, and clocks that differ so much that the game would have
  years to make up for. Pictures wider than 2,048 pixels are not shown. File names are ids of the
  game's own, never something from the file. An import whose company is known already becomes a company of its own.
- **Where**: `Application.persistentDataPath`, `Saves` for the game and `Shared` for exports and imports.

### Saving while the game runs (M12.5, M12.6: `Runtime/Simulation/Campaign.cs`, `Core/Saves/SaveLibrary.cs`)

- **The moment**: after all updates of a frame, when every tick is finished. The states are copied on the main thread; bytes, compression, checksums and files are the worker's, which does one thing after another. No save overlaps another, and
  the worker touches nothing of Unity.
- **By itself**: in the evening, in the morning, after every ten minutes of play, on leaving, and at the end of a season (kept for good; of the others the latest five of each company, the one just made always among them, whatever the computer's clock said before). When evening and morning come in one frame it is one save.
- **No save that cannot be loaded**: before the worker writes, the state goes through the same `CompanyFile.ProblemWith` as a foreign file. A fault in the game itself is then a save that failed, told at once, with the old file untouched.
- **Something to lose**: time, day and money tell it at once. While they stand still the whole game is compared with the bytes of the last save, so an order, a name or a price counts without anybody having to announce it. When the save the game rests on is deleted, everything counts. A save of an earlier version has other fields (`StateFormat.IsCurrent`), so it is compared with what today's game would have written.
- **Leaving**: the window stays open until the save is on the disk. If it fails, or automatic saves are off, the player is asked.
- **Loading** reads and checks on the worker while the old game stands. The new scene puts the state in before its first update and holds the clock until everything stands.
- A resort scene started from the editor has a company of its own, is played as before and never saves by itself.

### Difficulty (M12.9, D115: `Core/Companies/Difficulty.cs`, `CompanyEconomy.cs`)

| | Easy | Normal | Hard | Sandbox |
|---|---|---|---|---|
| Starting cash | $150,000 | $50,000 | $30,000 | no limit |
| Building, equipment | 80 % | 100 % | 120 % | free |
| Operating cost | 80 % | 100 % | 115 % | 0 to 200 % |
| Guests who would come | 120 % | 100 % | 90 % | 50 to 300 % |
| Interest on a loan, a day | 0.2 % | 0.3 % | 0.4 % | 0.3 % |
| Interest below zero, a day | 0.7 % | 1 % | 1.3 % | none |
| Days of grace below zero | 3 | 1 | 0 | never bankrupt |

- **One place**: `DifficultyPreset.All`, provisional. `CompanyEconomy.Of` makes an `EconomySettings` of it once, when the scene begins; no rule of the economy asks for a difficulty. Normal is the settings of M8 to M10, untouched.
- **The same winters** at every level: weather and snow come from the seed alone. The sandbox may leave the resort open in a storm, which is the one weather rule there is to switch.
- **What a company keeps** is its level and the sandbox's figures, not the prices: a preset that is balanced later is balanced for running companies too.

### Season passes (Step 8.4: `Core/Economy/SeasonPasses.cs`)
- **Cash once, revenue a day at a time** (design §4, D87). A pass is paid when it is bought in the morning (`PassSales`, one ledger entry each, key "pass:N"): cash, and a debt to its holder. At every close each pass earns an equal part for each day of the season that was left when it was sold (`PassRevenue`, one entry a day); the parts are the differences of a running total in whole cents, so the last day carries the rounding and the sum is the price to the cent. `Ledger.DeferredPassCents` is what is still owed.
- **Season**: that of the calendar (Step 9.1). Passes end with their season; 60 % of the holders buy again at a fair price and a neutral reputation.
- **Sales**: 3 a day at the start of a season × price × reputation × share of the season left (of 130 days at most, Step 10.13). The price is weighed against the day ticket: a pass is fair at six tickets ($450 at $75), elasticity 1.5. Cheap day tickets sell fewer passes, free entry none; tickets that keep visitors away cost pass sales too, so raising both prices without end does not pay.
- **Holders**: a new game starts with 40, whose passes were paid for before the player came (no cash, nothing to earn). 35 % come on a day. Their pass is scanned at the ticket window and never charged; they pay for food, rental gear and parking like anyone else.
- The ticket price now stops at $220, where the design's price factor reaches its floor of 0.25: beyond it a dearer ticket would lose nobody.

### Calendar and winters (Step 9.1: `Core/Seasons`, `Core/Economy/SeasonSummary.cs`, `Interface/Windows/SeasonWindow.cs`)
- **A day's date is worked out, never stored** (D97). `SeasonCalendar` turns the number of an operating day into a date and back.
  Operating days count on from 1 through every winter; the day after a season's last is the next one's first. A season's length is
  whatever its dates give: 2026–27 has 151 days, 2027–28 has 152 (a leap year).
- **Dates are rules** (`DateRule`): a fixed date, the n-th weekday of a month, or so many days from one, asked for by year.
  `SeasonSettings` has the first winter's year (2026), its first day (November 1 since Step 10.13; before that Thanksgiving) and its last (March 31, included).
  They belong to the map: `EconomySettings.Region` (`ResortRegion`, "New Hampshire").
- **The end of a winter**: closing its last day sets `ResortBusiness.SeasonEnded`. From then on no day opens, not even with days that
  follow by themselves, until the player goes on (`ContinueToNextSeason`). In between the player can build, borrow and set prices.
- **Summer policy**: it takes no time and costs nothing: no daily cost, interest, wear or income. Everything stays as it is: what is built,
  cash, loans, reputation, how well the resort is known. Only the passes run out, and the snow melts; 60 % of the holders buy again on the opening
  day (Steps 8.4, 10.13), at that day's price.
- **`SeasonSummary`** adds up a season's finished days and the ledger's entries, month by month, and keeps nothing of its own.
- **On the screen**: a line with the date and the day of the season in the status panel, the *Winter* window (K) with the season so
  far, the look back when it is over with "On to winter 2027–28". Days have dates everywhere instead of numbers
  (`UiContext.DateName`); the year is added only for another winter than the one being played.

### Opening hours (Step 9.3: `Core/Guests/ResortDay.cs`, `GuestTraffic.Stage`)
- **Stages of a day** follow from the time alone (`ResortDaySettings.StageAt`, D98): *Planning* between days; *Open* from 9:00;
  *NoMoreAdmissions* from 60 minutes before closing (whoever comes then is lost with "came after the last admission"); *LastChair* for the
  last 30 minutes; *Closing* from 16:00 until everybody has gone. Later hours are settings, so night skiing needs no new rule.
- **Closing**: a guest who would choose a lift from 16:00 on goes home instead; whoever is in a lift's line then still rides. Everyone hands
  back rented gear on the way. At the tick when the last one has gone the day is over: `ResortBusiness.CloseDay` settles it once and
  pauses the clock. At 19:00 staff bring home whoever is left.
- **Speed** (9.2): the clock turns real time into whole ticks, so a day has the same ticks at every speed, and a pause has none.
  The menu holds the clock while it is open and lets go only of its own pause (`StatusPanel.TimeChosen`).

### Food and beverage (Step 8.5: `Core/Buildings/Restaurants.cs`, `Core/Guests/GuestNeeds.cs`)
- **What the player sets**: one meal price for the resort ($20 to start, posted at opening like the ticket) and each restaurant's meals per day (about one a seat to start: lodge 100, restaurant 60). Kitchens, seats, lines, sharing between restaurants and the lunch peak are as before (7.4, 7.8, D82).
- **The money of a meal**:

| When | Ledger | Cash | Profit |
|---|---|:-:|:-:|
| Opening | Ingredients bought, $7 × meals prepared ("food bought:site") | − | |
| Handover | Meal at the posted price ("meal:guest:time") | + | + |
| Handover | Its ingredients used ("meal:guest:time:food") | | − |
| Closing, demolition, a plate never handed over | Food wasted | | − |

  Every meal prepared ends as used or wasted, once, so the food in stock is $0 each evening and a day's profit holds exactly that day's food. `Restaurant.Profit` (sales − food used and wasted − running cost) is the ledger's figure for that building.
- **How guests take the price**: each guest has its own limit for a meal, drawn evenly between 1 and 2.5 times the usual $20 (`GuestNeedsSettings.MinMealWorth`, `MaxMealWorth`). At or below the usual price nobody minds; above it some refuse ("too dear", −3 satisfaction, and they stay hungry). Visitors bring $30 of lunch money on top of their profile's budget (`EconomySettings.LunchMoneyDollars`), so the price decides more than empty pockets.
- **Measured** (`RestaurantFinanceTests`: a whole lunch with real guests and restaurants, five seeds). 200 guests in one lodge: 40 meals earn $120, 190 meals $2,070, 420 meals $660, 620 a loss. By price, over five days: $20 $10,350; $24 $11,822; $28 $11,622; $32 $6,358; $44 a loss. 550 guests: one lodge $3,980–4,600 with 104–135 going hungry; a second restaurant brings it to $5,590–6,250 with 9–42.

### Rental and parking income (Step 8.6: `Core/Buildings/Rentals.cs`, `Parking.cs`, `Core/Economy/Demand.cs`)
- **Prices**: the rental price ($40 to start) and the parking fee (free to start) join ticket, pass and meal in `PriceList`, posted at opening. Stocks, counters, lines and lots are as before (7.6–7.8).
- **Paid once**: a rental when its fitting is done ("rental:guest"), a car when it takes its space ("parking:guest", at the lot that took it). A return and driving off are free. The fee comes on top of what a guest brought to spend, since it knew it before setting out.
- **Upkeep**: each set that comes back is tuned for $5 (`EconomySettings.RentalUpkeepDollars`), one entry per return. `RentalDesk.Revenue`, `UpkeepCost` and `ParkingLotSpaces.Revenue` are each building's own figures, the same as the ledger's for its source.
- **What prices do to demand** (`DemandForecast.ExtrasFactor`, 1 at the reference prices):
  - *Gear*: only those who need it mind. Their factor is ((75 + rental) ÷ 115)^−1.3; 55 % of day visitors rent (`DemandSettings.RenterShare`, checked against the guest profiles). A dear set brings fewer renters and the same number with their own gear.
  - *Parking*: everyone drives, passholders too. A fee is noticed as fee² ÷ (fee + 10): $5 as $1.67, $30 as $22.50, added to the $75 day. For the starter resort a fee of about $5 gains most ($230 a day), $15 already costs more than it brings.
- Raising a price is right when the thing itself is short: 60 rental sets run out at about the reference prices, so until there are more the rental price decides who gets one.

### Facility upgrades and daily costs (Step 8.7: `Core/Buildings/FacilityLevels.cs`, `Core/Economy/OperatingExpenses.cs`, `EconomySettings.Facilities`)
- **Three sizes** of every facility: small (as built), medium, large. A size has its upgrade cost, its capacity and its day
  (`FacilityLevel`). The kind's starting figures stay where they were (`FacilitySpec`, `FacilityOperationsSettings`,
  `RestaurantSettings`, `Rentals.SetsOf`, `Parking.SpacesOf`); a size only *adds* (`FacilitySite.Level`, `Added`), so no capacity
  is kept twice. A machine count is no longer the player's own setting (D81): it comes with the office's size.

| Facility | Small (built for) | Medium | Large |
|---|---|---|---|
| Lodge | 96 seats, 4 stations, 1 window, 2 counters, 60 sets · $150,000 · $1,700 a day | 144, 6, 2, 3, 90 · $30,000 · $2,600 | 192, 8, 3, 4, 120 · $45,000 · $3,390 |
| Restaurant | 64 seats, 3 stations · $60,000 · $820 | 96, 5 · $25,000 · $1,260 | 128, 7 · $30,000 · $1,700 |
| Rental shop | 120 sets, 4 counters · $35,000 · $620 | 200, 6 · $20,000 · $920 | 300, 8 · $28,000 · $1,220 |
| Ticket office | 4 machines · $15,000 · $220 | 8 · $8,000 · $260 | 12 · $12,000 · $300 |
| Parking lot | 200 spaces · $20,000 · $100 | 300 · $10,000 · $140 | 400 (all that are marked) · $10,000 · $180 |

- **The day's cost** (`FacilityUpgrades.DayCost`) = fixed (upkeep, insurance, heating) + wages (automatic staff × $120) + running
  (energy, supplies): one ledger entry per building and day, category "Facility operations (wages included)". There is no wage
  entry, payroll or staff screen; a restaurant no longer charges a day of its own. `OperatingExpenses.ChargeFacilities` runs at
  opening and again at closing, when only a building put up or enlarged meanwhile still owes something (its day, or the
  difference); keys "operations:id:level" make a second call harmless.
- **Enlarging** (`FacilityUpgrades.TryUpgrade`) goes through `Funds.TryInvest`: paid once ("upgrade:facility:id:level", an
  investment) or nothing happens. The plan's version moves on and each service takes the new capacity when it next syncs:
  seats, stations, windows, counters, sets and spaces are added at once; whoever sits, waits, is served, has a set out or a car
  parked stays exactly as they were. A restaurant at its usual number of meals prepares the new usual number from the next
  opening; one the owner set stays as set.
- **Preview** (`FacilityUpgrades.Preview` → `FacilityUpgradeQuote`): "Medium for $30,000: 1 → 2 ticket windows · … · staff 10 → 16 ·
  a day $1,700 → $2,600". The business panel lists every building with it and an Enlarge button; the facility tool's Build line
  shows capacity and daily cost before building.

### Operating expenses, depreciation and closing a building (Step 8.8: `Core/Economy/OperatingExpenses.cs`, `AssetRegister.cs`, `LiftCost.cs`, `TrailCost.cs`)
- **Fixed, at opening** (what was built meanwhile owes its day at closing):

| Cost | Rule | Starter resort a day |
|---|---|---|
| Facilities | Kind and size, wages included (8.7) | $1,800 |
| Lift maintenance | $0.05 per meter of rope loop + $1 a chair ($2 a cabin), running or not | $153 |
| Trail maintenance | $0.008 per m², open or not | $455 |
| Overhead | $6,000 for the whole resort ($2,500 until the M9 gate, D106) | $6,000 |

- **By use**: lift energy and crew at closing, by the hours its rope ran × ($60 crew + $10 drive + $0.25 per seat on the rope):
  about $830 for the starter double's 7¼ hours; grooming $0.012 per m² a night for every trail an open lift reaches ($681); food
  and rental upkeep with each meal and set (8.5, 8.6). A lift left closed costs its maintenance only, a trail nobody can reach
  its upkeep only. Grooming trail by trail is the owner's choice from Step 10.8; snowmaking and weather wait for M9–M10.
- **Not twice**: wages, energy and upkeep of a building are one entry; lift crews are in the lift's running cost; patrol is in trail
  maintenance; the kitchen's ingredients and the rental sets' tuning are the only costs a building has besides its day.
- **Depreciation** (`AssetRegister`, read from the ledger's Construction and Upgrades entries): each investment loses an equal part
  of its price per day over 600 days (lifts) or 900 (trails, facilities), one entry per building, lift or trail and day, no cash. The
  parts are cumulative, so they add up to the price to the cent; what is demolished is written off that evening. The register's
  book value equals the ledger's assets. Inherited assets cost nothing and lose nothing.
- **Open or closed** (`FacilityPlan.SetOpen`, `FacilitySite.OpensNext` → `IsOpen` at the next opening): a closed building sells, rents,
  parks and cooks nothing and is charged its fixed part only (lodge $250, restaurant $100, shop $80, office $40, lot $60). Its size and
  the owner's settings are kept. The last ticket window and the last parking lot cannot close.
- Panel: Close/Open beside each building, and what lifts, trails and the resort cost a day. The trail tool quotes upkeep and
  grooming, the lift tool upkeep and the cost of an hour running.

### Financial reports (Step 8.9: `Core/Economy/FinancialReport.cs`, `DayReview.cs`, `Runtime/Inspection/BusinessPanel.cs`)
- **One source** (D92): `FinancialReport.Of(ledger, from, to)` adds up the ledger's entries of one or more days and keeps nothing of its
  own. A closed day keeps its report (`BusinessDay.Report`); the running day, the last seven days, the calendar month and the season
  (Step 9.1) and everything so far are read when shown (`ResortBusiness.Report`).
- **Three views that must agree** (`Check()`): revenue − expenses by category = operating profit; the results of the parts add up to
  the same profit; and "from profit to cash" (+ depreciation, ± food in stock, + passes sold − passes earned, − interest, − building
  and enlarging, ± loans) ends at the change of cash. Interest is shown below the operating profit, investments only in the cash.
- **Parts of the resort**: *skiing* (tickets and passes less lifts, trails and their depreciation), *each building* (food, gear and
  parking less its daily cost, ingredients, waste, tuning and depreciation; tickets sold at its windows are named beside it, but
  they pay for the skiing) and *resort overhead*.
- **Why** (`DayReview`): the result in a sentence; the change against the day before with its four largest causes; fixed costs, what a
  guest left after food and gear, and how many guests a day needs; who stayed away for the prices or the reputation; who went home
  and why; meals missed or too dear; food thrown away; buildings that cost more than they sold; what was invested.
- **Panel** ([M], simple IMGUI as D29 asks; page *Goal, bank* added in 8.10): pages *Visitors* (prices, forecast, restaurants, desks, lots), *Buildings* (size, cost, Close,
  Enlarge, upkeep of lifts and trails), *Accounts* (Today, Last day, 7 days, Month, Season, All) and *History* (the last 60 days, a line each).

### Loans, bankruptcy and the seven-day goal (Step 8.10: `Core/Economy/Bank.cs`, `ResortGoal.cs`, `Runtime/Simulation/ResortBusiness.cs`)
- **Borrowing** (`Bank`, `FinancingSettings`): the player draws and repays in steps of $5,000, whenever it wants. The limit is $75,000 plus
  half of what its lifts, trails and buildings are still worth. Interest is 0.3 % a day on the debt at closing (18 % over a 60-day
  season). Principal moves cash only; interest stands below the operating profit. The debt is the ledger's, always whole dollars.
  Nothing is borrowed automatically.
- **Below zero.** Bills are always paid, so a day can close with cash below zero; that costs 1 % a day, more than a loan. `Solvency`
  follows it:

| State | When | What the player can do |
|---|---|---|
| Sound | Cash closed at zero or more | A line warns when cash is less than the last day's bills |
| Short | First closing below zero | Everything: a planning period and one more day (`GraceDays`) to borrow, sell, close buildings, change prices, or earn it back. The next day never opens by itself |
| Must settle | Below zero at the next closing too | Pay before the next day opens: it is refused, and charges nothing, until cash is at zero or more |
| Bankrupt | As above, and neither credit nor selling buildings covers it | Start over, or go on in the sandbox |

- **Selling a building** (`FacilityPlacementTool.Sell`, also Backspace in the tool, which asks first where the interface is: `AskToSell`): half of what it is still worth (`SaleShare`), once, and the
  ground goes back to the forest. The rest is written off that evening. It is neither income nor investment (`AssetSales`). What came with the
  resort, the only ticket window and the only parking lot stay. Lifts and trails are still removed without a refund (D49).
- **Goal** (`GoalStatus`, `GoalSettings`; design §2): the last seven operating days together with an operating profit, $50,000 of cash *after* taking off
  what is owed to the bank, and a mean satisfaction of 75 over all guests. Judged each evening from day 7 on until it is met once; the panel
  shows each part and what is missing. The game goes on after it, and after a miss: the seven days move along.
- **Starting over and sandbox**: "Start over" loads the scene again (asked twice); since M12 it is the same company with the same winters from its first day, beside its saves. "Go on in the sandbox" lifts the limits on spending and on cash below
  zero for this game, and its goal no longer counts. A new company can begin there since M12.9.

### The game's interface (M11, D96: `Runtime/Interface`, `Core/Overview`, `Assets/_Project/Interface`)
- **What it is**: UI Toolkit on one `UIDocument` (scene object `Interface`, set up by the scene setup). `ResortUi` builds the parts
  once the resort is up and refreshes what is open five times a second. It holds **no game state**: it reads the simulation, the
  ledger and the roster, and its buttons call the same methods the developer panels call (`ResortBusiness`, the three construction
  tools, `SimulationClockDriver`). The IMGUI panels stay for development, hidden until the menu's switch shows them; built games are without them and without the switch (D108).
- **Parts**, each a folder: `Kit` (panels, buttons, switches, sliders, steppers, tables, charts, tips, words and number formats),
  `Hud` (main bar, status, goal, sign, alerts, camera buttons, toasts), `Build` (lift, trail and building panels, the card of the
  draft, the tag at the pointer), `Cards` (guest, lift, trail, building), `Windows` (Guests, Resort, Money, Menu, evening report,
  welcome, questions), `World` (picking, camera moves, marks and signs over the mountain, map views, the photo studio).
  `UiContext` is what they share; nothing in it is static or global.
- **Look**: `Kit/Paint` and `Kit/Plate` draw panels, buttons, the timber sign and the charts as vectors (`generateVisualContent`), so they are sharp at every
  size; colors come from `Kit/Palette`, sizes and text from `Resort.uss`, the 82 icons are SVG files named in `Icons.uss`. Fonts are made at start from
  those installed (Avenir Next; Segoe UI, Nunito, Noto Sans, Arial, Liberation Sans otherwise): the game ships none. Pictures of
  lifts, buildings and guests are photographs of the game's own models (`ModelStudio`), one a frame.
- **Size**: everything is laid out for 1920 × 1080 and scales with the window (`PanelSettings`, Scale With Screen Size, Expand);
  the player's 80–130 % is set on a copy of the settings made at run time (`UiOptions`). In a small window it is drawn larger than
  the window asks for, so that the text stays readable (60 % of its size), as long as it still fits.
- **Input**: `UiFocus` says who has it. `Covers` (is this position on the interface?) keeps clicks, drags and the wheel from
  the tools and the camera; `IsTyping` silences the letters while a field has the focus; `IsAsking` while a question waits, or
  while the evening's report lies over a lift or trail that is half drawn. UI Toolkit's own walk through the controls with WASD and
  the arrows is off: those keys move the camera and would end in a text field.
  The tools lose their place under the pointer while it is on the interface, so the draft's card keeps what it told about that place (`DraftCard.Refresh`).
  What the pointer is on in the world is found by `WorldPicker`: guest, building, lift, trail, in that order; guests too small to see
  are not picked. Order of a frame: simulation 50–60, interface 90, camera 100, tools 200, marks over the mountain 300.
- **Pointer** (A14, D110; `Runtime/Interface/Pointer`): `GamePointer` chooses each frame how it looks by what a click or a drag would do there: arrow,
  pointing glove (buttons, and everything that can be picked), fist (the mountain, a window or something being built is dragged), turning rings,
  text mark. It only shows and decides nothing. What takes a click without being a `Button` is registered with `Kit.OnClick`, which marks it for the
  pointer; a button that has nothing to do at the moment is an `IIdleButton`. `PointerArt` cuts the pictures (40 points each, drawn at 4 pixels a point)
  out of one strip that the style sheet names (`--pointer-pictures`); `tools/pointer/draw.sh` makes the strip from the SVG files beside it.
  On a Mac `MacPointer` gives the system cursors of its own with a picture for each density, because `Cursor.SetCursor` hands over one pixel for a
  point and is blurred on Retina screens; elsewhere `UnityPointer` uses the engine's cursor at the screen's scale. Tags and tips keep clear of the glove.
- **Numbers**: what is counted for the screen lives in Core and is tested there against the simulation: `MoodSummary`, `MoodDrivers`,
  `GuestSegments` (everyone in exactly one place, by kind and by skill; adds up to `GuestAccount`), `TrailCrowds` (guests per
  hectare of a trail's own snow: busy from 12, crowded from 30), `GameSpeeds` (1, 10, 30, 420×; a new game starts at 10×),
  `GuestNames` (made-up names by the game's seed; names change nothing else). An estimate and a measured wait are always named as such ("about 6 min", "measured today").
  "Cost a day" is what a day costs as things are set now: a closed lift only its upkeep, a trail nobody can reach no grooming.
- **Opening a day**: `StatusPanel.OpenBlocker` says on both buttons why it cannot open yet: bankrupt, bills overdue (`SolvencyState.MustSettle`), more meals
  ordered than the cash can pay for, no lift, no trail back to one. The day that opens puts the menu, the report and the welcome away.
- **Alerts** (`AlertBoard`, `ResortWatch`): each matter has a key and shows once, the worst first; it is held 3 s so that a figure around its limit
  does not flicker; one put away comes back when it gets worse than it was then, or after it was over (D107). A click opens what it is about. Lines count from 8 minutes
  (urgent from 20). While the owner plans, yesterday's problems stay on the board until enough was done about them: as many free sets, spaces
  or meals more as guests went without, or more windows, counters or seats than when the last guest gave up on a line. Long waits at a
  lift stay until the next day tells, or the player puts them away.
- **Map views** (`MapViews`): waiting times, crowding, connections (what guests ski and ride, where nobody gets to, where no way leads on),
  difficulty and steepness, each with its legend. "Show steepness" while drawing a trail is the same view: the one that was on comes back
  when it is switched off or the panel closes. Snow follows with M10.
- **Letters** open the panels as well (G, O, M, V, N, Space, 1–4, Esc; tools T, L, B). The developer panels leave theirs to the
  interface while it is there (`LettersTaken`). The − and = keys no longer change a restaurant's meals: they zoom.

### Languages (D128: `Core/Languages`, `Interface/Settings/LanguageSettings.cs`, `Interface/Kit/UiFonts.cs`)
- **How a text is said**: the English words stand in the code where they are said, and `T("Reset all")` or `T("{0} for {1}", lift, price)` looks them up (`using static ChairliftCo.Core.Languages.Speech`).
  There are no keys to invent, the code stays readable, and in English nothing is looked up at all. What stands after `|` tells two meanings of the same words apart and is never shown (`T("Open|a lift")`).
  Counted things go through `Kit.Count`/`Counted`, dates through `Dates`, sentences and lists that are put together through `Together`, `InARow` and `Clauses`.
- **A new text** is `T("…")` in the code and a pair in one of the tables `Chinese*.cs` (one for each part of the game). `LanguageTests` names every text without Chinese, every pair nobody says any more, and places,
  spaces and punctuation that are wrong. Chinese is written as a Chinese game would say it, not word by word; no space is written beside a place ("关闭{0}后"), `Speech.Fill` puts one where it belongs.
- **What the simulation writes down stays English**: what guests remember, why they left, the entries of the books, the names the game gives to lifts and buildings and to its own saves. It is said in Chinese only where it is
  shown, by `Retell` (sentences known by their shape: `ChineseMemories`, `ChineseFiles`) and `Named`. So a save is the same in both languages and can be played in either, and the language changes no result
  (`AWinter_IsTheSameInBothLanguages_AndAllOfItCanBeTold`).
- **What is not translated**: the names of trails and the signs beside them (the owner's wish), what a player has named, the letters on the buildings, the name of the game, `m³`, `m²`, `km/h` and `m/s`, and the panels for development.
- **`Speech` is static** as `CultureInfo.CurrentUICulture` is: there is one language for the whole program, it is only shown and never decided on, and every small part of the interface would otherwise have to be handed it. It holds
  the choice and the table and nothing else. `UiOptions.Language` is where it is chosen and kept (`ui.language` in `PlayerPrefs`); before the first choice the game speaks the computer's language if it has it.
- **Changing it**: a switch in the corner of the title, and a page of the settings with a large card for each language, written in that language, whose tab says *Language 语言*. `TitleScreen` and `ResortUi` see the change and put
  themselves up anew (`SayAgain`) with what was open, picked, colored and typed.
- **Lettering**: Chinese signs come from the computer's own fonts, as everything else does: Heiti for reading and Hiragino W6 for bold on macOS, Microsoft YaHei on Windows, Noto or WenQuanYi otherwise. They stand behind the Latin
  fonts and take over their line height, so that mixed lines are as high as others. The text engine would thicken the lighter cut for bold text the second time it needs a sign; `UiFonts.Learn` asks for the heavy cut of all
  signs of the game's texts (about a thousand) at once when Chinese is first shown (about 0.2 s), and for those of names as they are typed or loaded. Two lists in `Interface/Resources` keep punctuation from the start of a line and numbers with what they count.
- **Typing it** (`Typing`): a Chinese name is put together by the computer's input method out of letters. While it has some in hand (`Typing.Composes`, read where Unity's text field reads them) Enter, Esc and the arrows are its own,
  so they neither end the typing nor press or close anything, and the key that ends the letters does not either; whoever reads those keys from the keyboard itself asks for it (`KeyWalk`, `TitleScreen.Keys`, `ResortUi.Keys`). The field
  is told when the letters change without a key of its own (Esc drops them), and the window with the signs to choose from is put right below the letters: Unity asks for it in the panel's units and, on a Mac, upside down.
- **Tests read English** whatever the computer speaks or was chosen on it (`TestsReadEnglish`, `UiOptions.Pinned`). `LanguageTour` goes through every window, page and card: `LanguagePlayModeTests` reads each of them for English that was
  left and for text without room, `LanguageGalleryTests` takes pictures of them (by name; `CHAIRLIFT_GALLERY` is the folder).

### Measuring, and what keeps many guests and trees fast (M13, D124: `Runtime/Benchmark`, `tools/benchmark.sh`)
- **Measuring** (13.1): `tools/benchmark.sh build` makes a player that measures itself (`PerformanceRun`, `BenchmarkBuild`), `run <name> …` starts it and
  writes `Logs/Benchmark/<name>.txt`: crowds of any size at noon (`-crowd`), bare mountains of any size (`-maps`), days one after the other (`-days`,
  `-visitors`), the same views with all trees in full and as drawn (`-pictures`) and a slow zoom that looks for a jump where simple figures change to full ones (`-zoom`).
  Every line tells whether the window was in front and how long a fixed sum took, because a covered window or a laptop on its battery spoils the figures. Everything of it stands behind `CHAIRLIFT_BENCHMARK`, a symbol only that
  build has, so no other build contains it. `TickLaps` tells where a tick's time goes; its calls are left out by the compiler everywhere else.
- **Trees by distance** (13.4, `ForestView`, `ConiferGenerator.GenerateDistant`): draws are cells of 250 m (`ForestBatching.CellMetersFor`, at most 16 × 16 on
  a larger map). A cell whose nearest edge is farther than where a pixel covers 0.75 m (870 m at 1080p with the game's camera, never under 500 or over
  1,200 m) is drawn with simple trees: four tiers of six sides, 24 to 30 triangles instead of up to 400, snow and needles taking turns around each in the
  proportion the full tree shows. Shadows beyond 200 m are those of the simple tree. A cell out of sight is not handed to Unity unless its shadow could fall
  into the picture. `DetailMetersPerPixel = 0` draws all in full, for comparison.
- **Guests by distance** (13.4, 13.5): beyond 400 m, where a guest is some five pixels high, it is a figure of about 100 triangles
  (`GuestFigureFactory.CreateDistant`), upright and facing the way it goes. This is drawing only; the simulation knows nothing of the camera.
- **Figures are lent** (13.2, `GuestFiguresView`): a figure object belongs to a guest while the guest is seen and then goes to the next, with that one's mesh.
- **A tick** (13.6): each mover keeps the segment of its route it was found on last (`Mover.Near`, handed through `GuestRoute` and `GuestTurns` by
  reference) instead of all guests on a trail sharing one; `GuestSpacing` puts last tick's order right instead of sorting anew; who is on the way to a lift is
  counted for all lifts in one pass (`GuestTraffic.CountHeading`). The routes, ways and reach were cached before (by graph version and `LiftStamp`, so that a
  closure clears them); measuring showed nothing to gain there.
- **The proof that nothing else changed**: `M13Fingerprint.ABusyMorning` (by name) hashes state, mood, lift choices and place of 500 and 2,000 guests and the cash after
  3.5 hours. Run it before and after any change for speed: the hashes must be the same to the last bit.

### The first steps (Step 14.7, D125: `Core/Overview/FirstSteps.cs`, `Interface/Hud/GuideCard.cs`)
- Seventeen steps, in the order a new player needs them: look around, click the lift; **eight places to open and have explained** (building a lift, drawing a trail,
  placing a building, Money, then the four pages of Snow: the trails' snow, snow guns, snowcats, the reservoir; asked for by the owner), with the snow guns turned on in between (D127); then the first day: wait for
  snow, open the season, set the pace, meet a guest, read the evening's report, make one thing better.
- `FirstSteps` (Core) decides from `FirstStepFacts` which one is up: a step is done when the player has really done it, whichever way, and one that is settled already
  is passed over. A place (`IsPlace`) is never passed over: the panel is asked for first, explained once it is open, and read with *Got it* or by leaving it.
  Looking costs nothing. Turning the guns on (`TurnOnTheSnowGuns`) happens in a window as well (`IsInWindow`) but is done, not read: the ring is around the depths to choose from,
  *Show me* takes up a trail that has guns, and one trail turned on is enough. The guide only looks; nothing in the resort depends on it and it never stops the game.
- `GuideCard` stands under the sign at the left, above the alerts; `Beacon` puts a breathing ring around the button or the window's tab a step is about (still with
  reduced motion). *Show me* opens the place or takes the camera to the lift or a guest, *Skip this* passes a step, the cross ends the tour. Where the places are
  only `ResortUi` knows (`GuideCard.IPlaces`).
- **It stays in sight.** Windows leave the strip at the left free while the guide is open (`Window.ClearLeft`, as far as they fit beside it, unless the player has dragged
  one); on a screen lower than 1,000 of the interface's own pixels the sign gives way while a building panel is open (`left-side--high`).
- It is offered in the welcome window (*Show me around* / *I know my way*), which is also *How to Play* in the menu. While it is open the goal is folded and at most two alerts show.
- The step reached is kept by its name per company in `PlayerPrefs` (`guide.step.<company>`), not in the save: a loaded company goes on with its tour, companies from before have none.
- Pictures of all steps at three window sizes and with the interface at 130 %: `GuideGalleryTests` by name (`Logs/GuideGallery`, or the folder in `CHAIRLIFT_GALLERY`).

### Music and sounds (Step 14.6, D119: `Runtime/Audio`, `Assets/_Project/Audio`, `tools/audio`; see `docs/SOUND.md`)
- **What it is**: one `GameSound` in every scene (object `Sound`) with a voice for the music and eight for the sounds. It knows nothing of the resort: `ResortUi` and `TitleScreen` tell it the mood (title,
  planning, day, night) and pass on the sounds that are asked for. The simulation has no part in it, and its chance (`System.Random`) is its own.
- **Deciding is apart from playing**: `MusicProgram` says which piece when, `CueChoice` what is heard of all that is asked for in one frame. Both only count time, so the tests play hours of them in a moment.
- **`CueEvent`**: a part of the interface asks for a sound by sending this event to the root of its panel (`element.Sound(cue)`), and needs no reference to anything for it. The kit's buttons, steppers, switches, tabs,
  lists, windows and cards do it by themselves. `ToolSounds` listens to the events of the three building tools.
- **`Cue`** is in the order of weight: what stands last wins its moment. A file belongs to the cue whose name it has.
- **Files**: music is streamed, sounds are unpacked when the scene loads; `SoundSetup` sets that and fills `SoundBank.asset`, as part of the scene setup. The audio buffer is 512 samples instead of 1,024, so that a click is heard sooner.

### Guest figures (`Runtime/Guests`, `Core/Guests/GuestLean.cs`)
- Step 5.2: `GuestFigureFactory.Create(equipment, jacket)` builds a guest from rounded low-poly shapes
  since the art pass (owner A5, D53): capsule limbs, ellipsoid hips, body, boots and gloves, round helmet,
  face, goggle lens and strap, darker jacket hem and collar, bindings, upturned ski tips and tails, pole
  baskets, a board with rounded nose and tail; smooth normals, vertex colors, the conifer shader; ~1,270
  triangles (the first pass was ~250 in boxes). The poses: a skier with two skis, boots, bent
  knees, forward-leaning torso, arms and poles planted behind the hands, shoulders square to the direction
  of travel; a snowboarder on one 1.55 m board in a sideways regular stance (facing its right, head
  turned 40° to look ahead), knees bent, arms out along the board, no poles. Both about 1.73 m tall
  crouched, helmet, orange goggles, dark pants, one of eight bright jackets (`Jackets`, indexed by
  `Guest.Jacket`). Figure space: origin on the snow under the feet, +Z travel, +X right.
- `GuestPose` (feet position, heading, pitch along the slope, lean) gives the rotation heading → pitch →
  roll about the line of travel, so the figure leans about its contact with the snow. `GuestLean.Degrees`
  is the balance angle atan(v² / g r) of a turn, signed by its direction and capped at 40°.
- `GuestFiguresView` draws guests per frame (`BeginFrame`, `Show(guest, pose)`, `EndFrame` hides the
  rest): one shared mesh per equipment and jacket (at most 16). Since M13 the objects are lent from guest to guest, and far guests
  have a simpler figure.
  Nothing in the scene uses it yet; movement (5.3+) will supply poses.

### Demo resort (Step 5.6a: `Core/Terrain/DemoMountain.cs`, `Core/Demo`, `Runtime/Demo`; see `docs/DEMO_RESORT.md`)
- `DemoMountain.Generate()`: a fixed, hand-modeled map (version 2, `IsDemo`) with a real small ski area's
  elevations (base pad 320.0 m, summit 629.7 m). Three passes: distance to a crest polyline and an
  inverse-distance crest height (both box-blurred, so oblique crest segments leave no creases); landforms
  from a piecewise pitch profile along the face (headwalls, bench, runout), back slope, apron, west valley
  and backdrop hill blended by soft minimum/maximum, plus gullies and detail from value noise; then scaled
  to the two elevations and leveled with `LevelPad` (starter station at map east 1,240 m). IEEE-exact
  like the seeded generator.
- `DemoResortPlan`: the lift and trail tables (5 lifts by preset and terminal points; 21 runs and 3
  connectors by name, expected rating, width, centerline points and expected ends: lift station — top,
  bottom, or a connector's starting bottom station (`DemoEnd.LiftBottom`) — or another trail).
- `DemoResortBuilder` (MonoBehaviour, linked to the terrain and both construction tools): on the first
  frame the terrain shows the demo map, builds every lift, then every trail, through the tools' own
  proposal/draft and confirm paths (trail ends on other trails go through `SnapToJunction`), with sandbox
  `Funds` swapped in and the scene's funds restored afterwards. `DemoBuildReport` lists what was built and
  every refusal with the tool's message.
- `Assets/_Project/Scenes/DemoResort.unity`: the bootstrap scene with the demo preset and the builder.

### Simulation clock (`Core/Simulation/SimulationClock.cs`)
- Fixed tick, default 0.1 simulated seconds; speed default 1.0, range (0, 100]; `Pause()` stops time.
- Bookkeeping in whole simulated nanoseconds (`long`). Each `Advance(realSeconds)` converts
  `realSeconds × speed` to nanoseconds, rounds to the nearest whole nanosecond and carries the
  sub-nanosecond residue forward. Tick decisions are integer arithmetic, so the tick count depends on
  the total time fed in, not on frame boundaries (differences only within ~1 ns of a tick boundary).
- `ElapsedSeconds` is derived as `TickCount × tick`, so it cannot drift; exact to 1 ns as a double for
  about 104 simulated days.
- Large deltas are never discarded. With `MaxTicksPerAdvance` set, extra ticks stay in a backlog.
- Rejects negative, NaN, infinite or > 1 day deltas, invalid speeds and tick durations outside 1 ms–1 h.

### Clock driver (`Runtime/Simulation/SimulationClockDriver.cs`)
- MonoBehaviour on `SimulationRoot`; calls `Step` with the unscaled time of every frame, so simulation
  speed is independent of `Time.timeScale`. No per-frame allocation, no per-tick logging.
- A frame counts for 1/15 s at most (since M10): when the computer cannot keep up, time runs slower than asked for. The
  clock itself still discards nothing it is given, and what happens does not depend on it.
- At 420× that alone would let 280 ticks into a frame, up to half a second of work with a thousand guests. So the ticks of a frame get about 1/30 s
  (`SecondsThatCount`, D126): `GuestTraffic` tells how long they took (`TicksTook`). A shorter time is believed soon, a longer one by a tenth a frame, because
  another busy program only ever makes ticks longer. Time is never held back below 30×, so the speeds up to that one are untouched.
- Inspector: tick duration (applied on creation), speed (live), start paused, max ticks per frame.
  `SimulationClockDriverEditor` shows read-only diagnostics in Play Mode.

### Bootstrap scene setup (`Editor/Setup/BootstrapSceneSetup.cs`)
- Menu **Chairlift & Co. → Setup → Create or Update Bootstrap Scene**, API
  `BootstrapSceneSetup.CreateOrUpdate(path)`, batch entry `CreateOrUpdateDefaultScene`.
- Menu **Chairlift & Co. → Setup → Create or Update Demo Resort Scene** (`CreateOrUpdateDemoScene`) makes
  `Assets/_Project/Scenes/DemoResort.unity` the same way, then sets the terrain preset to Demo resort and
  adds and links a `DemoResortBuilder`; **Create or Update Starter Resort Scene** (`CreateOrUpdateStarterScene`) makes
  `Assets/_Project/Scenes/StarterResort.unity` with that builder set to the starting resort (Step 8.2).
  `CreateOrUpdateProjectScenes` (used by `tools/verify.sh setup`) runs all three, then `TitleSceneSetup` (M12), which makes `Title.unity`, the first scene of the game, out of the demo resort.
- Ensures `Main Camera` (perspective, AudioListener, URP camera data, `OrbitCameraController` pointed at
  the terrain — reconnected if the reference is lost), `Directional Light`
  (soft shadows, URP light data), `SimulationRoot` (clock driver, resort funds) and `Terrain` (terrain view with the
  snow and slope overlay materials, inspection panel linked to the camera, forest view with the conifer
  material) and `Interface` (the player's interface: `UIDocument` with `Interface/ResortPanel.asset`, created with the theme
  `Resort.tss` if missing, and `ResortUi` linked to business, guest traffic, camera and both developer panels) and `Sound` (`GameSound` with the sound bank, linked to the interface) in
  `Assets/_Project/Scenes/Bootstrap.unity`.
- Objects are identified by `BootstrapMarker` id (`bootstrap.main-camera`, `bootstrap.directional-light`,
  `bootstrap.simulation-root`, `bootstrap.terrain`, `bootstrap.interface`, `bootstrap.sound`), not by name. Missing objects or components are added; existing
  settings and unrelated objects are left alone; the file is saved only when something changed.
- Refuses to run while any open scene has unsaved changes (the menu first offers to save).

### Release builds (`Editor/Release/ReleaseBuild.cs`, `tools/release.sh`)
- `ReleaseBuild.MacOS` and `ReleaseBuild.Windows` (batch entries; `-releaseOutput <path>`) build `StarterResort.unity` and nothing else, without
  the Development option and from a clean build cache. A failed build throws, so the batch run fails too.
- `ReleaseScene` takes `BusinessPanel`, `TerrainInspectionPanel` and `TerrainPickingMode` out of every scene that goes into a build without
  the Development option. The scenes in the project keep them, so Play Mode does. `UiOptions` gets no switch for readouts then, and the menu does not offer it.
- `tools/verify.sh build` and `build-windows` run them; `tools/release.sh` adds the player's readme (`docs/release/README.txt`), writes the game's
  proper name into the app, signs it ad hoc and zips it into `Builds/Release/<version>/` with checksums. The version is `bundleVersion` in the player settings.

## Development fixtures

| Fixture | Stands in for | Replace when |
|---|---|---|
| IMGUI terrain inspection and business panels, hidden behind the menu's "Developer readouts" switch since D96, not in built games since D108 | — (the interface took their place for players) | Kept for development |
| Flat terrain (`HeightField.Flat`) | Generated mountain, in mesh tests only | Kept as a test fixture; no longer shown in the scene since Step 1.3 |
| Terrain visible only in Play Mode | Edit-mode terrain preview | When an editing tool needs it (inspection works in Play Mode) |
| Guest roster of a set size generated up front, still used by scenes and tests without `ResortBusiness` | The day's demand (`DemandModel`, 8.3) | Kept for tests of single systems |
| The ledger is not saved | Saved games | M10 (saving) |
| Trail removal keeps the clearing and refunds nothing | Regrowth or replanting, salvage | If playtests ask for it |
| `Assets/Scenes/SampleScene.unity` (template) | Second in the editor's build list after `StarterResort.unity` (8.10), nothing opens it; releases build the starter resort alone (D108) | When the template is removed |
| `EconomyLab`, `M8Experiments` and `M9Experiments` (tests, M8 and M9 gates) | A player running the starter resort for days with one thing changed, or for whole winters; explicit, run by name | Kept for balancing |
| `MapFrame.Default` and `MountainSettings` defaults in code; seed on `TerrainView` | An authored map configuration asset | When the map size or seed must be chosen outside code (new-game setup) |
| Development loop (`TimedArrivals` off, used by the older demo tests): guests appear at the base one at a time (spacing ÷ open lifts) and never leave | Timed arrivals and departures (the default since 6.8) | Kept for tests of lift and run choice |
| Operating day 9:00–16:00, last admission 15:00, last chair called 15:30: settings, not yet the player's choice; the clock's 0 at opening; arrival bands a starting set | Night skiing, hours the player sets | After M9 |
| Parking (7.7): one car per guest (no parties), 200 to 400 spaces a lot by size (all 400 are drawn), the lot nearest the base first; cars are not drawn arriving or leaving and the drawn cars do not follow the count; guests start at the base, not at their lot | Parties sharing a car, cars on the roads and in the drawn places, walks from the lot | M8 (attendance), art polish |
| Guests leave exhausted at energy 15 % or below satisfaction 40; nowhere to rest | Resting in the lodge before deciding | M7 |
| Staff recovery is instant (logged with where it happened) | Staff and vehicles that take time | M11–M12 (staff) |
| Walks between lifts as straight lines through the base pad's center and station centers, drawn as the skiing figure at 1.3 m/s; base walks reach lift bottoms within 100 m of the pad | Walking paths and a walking pose | M7 (7.3 walking paths), art polish (D29) |
| Lift wait boards as dark placeholder panels with OS-font lettering | Styled resort boards | Art polish (D29) |
| Run and lift choices weigh difficulty, novelty, length, walks and waits, not needs | Choices by hunger, fatigue and spending intent | M7 (somewhere to eat and rest) |
| Rest requests stay pending (meals served and paid since 7.4, tickets since 7.5, rentals since 7.6) | Resting in the lodge | Playtests |
| Rental desks (7.6): lodge 60 and rental shop 120 sets; no sizes or kinds of gear; a set is returned the moment its guest departs (no line to return) and tuned at once for a flat $5 (8.6), it never wears out | Gear by size, sets to replace | If playtests ask for it |
| Ticket windows (7.5): no opening hours; a passholder is scanned at once (only holders of a valid pass come, 8.4) | Gates, sharing and fraud | If playtests ask for it |
| Operations (7.8, D81, D82): 45 s a sale, 120 s a fitting, 60 s to plate a meal, patience ranges, lunchtimes, staff ratios, all provisional; a guest that went without a meal does not look for one again that day; staff are counts by role; guests in a ticket or rental line are not drawn; the restaurant line moves on the tick (0.1 s), not at the exact second a station frees | Balanced service times, figures standing in line | Playtests, art polish |
| Facilities are built (7.3) with gameplay costs, seats and limits; no grading; a larger one looks the same (8.7); walking paths are straight and not part of the guests' graph; selling a building brings half of its worth (8.10), lifts and trails cannot be sold | Larger models | Art polish |
| Restaurants (7.4): ingredients $7, 30 min at the table, 5–20 min in line at most (by guest, since 7.8), 100 and 60 meals by default, all provisional; one day (opens at the first tick, closes at 16:00); guests reach a restaurant at once and are not drawn while there (the walk there and back is added to the meal) | Balanced prices and costs, a menu, days that repeat, figures walking the paths and sitting at their seats | M8 (economy), M9 (calendar), art polish |
| Need rates and thresholds (D68) a starting set, timed from the clock's start | Tuned rates over an operating day | 6.8 (operating day), playtests |
| Satisfaction points (D69) a starting set; every guest starts at 70 | Tuned weights; reputation from departing satisfaction | Playtests, M8–M9 (reputation) |
| Riders drawn as the lift's placeholder rider meshes | Each guest's own seated figure and jacket | Art polish (D29) |
| Demo resort map and `DemoResortBuilder` (Step 5.6a) | A saved resort to load for tests and demos | Kept as a demo fixture; the builder can give way to loading a saved game once saving exists (M10) |

## Decision log

| # | Date | Decision | Impact |
|---|---|---|---|
| D1 | 2026-12-25 | Unity 6000.4.6f1 (installed) with URP from the Universal 3D template; packages resolved to URP 17.4.0, Test Framework 1.6.0, Input System 1.19.0 | Pinned in `ProjectVersion.txt` and `packages-lock.json` |
| D2 | 2026-12-25 | Removed auto-added Ads, Purchasing, Analytics and Multiplayer Center packages and template tutorial assets | Smaller baseline; no services dependencies |
| D3 | 2026-12-25 | Project renamed from "Peak Empire" to **Chairlift & Co.** (repo/folder `ChairliftAndCo`, namespace `ChairliftCo`, design doc `Chairlift_and_Co.md`) | Material change to the brief's title only; design content unchanged |
| D4 | 2026-12-25 | Core is engine-free; it will need its own small math types instead of `Vector3`/`Mathf` | Simulation testable without Unity; deterministic by construction |
| D5 | 2026-12-25 | Clock counts integer nanoseconds with carried rounding residue | Frame-rate-independent tick counts; documented ~1 ns limit |
| D6 | 2026-12-25 | Added a PlayMode test assembly in Step 0.3 | Allows checks inside the real Update loop; excluded from players |
| D7 | 2026-12-25 | Batch verification through `tools/verify.sh` (macOS bash 3.2 compatible) | Windows equivalent deferred to M14 |
| D8 | 2026-12-25 | `verify.sh` fails only on compiler errors in project code; errors under `Library/PackageCache` are reported separately | A fresh clone's transient ShaderGraph import errors no longer fail `compile` |
| D9 | 2026-12-25 | Committed the URP 17.4 upgrade of `Mobile_RPAsset.asset` (missed in d962acd) and added `.gitattributes` | A fresh clone opens with no modified files |
| D10 | 2026-12-25 | World origin at the map center, Y = elevation above sea level; map and grid spaces measured from the south-west corner | Camera and terrain share one frame; the bootstrap camera's stored pose (y 450, z −650) is replaced at runtime by the orbit controller's home view since Step 1.7 |
| D11 | 2026-12-25 | Terrain randomness from an own SplitMix64 with named streams; generator limited to IEEE-exact operations; generator version + golden checksum test | The same seed gives bit-identical terrain on every runtime; any intentional change must bump `MountainGenerator.Version` and the golden value |
| D12 | 2026-12-25 | Ridges combine by maximum, valleys subtract; mountain kept off the southern 25 % of the map | No summit spike from overlapping ridges; a gentle base area stays free for the base lodge and lift bottoms |
| D13 | 2026-12-25 | Terrain detail is bounded value noise blended into the relief before scaling, weighted by relief, with the noise key drawn after the layout | Elevation limits, peak and layout stay exact; the apron stays buildable; detail can be turned off to reproduce version 1 |
| D14 | 2026-12-25 | Base buildings in one east–west row on a level pad, blended by the narrowest ring that keeps added grade ≤ 10 % | A row keeps the pad shallow uphill (cut/fill 3 m instead of 5.5 m); wider rings measured worse because they flatten the mountain foot; footprint sizes are proposed defaults |
| D15 | 2026-12-25 | Height queries interpolate on the mesh triangles, not bilinearly; slope from a configurable central-difference window; grade sign positive uphill | Placed objects match the visible surface exactly; one sign convention for every caller; window width decides how much one sample can matter |
| D16 | 2026-12-25 | Camera math in an engine-free rig fed by a per-frame `CameraInput`; controller reads devices directly instead of an Input Actions asset; ground clamp raises the camera rather than pushing it back | Clipping and zoom behaviour are unit-tested without devices; fewer assets until key rebinding is needed; raising keeps the focus and the player's framing |
| D17 | 2026-12-25 | Slope overlay as per-vertex band colors from `SlopeOverlayMap` with a small URP vertex-color shader; inspection panel in IMGUI | Colors are computed from the same query as the panel, so display and query cannot disagree; IMGUI keeps development tools out of the future game UI |
| D18 | 2026-12-25 | Generator v4: peak 940–970 m (owner choice), summit at v 0.90, valley heads lowered and faded in; M1 gate checked by a corridor search with the 30 m slope window | At 1,060–1,090 m no summit-to-base route stayed under 30° (gentlest 31.1°); profile changes alone moved it by about 1°, while lowering the peak to 940–970 m gives 26.4° on the default seed and ≤ 28.6° on 63 seeds |
| D19 | 2026-12-25 | Faceted snow as lighting from a jittered coarse facet lattice read from a per-view height texture, not by changing the mesh | The 4 m mesh is too smooth for visible facets, and the mesh must stay exactly what `TerrainQuery` interpolates; whole-sample lattice corners keep facets on true heights, and one global lattice makes chunk borders seamless by construction |
| D20 | 2026-12-25 | `verify.sh` runs tests with the GPU (`-nographics` only for compile, setup and build); rendering tests assume a graphics device | Shading can only be checked by rendering; with the Null device the tests are inconclusive instead of failing |
| D21 | 2026-12-26 | Rock decided per sample from the overlay slope with a threshold (32°) and soft band, shown per facet through the terrain texture | One rule for display and any future query (coverage = share of samples ≥ threshold, so raising it never adds rock); per-facet mixing keeps the low-poly look; the threshold changes at runtime without new meshes |
| D22 | 2026-12-26 | Conifers generated procedurally in Core from a variant number (three forms, six standard variations), flat-shaded with per-part vertex colors and one shared vertex-color shader | Original shapes with no external assets or licenses; mesh data is testable without Unity; one material for every tree keeps batching simple later |
| D23 | 2026-12-26 | Trees placed on a jittered cell grid with a fixed number of random draws per cell, using grades and IEEE-exact arithmetic, with a golden checksum | Positions will matter to trails and clearings, so they must reproduce on every runtime; fixed draws make thinning and local edits stable; one tree per cell gives a guaranteed minimum spacing without a costly Poisson search |
| D24 | 2026-12-26 | Art direction: bright, clean miniature mountain — white snow with soft blue shadows, warm sun, sky gradient and haze, rounded brightly dressed guests, simple lifts with accent colours | Owner's choice of feel; all models, palettes and interfaces stay original. Snow contrast and brightness are retuned together with lighting in Step 2.6; guests, lifts and buildings follow it from their first version |
| D25 | 2026-12-26 | Tree exclusion as named zones (rectangles, corridors) scaling the keep probability, with a 4 m trunk clearance; starter sites protected by default: base pad, a 600 m lift line straight north from the lower station and its top station | Clearings and protected sites can only remove trees, never shift the forest; trails and buildings later add zones of the same kind; the starter lift layout is a provisional default for the inherited scenario (Step 8.2) |
| D26 | 2026-12-26 | Atmosphere from a gradient sky and original low-poly clouds; only a faint far haze (owner's choice); clouds kept on a ring outside the map; sun shadows to 1.5 km on PC | Nothing hides the playable mountain; the edge of the map fades into the sky; trees read through their shadows at every zoom; weather clouds are deferred to the weather system |
| D27 | 2026-12-26 | Trees drawn with GPU instancing (one draw per variant per 500 m cell, submitted per camera), not combined meshes or per-tree objects | Draw calls fall 24× in the home view with little memory; per-tree objects stay as a fallback; coarse cells trade some extra triangles for few draws |
| D28 | 2026-12-26 | Forest layout v2 for the M2 gate: 10 m cells, density 0.9, 65 % groves (17,968 trees on the default seed, was 7,813) | At v1 the starter lift line was cleared but forest beside it covered only 5.4 % of the home-view pixels, too faint to read; v2 doubles it (9.9 %) and costs one extra instanced draw |
| D29 | 2026-12-26 | Gameplay before art polish (owner): complete the playable loop M3–M8 first; new models (lifts, guests, buildings) start as simple readable placeholders in the art direction's palette | Faster path to a playable resort; art detail is refined later without changing simulation code, since visuals stay separate from Core |
| D30 | 2026-12-26 | One terrain picking path: an engine-free `TerrainPicker` returning a `TerrainPick` value (explicit invalid on a miss), shared by inspection, camera zoom and construction input; input modes take a per-frame `PointerFrame` and distinguish click from drag by pointer travel | Every tool sees the same point, elevation and land; hover can never show a stale result; construction tools are unit-tested without devices; left-drag panning and click-to-select coexist |
| D31 | 2026-12-26 | Trail centerlines as centripetal Catmull-Rom through the control points, evenly resampled per span, with crossing spans eased toward their chords | Passes through every point the player placed; centripetal knots cannot loop or cusp within a span, and easing removes the remaining crossings between spans at short hairpins (21 of 405 test drafts) while uniform knots looped in 60; a loop the player draws stays visible and is reported |
| D32 | 2026-12-26 | Uniform trail width per run (8–60 m, default 24 m); corridor self-intersection = turn radius below half width, crossing edge segments, or the trail returning within one width of itself after more than a half turn of the corridor | Covers folds at tight turns, near passes and crossings with one cheap pass; the problem is shown where it is, so the player can widen, narrow or move points; per-section width and narrow-corridor adjustments can come later without changing the check |
| D33 | 2026-12-26 | Trail surface = its own mesh draped over the terrain (2 m grid, 8 cm lift, triangles raised over terrain bulges, depth offset), not a terrain texture or decal | Exact to the 4 m terrain on steep bends with no gaps or flicker near or far (tested by rendering); cheap to rebuild while dragging; keeps terrain chunks untouched until a trail is built; grooming/snow state can later drive the same mesh's material |
| D34 | 2026-12-26 | Building a trail clears trees incrementally: a hard-edged path clearing removes exactly the trees within the forest clearance of its corridor, without placing the forest again; trees to be cut are highlighted beforehand | Identical to a full rebuild (tested) but ~20 ms instead of a full placement, and trees elsewhere never move; the preview uses the same distance code, so what is highlighted is what is cut; cancel touches nothing because the draft never changes the forest |
| D35 | 2026-12-26 | Trail pitch = descent angle along the trail over a rolling 30 m of horizontal distance (far end interpolated), not the terrain's fall-line slope; uphill stretch = a window climbing more than 2°, a warning, not a block | Matches what a skier following the trail meets (a traverse is gentler), so the player can ease a run by routing it; the window keeps one noisy sample from deciding difficulty; short pitches are averaged as designed; uphill is legal while drafting because routes are validated before opening |
| D36 | 2026-12-26 | (The average pitch instead of the steepest since D118.) Difficulty = the design's provisional bands on the steepest sustained 30 m pitch, then one-level adjustments (narrow corridor under 12 m raises blue and harder); the rating carries its deciding factor and is always shown with its symbol | One readable rule the player can act on (ease the steepest pitch or widen); adjustments stay explicit so obstacles can join later; symbols keep the rating readable without color |
| D37 | 2026-12-26 | Cash as whole dollars spent all-or-nothing through one `Funds` object; a trail's price is quoted from its surface area and cleared trees, and every check runs before anything changes | A refused or cancelled build cannot leave money, trees and trails out of step (tested for each refusal); prices are proposed defaults to tune in M8; sandbox only lifts the cash check |
| D38 | 2026-12-26 | Trails connect only where the player puts an end on another trail (it snaps to that centerline and records trail and distance); a trail another one joins cannot be removed; removal keeps the clearing and refunds nothing | Matches the owner's rule that crossings never connect; the graph (M6) can be built from recorded junctions without guessing; nothing dangles after a removal |
| D39 | 2026-12-26 | Trail signs as named panels like real resort signs (owner): difficulty-colored panel, white badge with the symbol, the player's trail name; letters from an OS font with a small depth-tested text shader instead of TextMesh Pro | Readable, recognisable signs now (still placeholder shapes per D29); OS fonts draw names in any script the player types, Chinese included; no TMP import; lift signs (white panel, black pictogram and text) follow the same builder in M4 |
| D40 | 2026-12-26 | Lift terminals are proposed as plain data (`LiftProposal`) and checked in Core into errors, warnings and info; footprints default to the starter reservations (16 × 12 m); each starter reservation accepts only its own terminal; the preview never claims a lift is buildable | Same draft/check/view split as trails, testable without Unity; one footprint size keeps the starter lift valid on its own sites; warnings let the player choose steep or long lines while errors stop impossible ones; clearance, towers and cost (4.2–4.9) add to the same report |
| D41 | 2026-12-26 | Line clearance is checked on the straight line 8 m above both terminals against an 8 m minimum; stretches short of it are warnings ("ridge" when the ground rises through the line), not errors | Even and concave slopes pass and only bulges toward the line are flagged; towers (4.3) are what clear ridges, so 4.2 reports where and by how much the line must rise, and 4.3/4.9 turn whatever towers cannot fix into errors |
| D42 | 2026-12-26 | Towers are placed automatically by a greedy rule (farthest clear span, lowest working height, one raise when stuck) under 100 m span and 8–20 m height limits; a line they cannot carry is an error, ridges they carry become info | Keeps the player on terminal choice (the design's "preview towers") with a predictable, testable layout; limits are editable game rules; greedy can miss a layout a search would find on extreme terrain, which shows as an error naming the spot, not a bad line |
| D43 | 2026-12-26 | One closed haul-rope loop: up strand on the right looking uphill, down strand on the left, 5 m gauge, horizontal half turns of radius 2.5 m at the terminal line height; parabolic sag of 2 % of the span, kept clear by tower placement (standard 10 m towers, 5 m clearance right at the terminals) | One list of points around the loop is what chairs (4.6–4.7) will travel along; continuity is checkable at both turns; sag and both strands are included in the clearance guarantee instead of being checked after the fact; gauge and sag ratio are editable defaults |
| D44 | 2026-12-26 | Stations face their line; guests use four anchors on the up-strand side — lower entry behind the station and load in front of the bullwheel, upper unload before the bullwheel and exit off the side — placed by fixed offsets from the footprint | Guests (M5) and the network (M6) get explicit points with facings instead of guessing from geometry; one side for loading and unloading matches the up strand (D43); offsets are editable defaults; mirroring the side is left for later |
| D45 | 2026-12-26 | Lift models are presets of seats, line speed and dispatch interval (double, fixed quad, express quad); chairs are built from one box layout per seat count, one seat and back per rider, and spaced evenly around the whole loop at speed × interval | Capacity follows from data that 4.8 can price and compare, and visible seats always match it because the mesh is generated from the seat count; one mesh per seat count keeps hundreds of chairs cheap; detachable express chairs only space wider for now — detaching at the stations comes with circulation (4.7) |
| D46 | 2026-12-26 | Chairs circulate as a pure function of simulation time: all clamped to the rope at line speed, chair k at k × spacing + speed × t along the loop; the view interpolates within the tick; express chairs keep line speed through the stations for now | Spacing through the turns is preserved by construction and testable exactly; nothing per chair needs ticking or saving, and any speed or time skip lands in the same place; detaching (slower chairs, bunching in the stations) changes spacing and is left for when boarding needs it (M6) |
| D47 | 2026-12-26 | The dispatch interval is exact and the line speed gives way: a loop gets ceil(loop / spacing) chairs and runs at spacing / interval, at most the rated speed; ideal capacity is seats × 3,600 / interval; actual throughput is counted from boarding events at the load point | The design defines capacity by dispatch, so every line reproduces the table exactly while speed only changes the ride; slowing by under one chair in a lap (~1 %) is invisible and never exceeds the rating; counting boardings rather than computing makes empty seats and closures show up in the numbers later (M6) |
| D48 | 2026-12-26 | Lifts are priced part by part from the checked line (proposed defaults: terminals $8k/$5k, towers $1k + $60/m, rope $6/m, chairs $100/seat, detachable ×2 terminals and ×1.5 chairs, $40/tree) and built all at once with Enter; one blocking reason is shown, chosen by a fixed rank rather than list order; built lifts block terminals on them or under their line | One reason ranked by what to fix first keeps the message actionable (moving a terminal off protected land is pointless while the line runs downhill); building all-or-nothing like trails keeps cash and trees consistent; with $50,000 the starter double line is just affordable and quads are a goal to save for, all editable |
| D49 | 2026-12-26 | A built lift runs as an operation advanced by rope passes (not per-chair ticking): closing stops boarding and drains, stop holds rope and riders, removal needs an empty line; riders are a deterministic development fixture (a fixed share of seats) until guests board in M6; removal refunds nothing and keeps the line cleared | Exact passes make draining and throughput independent of frame or tick slicing, matching D46; the fixture exercises stop, resume and removal with people aboard as the step requires, and is replaced by real boarding without changing the operation; no refund keeps building a deliberate decision, like trails |
| D50 | 2026-12-26 | (40 m, and joined whichever was built first, since D121.) Trails join lifts by recorded ends: a trail starts at a lift's top station or ends at its bottom station when its end point is within 15 m of that terminal's footprint; a loop is a chain of built trails from a lift's top station back to the same lift's bottom station through recorded merges and forks downhill of the entry, working while the lift is open | Same explicit-connection rule as junctions (D38, owner: only deliberate connections count), so the M6 graph reads loops from data instead of guessing from geometry; 15 m lets the player put the end beside the terminal without hitting its footprint; skiers never climb to a fork above where they came in; a loop is checked, not yet skied — guests and trail opening come in M5–M6 |
| D51 | 2026-12-26 | Guests are drawn per id (`ForItem(seed, Guests, id)`), looks from a separate cosmetic stream; ids from 1 never reused; one state per guest changed only through the roster, which keeps the per-state counts | A guest stays the same whatever order or batch size the roster grows in, so later arrivals and saves (M10) cannot reshuffle existing guests; changing a jacket palette cannot change skills or results (design: cosmetic randomness never changes receipts); counting by state at the only place states change makes "never in two places" checkable at any tick |
| D52 | 2026-12-26 | Guests are box-built figures with shared meshes per equipment and jacket (16 at most), posed each frame by one transform: heading, slope pitch and a lean from the turn's balance angle (capped at 40°), pivoting at the feet; no skinning or per-limb animation yet | Skier and snowboarder read apart by their gear and stance (poles and square shoulders vs one board and a sideways body), which is what the step asks to inspect; one transform per guest keeps 500 guests cheap (M5.10) and the lean follows from speed and radius that movement provides; limb animation and distant cheaper visuals wait for art polish (D29) and M13 |
| D53 | 2026-12-27 | Ski-area art pass inside Step 5.2 (owner A5–A7): smooth snow with layered world-space relief that fades by pixel footprint (facets kept as a mode), forest layout v3 with clumped groves and clean meadows, a lower side sun (32°, from the ESE) upgraded in old scenes, corduroy lit as relief on trails with a berm and an always-visible edge line, rounded guests (~1,270 triangles) | The owner found the faceted mountain did not read as a ski area and asked for rounder guests and groomed vs off-piste contrast now; relief in the shader needs no new geometry, keeps `TerrainQuery` and the simulation unchanged and stays calm far away; one shared mesh per guest kind keeps 1,270 triangles affordable for a hundred-odd guests, with a cheaper distant mesh in M13 |
| D54 | 2026-12-27 | Guests move by distance along a route polyline, advanced only on fixed simulation ticks and drawn by interpolating between the last two ticks; arrivals carry their exact time; until lifts and arrivals exist, guests ski each built trail from the top in spaced departures and return to the expected pool at the bottom | Distance along a path is what the design asks for and what later steps change (speed by pitch and skill, spacing, lift rides); ticking makes positions and arrival order independent of frame rate and clock speed (tested at 24–240 fps, jitter and hitches), interpolation keeps motion smooth at any frame rate; the temporary loop makes the movement visible in play without inventing lift or arrival behaviour early |
| D55 | 2026-12-27 | Varied turns as a seeded sideways offset from the trail's centerline (lane + main turn + drift, eased at both ends), bounded by half the trail width less a 1.2 m margin and by a 9 m minimum radius; movement advances the centerline by ground speed over the line's stretch | The bounds are guaranteed by construction (the wave never exceeds 1), so every guest stays inside even an 8 m trail without collision checks; lanes spread guests across wide trails; skill changes the rhythm; keeping distance along the centerline as the state keeps arrivals, spacing (5.6) and junctions simple while guests still cover their speed in ground |
| D56 | 2026-12-27 | Speed from the pitch of each guest's own line and its skill: a square-root rise from the skill's minimum (flat, uphill) to its maximum (at the skill's full-speed pitch and steeper), a seeded per-guest share of the maximum, limited acceleration and braking, read from the route's own elevation profile | Clamping the target and every step to [min, max] enforces the limits by construction; the square root gives gentle runs believable speeds (about 20 km/h on a 5° green) while steep runs separate the skills; measuring pitch along the guest's line makes turning a natural speed control; elevations stored on the route keep movement inside Core and free of terrain queries per tick |
| D57 | 2026-12-27 | Local spacing on map positions: follow the guest in your way at its speed plus spare gap over a 1.2 s headway, the one further behind yields when two converge, a 1 m/s floor, and a sideways step to pass slower guests; kept deliberately simple | Map positions make merges and shared snow work without knowing routes; the "further behind yields" rule means two guests never hold each other up; the floor guarantees every queue drains; stepping aside removes long follow chains; the owner asked that guest movement stay simple (management is the focus), so no further realism is planned |
| D58 | 2026-12-27 | A fixed demo map modeled on a real small ski area (owner: Crotched Mountain, relatively 1:1), selected by a `TerrainView` preset and built by a component that drives the real lift and trail tools with sandbox money; real names only in docs, original names in game | Tests and demos get a realistic resort (real elevations, lift types, a blue-heavy layout with black shortcuts between blues, as the owner asked) without touching the seeded map or the scenario; building through the tools means every lift and trail passes the player's checks, and a test fails with the tool's reason if a later rule change breaks one; hand-modeled terrain instead of a DEM avoids external data and keeps the map reproducible |
| D59 | 2026-12-27 | Boarding queues live on the lift's operation and are strictly first in, first out; chairs passing the load point take guests from the front, one per seat, and a listener hears each boarding and unloading; lifts carrying guests are advanced on the simulation ticks and arrivals of one tick join queues in time order | First-in order and "never two guests on a seat" hold by construction and are tested over hours; the 4.10 operation and its exact rope passes stay the one place that moves chairs, simulated riders remain for lifts without guests; queue state only changes between ticks, so the lift tool advancing chairs every frame cannot change who boards (identical at 30 and 144 fps) |
| D60 | 2026-12-27 | Until M6, a descent is planned at unloading by a seeded draw: an even choice among runs from the top station, each fork taken with probability 0.5, merges followed, ending at the queue of the lift at the last trail's bottom; one polyline from the unload point to the next queue entry | Uses only the recorded junctions and lift ends (D38, D50), so guests never cross trails that are not joined; every trail in the demo is skied and no guest is lost; kept simple as the owner asked (management is the focus): no skill, preference or wait in the choice yet, so guests gradually gather on lifts whose runs lead back to themselves until M6 chooses lifts and runs |
| D61 | 2026-12-27 | Guests are drawn from four profiles (first-timer, day visitor, passholder, enthusiast), each with its own skill weights, snowboard, pass and own-gear shares, a triangular budget range in whole $5 and even patience and variety ranges; the profile is the first draw of the guest's own sequence | The design asks for beginners who favor gentle runs, experts who value variety and passholders who still buy lunch or rent; profiles keep those links (a first-timer rents and holds no pass) that independent draws would break, while settings stay plain data that tests check over 20,000 guests; a triangular budget puts most guests near the middle without long tails, and drawing the profile first keeps each guest independent of how the roster grew |
| D62 | 2026-12-27 | The resort graph has the base, lift stations, trail junctions, station sites and open trail ends as nodes and lift rides, trail pieces and walks as directed edges; trails split only where another trail starts or ends on them; walks join the base with lift bottoms within 400 m of the base pad and stations of different lifts within 60 m | The design asks for directed edges with intersections only at intentional junctions; deriving junction nodes from `TrailEnd`s alone means crossing lines can never connect; a junction at a trail's end is that end, so forks at a start never make zero-length pieces; on the demo the Summit Express and West Ridge Quad bottoms lie 211 m and 346 m from the pad, and a shorter base walk would leave arriving guests unable to reach the summit, while real base areas span a few hundred meters; player-built paths can replace the distance rule in M7 |
| D63 | 2026-12-27 | Reachability is two sweeps over the allowed edges, forward from the start and backward from the goal; a lift or trail is cut off when its start is unreachable or its end does not lead back, and is reported with the place where guests would be stranded; filtered-out lifts and trails are not reported themselves; shortest routes use Dijkstra over meters with ties by node index | Two sweeps answer every "can a guest get there and back" question for one filter in linear time, so skill groups and closures are checked the same way; naming the exit and the reason tells the player what to build; reporting a closed lift or a black run for beginners would flood the list with intended exclusions; meters are a stand-in for travel time until run choice (6.4) and waits (6.5) supply costs |
| D64 | 2026-12-27 | Run choice: every way down from a lift top to a lift bottom or the base is an option; options with a run above the guest's skill (green, blue, black, any) are rejected; the rest score length-weighted liking of their difficulties + 0.6 × variety × the share not yet skied today + 0.3 × a seeded draw per guest and decision; with nothing suitable the easiest way is taken and marked forced; arrivals send a guest only up a lift with a way down they can ski. Replaces D60 | Judging the whole way down, not the first trail, is what rejects a blue that ends in a black; the liking table makes beginners keep to green, intermediates favour blue and experts black, and variety times novelty makes enthusiasts spread over runs while loyal guests repeat favourites; the draw keeps similar guests from all taking the same run; forcing the easiest way rather than stranding keeps every guest accounted for and gives 6.7 a reason to deduct; filtering at arrival keeps forced descents at 0 on the demo |
| D65 | 2026-12-27 | Lift choice: at the base and wherever a descent ends, the guest chooses among every lift whose bottom it can walk to; waits are estimated from the line and those heading there first, less the chairs passing during the walk; lifts closed, without a way down the guest can ski, or with a wait beyond its patience are rejected (unless every line is too long); the rest are compared by the best way down's appeal × meters over walk + wait + ride + descent time, times 1 + 0.1 × a seeded draw; arrivals appear at the base and walk to their lift | A rate per round puts walks, waits, ride speed and run length on one scale, so the same rule moves guests from a crowded lift to an empty one, to a fast lift worth a walk and to new runs, without hand-tuned weights between minutes and liking; patience (6.1) becomes a hard limit with a reason the inspector can show; counting only guests who get there first keeps the estimate honest for a guest who must walk; choosing at each bottom replaced "queue for the lift you skied to", which let guests drift onto small lifts whose runs return to themselves |
| D66 | 2026-12-27 | Connector trails (owner, Step 6.5a): a trail may start at a lift's bottom station and glide one way down to another lift's bottom (or onto a trail); it is a trail in every other respect. Base walks shrink from 400 m to 100 m of the pad; guests reach a lift by the quickest mix of walks and the connectors their skill allows, timed at their pace on each connector's pitch, and travel there leg by leg (walking, then skiing) | The owner asked for links between lifts that guests ski rather than long automatic walks; making them ordinary trails reuses drawing, rating, cost, signs and the graph, so a player links lifts with the tool they already know; one way downhill keeps every trail a descent; walking only beside the base makes the base-area layout a design decision; timing connectors like skiing (not walking) is what makes a far lift worth choosing |
| D67 | 2026-12-27 | Wait boards and spreading (owner, Step 6.5b): a board at each lift's bottom station shows the wait for a guest joining now in whole minutes; in lift choice, guests raise lifts they have not ridden today by 1 + 1.5 × variety × novelty, and guests above beginner leave green-only lifts to beginners while another lift suits them | With short lines every guest took the summit express (the Starter and Schoolhouse Doubles carried 0 riders in 1.5 h); the owner asked for visible waits and guests who spread over the lifts, except the beginner lifts. A per-guest random liking per lift was tried first and dropped: with two identical lifts 28 % still took one with a 4½-minute line. Novelty from today's history uses the variety trait the design gives experts, leaves a new guest's choice (and wait avoidance) untouched, and explains each move in the inspector |
| D68 | 2026-12-27 | Needs (Step 6.6): hunger and energy run 0–1, start from a stream of their own and change per hour by state (hunger +0.10, +0.08 more skiing or walking; energy −0.30 × skill effort skiing, −0.25 walking, +0.06 riding); a day guest asks for a ticket and a guest without gear for a rental on arrival, anyone for a meal at hunger 0.65 and a rest at energy 0.30, once until the need falls back; a request counts in the intended spend only if the rest of the budget covers it, and nothing is charged until services fulfil it | The design lists hunger and energy among a guest's attributes and charges once at fulfilment; with no services before M7, requests record what guests want and plan to pay without touching the cash. State-based rates make the needs follow what guests do (beginners on skis tire fastest) and stay reproducible; on the demo first meals come 2½ h after arrival (median 3½ h: lunchtime once the day starts at 9:00 in 6.8) and first rests about 2½ h in. Re-arming stops a request every tick; over-budget wants stay visible for satisfaction and pricing |
| D69 | 2026-12-27 | Satisfaction (Step 6.7): every guest starts at 70 and each experience adds an event with its driver, points and reason — runs add (decaying, by liking, plus new trails by variety); waits beyond half the patience, impatient choices, long walks, forced runs, no way down, unaffordable wants and each half hour hungry or tired with nowhere to go deduct by fixed rules — and the score is the start plus the events, kept within 0–100 | The step asks to explain each deduction: an event log with a reason per event explains any score exactly and gives the departure reason (the driver that took the most) for 6.8. Decaying run enjoyment keeps a long day from outweighing everything (at most +20); comfort tied to each guest's patience makes the same wait cost a passholder more than a patient first-timer. Rules over a log stay deterministic and cheap; weights are a starting set for playtests |
| D70 | 2026-12-27 | Arrivals and exits (Step 6.8): guests arrive at seeded times in bands of a 9:00–16:00 day and are admitted only if their budget covers ticket and rental and a lift they can ski from is open, else turned away with the reason; at decision points they go home once the day is over, at 15 % energy or below 40 satisfaction, walking or skiing to the base, riding a lift with a way home, or brought back by staff; a closed lift's queue is drained at once, each guest choosing again; every departure is recorded with its reason | The design admits or turns away with a reason, replans at closures and decision points, records satisfaction, spending, runs, waiting and the main reason on departure, and recovers guests with no reachable exit. Deciding only at decision points keeps guests out of two places at once and needs no mid-route replanning; draining the whole queue in one step, in order, is what "without duplicating riders" checks. Riding home before calling staff keeps recoveries for real dead ends (none on the demo); instant recovery and fixed hours are fixtures until staff and the calendar exist |
| D71 | 2026-12-27 | Art pass 2 (owner A9): groomed runs are painted by the terrain shader from a map-wide distance field instead of being drawn as strips; relief is baked once per mountain; built lifts are generated models with the rope drawn down to boarding height at the stations; crags, snow-laden trees and a cut map edge; MSAA 4× | The owner found the picture far from the wanted look and asked for fine polish of mountain, runs, lifts and the join between run and mountain. Strips on top of the snow can only meet it at a hard edge and flicker where they cross; one surface can blend, merge and be edited by name. The real rope comes down at stations, but lowering the checked line would change clearance, costs and timing, so only the drawing follows it. Replaces D33 for built runs; the run being drawn keeps its strip. Everything stays procedural and cosmetic: no imported models, own random stream, no effect on the simulation |
| D72 | 2026-12-27 | Facility footprints (Step 7.1): a catalog of five facilities (lodge, ticket office, rental shop, restaurant, parking lot) placed by a turned rectangle with one entrance in the middle of its front side and an approach strip in front; facing in 15° steps; the preview shows the way from the approach to the base and whether the entrance faces it; a click records the footprint, refused only off the map | The step asks to preview rotation and access; the design keeps service points separate so a combined lodge and a later restaurant share logic, so each facility is its own kind with services in words for now. One entrance per facility is the least that lets 7.2 reject blocked entries and 7.3 join walking paths; the approach strip gives them the ground to check. Showing the way to the base, not refusing, keeps 7.1 to its boundary: ground, overlap and entrances are 7.2. [B] because [F] already tilts the camera |
| D73 | 2026-12-27 | Lift models to choose from (owner A11): two presets added, Express six (6 seats, 5.0 m/s, 6 s, 3,600/h) and Gondola (cabins of 8, 6.0 m/s, 10 s, 2,880/h); each preset has a carrier (chair or cabin) and a role (lower mountain, mid-mountain, base to summit) that advises and never refuses; cards with a picture of every model while the lift tool is on; chairs of detachable lifts and guests entering cabins are drawn at walking pace in the stations; the demo's Summit Express is a gondola | The owner set the roles and asked for a picture per model so the player can choose. The simulation stays one even line at one speed: a slower station would change spacing, capacity and every timing test, so slowing down (`LiftDisplayPace`) and walking onto the deck and into the cabin (`CabinBoarding`) only change where things are drawn, and meet the simulation at the load and unload points. Pictures are rendered in the game from the real models, so they cannot go out of date and no image files are stored. The cards are a canvas because IMGUI shows pictures washed out in linear color; it stays owned by the inspection panel until M11. Role as advice, not a rule, keeps the choice the player's. Cabin costs are placeholders like the others (terminals ×3, towers ×1.25) until M8 balances them |
| D74 | 2026-12-27 | Facility placement check (Step 7.2): one Core check lists every reason a footprint cannot go somewhere — off the map, ground under it varying by more than 4 m, an approach steeper than 15 %, over another facility or its approach, an entrance opening into a facility or a lift terminal, on a lift terminal or within 8 m of its line, on a built trail, on protected land or corridors (the base pad excepted) or the starter lift's reserved station — with warnings above 2 m and 8 %, and for an entrance onto a trail; the tool draws errors red, lists them and refuses the click with the first | The step asks to reject obstructed entries; 7.1 left one entrance and an approach strip per facility for this. Listing every reason, as the lift check does, lets the owner see what to move instead of guessing. Ground is refused rather than graded because nothing grades yet; 4 m is about one storey under a 20–40 m building, and 15 % is a steep ramp for guests in ski boots. 8 m from a lift line is the same reach the lift check uses for lines. Trees do not refuse: building clears them, as trails and lifts do. The base pad is protected from trees and trails, not from the base buildings it was levelled for |
| D75 | 2026-12-27 | Buildings for the five facilities (owner A12, outside the numbered steps), built in code from one kit like the lifts, shown as soon as a footprint is placed; the parking lot grows from 60 × 40 m to 180 × 80 m with 400 places, on level ground of its own below the base pad (generator v5); a lot placed there takes the reserved place exactly; cars are only for show until 7.7 | The owner asked for modeled buildings in the game's style, finer than placeholders, and for a very large lot at the foot of the mountain by the base lodge. One kit keeps them one family and lets later buildings be added cheaply; a color per kind keeps them apart from afar. The lot could not go on the pad: a larger pad moved its center, which guests walk to and lifts are measured from, and ran into the demo's lifts, so the pad stays and the lot gets ground beside it, a clearing and not protected land, so runs and lifts can still end there. The whole base stands 3.5 m lower on the default seed, because level ground this wide takes the height at its middle. Seats, costs and use of the buildings stay with 7.3–7.7 |
| D76 | 2026-12-27 | Base lodge and building (Step 7.3): the inherited resort starts with the Base Lodge on the pad's reserved lodge place, free and never removed; placing a facility builds it — it spends a provisional build cost, clears the trees under it and along its walking paths, and later trails and lifts may not run into it; walking paths go straight from the approach to the base (within 100 m of the pad) and to lift stations within 80 m; lodges and restaurants have dining rooms whose seats are taken and given back one guest each; demolishing refunds nothing | The design starts the player with "a small lodge … already paid for", and the owner said the base lodge is the largest building and holds ticket window, rental desk and a restaurant whose real limit is seats. Building on placement, as trails and lifts do, keeps one way of spending; a cost that cannot be undone by Backspace keeps placement a decision. Paths reach only what is close because guests walk short distances (D66); straight lines are enough until guests walk them (7.4). Making buildings obstacles for trails and lifts is the other half of 7.2. (D75 is left to the building models, owner A12, in progress in another session) |
| D77 | 2026-12-28 | Restaurants (Step 7.4): each restaurant prepares the owner's meals per day at opening, paying ingredients ($7) and a daily cost for staff and energy, sells a $20 meal to each guest who sits down and wastes the rest at closing; a hungry guest takes a free seat at the nearest restaurant with food it can reach on a walking path, goes on to the next with a free seat when that one is full, and waits in the nearest line only when every room with food is full; sold out, 15 minutes in line or closing sends it away hungry with a bad review; guests decide only where they would choose a lift or a run | The owner set the model (2026-12-27): build cost, fixed daily cost, seats by size, the day's food as the lever, leftovers wasted, too many guests mean unserved guests and complaints, a full room sends guests elsewhere and more capacity means another restaurant. Charging the food at opening makes too much food a loss and too little a source of complaints, which is the trade-off the owner wants. Deciding only at decision points (as D70) keeps a guest in one place; carrying on from the same place after the meal needs no new route. Running costs may take the balance below zero because they are owed; what happens then is M8's. Guests are not drawn walking or sitting yet, since NPC movement is not the focus (D66) |
| D78 | 2026-12-28 | Ticket windows (Step 7.5): the lodge and each ticket office sell day tickets and scan passes; every admitted guest gets exactly one admission record for its visit, at the least busy window, made when it is admitted (after the checks for budget and something to ski); a day ticket is paid there once and never refunded; service is immediate | The design asks for one admission record per paid visit and says a paid guest who leaves early stays a paid visit unless refunded; recording at admission, after the checks that can turn a guest away, means nobody turned away pays and nobody pays twice. The least busy window spreads guests once there are several without needing lines, which arrive with staffing in 7.8. Passholders get a record too, at $0, so the record counts visits and the paid ones count sales |
| D83 | 2026-12-28 | **Economy rules for M8 (owner's brief 2026-12-28)**: every price and cost sits in one `EconomySettings`; a facility's wages and routine expenses are part of its daily operating cost, set by its kind and size, with no payroll, hiring or schedules; facilities get up to three sizes (replacing roadmap 8.7 "Pay staff"), so a restaurant can now grow as well as be duplicated; progression is compressed for play | Preserves D29, D81 and D82; the player manages construction, upgrades, prices, capacity, opening and investment. A single source stops the meal price (kept twice until now) and the build costs from drifting apart |
| D84 | 2026-12-28 | One `Ledger` in integer cents behind `Funds` (Step 8.1): unique event keys, categories that alone decide how cash and profit move, linked reversals, and a balance identity checked from the entries; services post at their service point with the key of their `CompletedService` | The owner asks for one authoritative financial system with no duplicate transactions and cash flow apart from profit; a single category table cannot be used inconsistently, and the identity finds any posting that is |
| D85 | 2026-12-28 | A new game starts on the hand-modeled map (Step 8.2): the design's inherited hill needs a run for beginners, and nothing under 13° leaves the reserved top station of the seeded default mountain; `StarterResort.unity` builds one double chair and three runs there with sandbox money | The seeded mountain stays the default of `Bootstrap.unity`; other start maps need a green way down from their first lift |
| D86 | 2026-12-28 | The resort runs in days with a planning pause between them (Step 8.3); prices are locked when a day opens; demand is the design's price formula times what is open and the reputation; visitors come knowing the ticket price | Prices, building and results need a day to belong to, and the design asks for daily settlement. Without the pause the player would lose hours of a day while deciding. A guest who came knowing the price should not be refused for it at the window: high prices show up as fewer visitors |
| D87 | 2026-12-28 | Season passes (Step 8.4) earn equal parts over the days left in the season, not by visits; their price is weighed against the day ticket; a new game inherits 40 holders with nothing owed to them | Equal parts are the design's rule and need no guess of how often each holder comes. Tying the pass to the ticket makes the two prices one decision. The inherited holders keep the starting visitor numbers of 8.3 without giving the player revenue for sales they never made |
| D88 | 2026-12-28 | Food is an expense when a meal is handed over or thrown away, not when bought (Step 8.5); guests have a limit of their own for a meal, and visitors bring lunch money | The design's settlement table. A limit per guest makes the price a choice with an optimum above the usual price and a cost in satisfaction; without lunch money most could not pay more than $20 after ticket and gear, and the price would have had no room at all |
| D89 | 2026-12-28 | The rental price moves only visitors who need gear, and a parking fee is noticed little when small and nearly in full when large (Step 8.6) | With one flat price for everyone, a dearer set would also keep away people with their own skis. A fee weighed in full never pays against the ticket price and one weighed by half always does; a rising weight leaves a sensible fee to find, and free parking as a fair choice |
| D90 | 2026-12-28 | Facilities grow in three sizes that add to their starting figures; wages are inside one daily cost per building (Step 8.7, owner's M8 brief). New lots open 200 of their 400 marked spaces | One place per figure and one entry per building and day: nothing to staff, no wage counted twice. A lot of 400 never filled at M8's visitor numbers, so its size would have been no decision |
| D98 | 2026-12-28 | The stages of an operating day are read from the clock, not kept as a state; nobody is let in for the last hour, and closing stays as it was: those in line at 16:00 still ride | A stage worked out from the time cannot disagree with what the lifts and the windows do. A guest who comes at 15:10 would pay a day ticket for one or two runs |
| D99 | 2026-12-28 | Demand saturates toward a regional market (250 on an ordinary day at the start, 1,500 at best, never more than 3,000), and passholders are part of it instead of coming on top | Adding a fixed number of visitors per lift and run had no end, and selling passes made skiers out of nothing. The owner asked for the three figures; the curve that meets them needs no other |
| D100 | 2026-12-28 | A holiday takes the place of the weekday instead of multiplying it, and both act on the whole crowd, passholders included | A Christmas Saturday at 1.8 × 2.0 would be a day no resort is built for. One factor a day can be read off the calendar |
| D101 | 2026-12-28 | A resort's appeal is a sum of saturating measures of what guests can really use, compared with the inherited resort; the region learns of it a fifth of the way each day; closed lifts, prices, date and weather act at once | Points for each lift and run (D86) paid for stubs, runs on top of each other and lifts to nowhere. Ground counted once, a network counted by new ground and services counted against need leave nothing to gain from building the same thing again. Reputation stays outside, so that it counts once |
| D109 | 2026-12-28 | M10 with the owner's revised scope is built in two branches at once: simulation and interface on `feature/m10-gameplay`, visuals on `feature/m10-art`. Between them stands `IMountainConditions`, committed first and shared by both, with a sample that stands in until the simulation is there | The two sides change different files and can be tested apart. The contract is an interface of plain values, so the art cannot reach into the simulation, and saved games (M12) can restore what is behind it without touching what is drawn |
| D111 | 2026-12-28 | A winter begins on November 1 with a preseason, and the player chooses the day it opens. Days before it are operating days without guests, settled the way a day closed by the weather is; a quarter of the overhead is owed | The owner's brief. One kind of day keeps the calendar, the weather, loans, reports and the skipped night as they are, and the snow needs no second clock. No date is promised, so that the weather and the snow guns decide together when a winter starts |
| D112 | 2026-12-29 | M12 with the owner's revised scope is built in two branches at once, with `ICampaign` between them, committed first and to both. A save is a whole company. Loading always loads the scene again | The same way of working as D109, which let art and simulation go on without waiting. A fresh scene has nothing left over from the game before, so nothing can be there twice; `StartOver` has done it since M8 |
| D113 | 2026-12-29 | Unlocking upgrades (12.6 of the first plan) is put off to a later milestone about progression (owner, 2026-12-29) | M12 is about keeping what there is. Which upgrades are earned, and how, belongs with the goals of a longer campaign |
| D114 | 2026-12-29 | A save keeps decisions and chance, not what follows from them, as plain states beside each class, written in full precision by a small format of the game's own (M12.2) | Carries on from M10's `MountainState`. `JsonUtility` rounds doubles and Unity has no other serializer without a package or without types named in the file. A loaded game has to go on to the last bit, which only shows when the same bytes come back |
| D115 | 2026-12-29 | Difficulty is a table of factors on the approved economy, applied once when a game begins (M12.9). The owner's provisional figures are kept as they are, Hard included | Every quote and report then shows what is really paid, and Normal cannot change by accident. Hard was measured before anything was made easier: in all 20 winters tried an owner who makes snow on one trail first reaches the opening day; where the money ran out, the guns had been on every trail |
| D116 | 2026-12-29 | Before a season's opening a twentieth of all fixed costs is owed (`PreseasonCostShare` 0.05), the upkeep of closed buildings, lifts and trails included; it replaces the quarter of the overhead of D111 (owner: the starting money was gone in under three weeks, while the resort can hardly open in the first month) | Measured before: with nothing built, the $50,000 of a new game were gone on day 17 to 19 in all of 20 winters. A lower bill keeps the starting cash, the prices and every day after the opening as they were approved, and is one number to turn back. At 8 % a month on Hard ($30,000) would still have used up everything |
| D117 | 2026-12-29 | Winter comes earlier in southern New Hampshire: November and December are colder, and a first great snowfall comes every year between November 21 and 29 (owner: heavy snow around the end of November) | Colder months alone leave it to chance: before, a day with 15 cm had come by November 30 in 28 % of the winters, and the median was December 15. A snowfall that is sure to come, on a day nobody knows, lets a player plan for Thanksgiving without snow guns. It belongs to the climate of the map, so another region can have its own or none. The weather is worked out from the seed, so saved games get the new winters too |
| D118 | 2026-12-29 | (The largest share of the length instead of the average since D122.) A trail is rated by its average pitch from start to end, in the same bands (10, 20, 30°); the narrow-corridor rule of D36 stays, and the steepest 30 m are shown but decide nothing (owner: a trail is as hard as it is on average, a little bit of black does not make it a black run) | One 30 m stretch decided the rating of a 2 km run, so a run with 8 % of its length black was a black run. The bands are kept because they also color the profile chart: a run of one even pitch then has the color of its chart. An average is always below the steepest stretch, so the same trail can only be rated the same or easier. The level still drives everything that reads it (who skis a run, snow needed, grooming, appeal, signs), and saved trails are rated again when a game is loaded |
| D119 | 2026-12-29 | Music and sounds are made by programs of the project's own (`tools/audio`), nine pieces and 44 sounds in one style on five common notes; the interface asks for a sound with an event, and one thing the player does is one sound (Step 14.6, taken early at the owner's request A16) | Nothing has to be licensed or credited, the same source gives the same sound to the last sample, and any piece can be changed or replaced alone. Notes that belong to every piece keep a click from ever being out of tune with what is playing. An event to the root of the panel spares some twenty classes a reference to the sound. A click on *Build* also closes a card, says a message and takes back what was drawn: by weight only the new lift is heard |
| D120 | 2026-12-29 | The fastest speed is 420× instead of 100×; an open day can be skipped to its evening or to the next morning; a day can be waited out after the season's opening too (owner, 2026-12-29) | Four minutes a day were too long once a resort runs well, and cold weeks can be followed by warm ones after the opening. Skipping runs the same ticks as fast as the computer can instead of estimating a day, so nothing can be won or lost by it; several threads would make it faster but not worth their risk. A day closed by choice follows the rules of every closed day, so no price of the approved economy changes. Saves of 0.2.0-alpha load as before (its 100× becomes 30×); that version cannot read a game saved at 420× or with such a day |
| D121 | 2026-12-29 | Lift stations and trail ends within 40 m of each other are joined by themselves, whichever was built first and also in games saved before; near ones are drawn together while building (owner: lift and trail were both built, and the game said the lift had no trail) | Ends were recorded only when a trail was built, so a lift built after its trails was never joined, not even with its stations exactly on their ends; an end could belong to one lift only, so a second lift beside the first had "no run" either; and 15 m without a hint was easily missed. 40 m is less than the 60 m guests walk between two stations, so nothing is joined that guests would not walk. Joining writes the ends down as before (D38, D50) instead of guessing anew each time, and the warning now asks the graph the guests use |
| D122 | 2026-12-29 | A trail has the level with the largest share of its length: every piece falls in a band by its own pitch (over the 30 m around it), the stretches of one band are added up wherever they lie, and the band with the most meters decides; the harder of two equals; a climb counts as green; the narrow-corridor rule of D36 stays. The profile chart is colored from the same pieces (owner: if black has the largest share of a trail, it is a black run) | The average of D118 let a gentle start hide what a run is: 654 m with more than half of it black, 24° at its steepest, came to 16° and was called blue. The share keeps what D118 was for, since one short steep stretch still decides nothing, and it can be read off the chart. The chart used pieces of its own before (25 m and longer, a climb as steep as a descent), so its colors could differ from what is counted. Saved trails are rated again when a game is loaded |
| D123 | 2026-12-29 | The final goal is a path through real regions in three tiers, each with a larger map: Northeast China and New England, California and Japan, the Alps and Colorado (owner). It comes after the demo as M15 to M17; the demo keeps its one region | A finished demo shows whether the business is fun before six regions are made of it, and M13 finds the limits larger maps have to stay within. Already there: `WorldRegion.All`, `ResortRegion` (season, busy days, market, climate and appeal of a map), `MapFrame` for any size, `Resorts[]` with one cash in the save. Missing: `EconomySettings.Region` is always the default and not looked up by the region's id; `TerrainView` builds 2 km maps only; the camera's home and farthest distance are set for 2 km; the generator makes one mountain with one base; a save with more than one resort is refused; nothing is unlocked |
| D124 | 2026-12-30 | Speed comes from drawing far trees and guests simply and from working less per guest, with results that stay the same to the last bit; no guests or trees are left out, nothing is simulated more coarsely, and the simulation stays on one thread (M13) | Measured first: the graphics card spent its time on trees (whole view), the processor on the guests' movement (fast speeds). Both had one plain cause. A coarser simulation for guests out of sight would make money and mood depend on the camera; several threads were weighed again after D120 and are kept back until larger regions need thousands of guests (M15 to M17) |
| D125 | 2026-12-30 | The first session is guided by steps done with the game's own buttons, at the player's own pace, offered and never forced; progress is kept beside the saves, not in them | A tutorial with locked buttons teaches the tutorial. Doing the real things in the real resort leaves the player with a season that has begun, and saves need no new version |
| D126 | 2026-12-30 | At the fastest speed a smooth picture goes before the last bit of speed: the ticks of a frame get about 1/30 s, and time runs slower if that is not enough, never below 30× (approved by the owner) | With 1,000 guests 420× was out of reach anyway (about 140×), and trying for it left five pictures a second. Now it is 18 a second at about 110×. The same ticks run, only spread over more frames, so nothing that happens changes. Several threads were tried once more: a third quicker at best, slower while the computer is busy, so the simulation stays on one (D124) |
| D127 | 2026-12-30 | Every snow gun is off until the player turns it on, trail by trail, by choosing how deep the snow should get: those of a new game and those bought later (owner's request). Until then every trail was made 50 cm deep unasked | Making snow is a decision that costs money and water; the player should be the one to make it. New players are led to it by the first steps, others by the welcome, an alert and the window. Snow of late November opens the resort without a gun as well (D117). Games saved before keep their guns as they were |
| D128 | 2026-12-30 | The game speaks English and Simplified Chinese, chosen at the title or in the settings at any moment (asked for by the owner). The English words stay in the code and are looked up by themselves; what the simulation writes down and what is saved stays English and is put into Chinese where it is shown. The names of trails and the signs beside them stay English (owner, 2026-12-30) | Keys would have made 2,200 texts unreadable in the code and English depend on a table. Texts kept in English make saves and results the same in both languages, let one save be played in either, and need no new version of saves. Unity's Localization package would bring Addressables and tables outside the code for what one class and pairs of texts do here. The computer's own Chinese fonts are used, since the game ships no font; a Chinese one would add 10 to 20 MB and a license |
| D106 | 2026-12-28 | The resort's daily overhead is $6,000 instead of $2,500; nothing else of the economy changed for M9 | Measured at the gate: the region brings the inherited resort nearly twice the guests of M8 and the winter has 126 days instead of the 60 assumed, so it earned $1.1 million untouched. With $6,000 an ordinary day earns what it did in M8, and a day's costs are close to those of the design's example day (§4). One fixed amount leaves prices, demand and what buildings and lifts are worth to the player alone, makes quiet and stormy days cost something, and is one number to turn back (`EconomySettings.OverheadDollars`) |
| D110 | 2026-12-28 | The game has its own pointer in five looks, and a drag holds the ground under it instead of moving the map by a speed (A14, asked for by the owner). Turning goes by the share of the screen, about twice as far as before | The map lagged because `Mouse.delta` on a Mac tells a quarter of the way, and up and down the tilt was left out on top. A larger factor would have been right for one screen, one tilt and one slope only; ground that stays under the pointer is right for all of them and needs no setting. The system's cursor is used rather than a picture drawn by the game, which would trail the hand by a frame or more whenever the frame rate drops. (D109 is M10's and comes with its branches) |
| D108 | 2026-12-28 | The first alpha, 0.1.0-alpha (asked for by the owner): releases have the starter resort as their only scene and lose the developer panels while the scene is built. Player settings: version `0.1.0-alpha`, company `Josephyhl`, bundle id `com.josephyhl.chairliftandco`. macOS universal, signed ad hoc; Windows x64 with Mono | A switch hidden in the menu would still ship the panels and their keys. Taking them out at build time leaves the scenes, the setup and the tests as they are. The template's `DefaultCompany` would have named the players' settings and log folders, and changing it later moves them. Notarizing needs a paid Apple developer account, and IL2CPP for Windows can only be built on Windows |
| D107 | 2026-12-28 | M11 fixes, asked for by the owner. An alert put away comes back when its matter gets worse. A shortage of yesterday is told until enough was added for those who went without, not until anything was. A restaurant takes no order for meals the cash cannot pay for, and the day waits while the meals ordered cost more than there is; the usual number of meals stays a running cost, owed even without cash. The ends of a trail at a lift are in the open once the lift is taken down | "Out of cash" was hidden with "Cash is getting low" because both have one key, and any alert that gets worse had the same fault, so the rule belongs to the board and not to the cash. How much is enough can be counted for gear, spaces and meals; for lines it is known only that there are more counters, windows or seats than when guests gave up. The food was the only thing the owner could order beyond the cash without being told its price. Refusing the usual meals as well would have closed a resort that D93 lets go on for a day. Changing the trail itself puts right its card, the list, the map and the graph at once, instead of a check in each of them |
| D105 | 2026-12-28 | The forecast is what will be, plus errors that belong to each date and shrink as it comes nearer; it is told as ranges and chances of 40 ways the day could go | The same evening has to tell the same however often it is opened, and must not touch the simulation. Errors fixed for each date do both, and let a forecast settle on the truth instead of jumping about. Ranges and chances come out of one set of days, so demand, closures, lifts and powder never contradict each other |
| D104 | 2026-12-28 | Wind limits belong to the kind of lift, without exposure or one limit for all; a hold sends the line on and closes the door only when no lift is left. These are the game's numbers, not safety standards | The owner's table. It makes the choice between a cheap double and a six-seater matter on a windy day, and one wind give different answers side by side |
| D103 | 2026-12-28 | The weather's parts multiply, and each comes from a table of steps in the settings; extreme snow or rain closes the resort for the day, which is settled in one go | The owner's tables. Multiplying lets a powder day in strong wind be both. A closed day has nothing to watch, so it does not run; its bills, passes and interest go through the same evening as any other day, so nothing is counted twice or forgotten |
| D102 | 2026-12-28 | Weather is one set of whole numbers a day for the whole map, from the climate, the date and the day before, on a random stream of its own | The owner wants no exposure or direction, and lifts to differ by type only. Whole numbers leave no doubt about which side of a limit a day is on. A winter worked out in one go is the same however and whenever it is asked for, which the forecast (9.9) needs |
| D97 | 2026-12-28 | M9 with the owner's revised scope. Its calendar: operating days keep their running number, dates are calculated from rules that belong to the map, a season is as long as its dates make it. Summers are skipped and free of cost, and the player says when the next winter begins | The ledger, the random streams and the passes already count by day number; a date worked out from it cannot disagree with them. Free summers need no made-up policy for upkeep and interest in months nobody plays, and leave the winter's result as it was |
| D96 | 2026-12-28 | The player's interface: M11 taken before M9 and M10 (owner's request A13), laid out like Two Point Hospital, drawn in this game's own look, every function a button. UI Toolkit with vector-drawn panels; it reads the simulation and calls the same tools, and keeps no state of its own. A new game starts at 10×, with buttons for pause and 1, 10, 30, 100×. The developer readouts are hidden behind a switch in the menu; the − and = keys no longer change meals, since they also zoom. The built game starts in full screen; the menu's switch puts it into a window of four fifths of the screen, which can be resized | The owner found the game ready to show but not the panels. Buttons that call the tested tools cannot make a second set of rules. At speed 1 a day lasts seven hours, so the speed had to be in the player's hands (this delivers 9.2). Vector drawing is sharp on every screen and needs no outside art |
| D95 | 2026-12-28 | A restaurant with a walking path to the base serves guests at every lift whose bottom station is at the base, by the walk from its door (M8 gate) | The gate's restaurant comparison: a $60,000 restaurant 100 m from the starter chair sold nothing all day while a hundred guests went hungry, because skiers come back to the chair, not to the middle of the base. The guests' map already joins those places on foot |
| D94 | 2026-12-28 | Demand counts only lifts guests can get to from the base, and most of the draw comes from what is built: 15 for the resort itself instead of 40, more per lift, run and capacity; the starter resort still draws 113 (M8 gate) | The gate's lift comparison showed a quad nobody could reach raising demand. With 40 visitors for nothing, what the player adds counted for too little of the draw; the new weights reward building without changing the start |
| D93 | 2026-12-28 | Short cash runs through warning, a day of grace and an obligation to settle before it can end the game; bankrupt only when neither credit nor selling buildings covers the bills. The goal counts cash less loans. Buildings sell for half of what they are worth, which replaces their demolition without a refund (Step 8.10) | The design asks for one planning period to find the money and an end only if the bills still cannot be paid, with no automatic borrowing. With borrowed cash counted, a loan on the last evening would win the goal. Selling is one of the design's remedies; half keeps a building a decision |
| D92 | 2026-12-28 | Reports are read from the ledger each time, never kept as running totals; the parts of the resort add up to the operating profit, with day tickets counted as skiing wherever they are sold (Step 8.9) | Totals kept beside the ledger are the "conflicting financial logic" the owner asked to remove. Crediting tickets to the building with the window would make the lodge look like the resort's whole income and every lift a loss |
| D91 | 2026-12-28 | Fixed costs are charged at opening, costs of use at closing; depreciation comes from the ledger's own investments, in equal cumulative parts (Step 8.8) | The player sees in the morning what the day costs before a guest comes. A register fed by the ledger cannot hold an asset nobody paid for or miss one, and cumulative parts leave no cents over |
| D79 | 2026-12-28 | Rental desks (Step 7.6): the lodge's desk (60 sets) and each rental shop (120) own sets; a guest without gear rents one on admission at the desk with most left, paying once, and returns it to the same desk when it departs, free; with no set left guests who need one are turned away before buying a ticket; a demolished shop still takes its sets back | The design asks to conserve available, rented and returned sets, and 8.6 that a return makes no second sale; counting each set in exactly one place makes both checks hold by construction. Renting at admission, after the other checks, keeps a turned-away guest from paying for anything. Returning to the same desk keeps each desk's stock its own when there are several; a desk with the most left spreads guests without lines, which arrive in 7.8 |
| D82 | 2026-12-28 | Balancing before the M7 commit (owner 2026-12-28): each guest has its own lunchtime around noon (kept to 11:00–14:00) from which a little hunger is enough to want a meal, and hungry guests ski toward a restaurant they can reach; waits before giving up are per facility and per guest (tickets 15–30 min, rentals 20–40, restaurants 5–20) from the guest's own patience; giving up on a restaurant sends the guest to another one or back to skiing, never home | The owner asked for a natural lunch peak without fixed quotas, and patience that fits each facility. A drawn lunchtime per guest gives the peak and keeps variation and determinism; hunger alone spread meals evenly from noon to closing. Reusing the guest's patience keeps one attribute meaning "patient" everywhere. A restaurant line is a small matter in a day of skiing, so it costs a review, not the visit |
| D81 | 2026-12-28 | **Automatic staffing** and service lines (Step 7.8, approved by the owner 2026-12-28): staff is derived from each building's configuration (ticket office 1 administrator and its machines; lodge 1 window clerk, 2 rental attendants, 4 cooks and 1 floor attendant per 32 seats; restaurant 3 cooks plus floor; rental shop 4 attendants; parking automated), with no hiring, scheduling, individual employees or staff screen. Tickets, rentals and meals go through first-in, first-out lines with several servers at once (`ServiceQueue`), exact event times, a 20 min longest wait, payment at completion, and redirects once at most | The owner decided that the player manages infrastructure, capacity, guest experience and profit, and that staffing is automatic. The design's 7.8 acceptance ("show how an extra server changes throughput") then becomes "an extra machine": machines are the ticket office's servers, the one setting the owner has, and the throughput test shows it. Exact event times make the result independent of tick size, as lift queues are. Taking the set at the start of a fitting and the station at the start of an order makes a double promise impossible; paying at completion follows the design's service rule ("charge once at fulfillment; a guest who abandons pays nothing"). Kitchens are fixed by building size so restaurants stay simple (owner 2026-12-27). Counts by role prepare M8's wages without designing them |
| D80 | 2026-12-28 | Parking (Step 7.7): the inherited resort includes the Base Lot on its reserved place; every lot has 400 spaces; an arriving guest parks one car at the lot nearest the base with a space, going on to another lot of the resort when that one is full; when every lot is full it is turned away, recorded with the reason and a bad review (−15); leaving frees the space | The owner set the rule (2026-12-28): use the resort's other lots when one is full, refuse the arrival with a bad review when all are. The design's acceptance is to record arrivals rejected by a full lot, and its starting resort includes "a basic lot", so the lot reserved by D75 becomes a starter facility like the lodge. Parking is checked first because a guest meets the lot before anything else, and nobody turned away pays. One car per guest keeps the count simple until guests come in parties; 400 matches the marked places so the number and the picture agree. The review is larger than a meal's (−5) because the guest's whole day is lost |

## Package dependencies

From `Packages/manifest.json` (non-module packages): URP 17.4.0, Test Framework 1.6.0,
Input System 1.19.0, uGUI 2.0.0, Timeline 1.8.12, AI Navigation 2.0.12, Visual Scripting 1.9.11,
2D Sprite/Tilemap 1.0.0, XR Legacy Input Helpers 3.0.1, Collab Proxy 2.12.4, Rider 3.0.39 and
Visual Studio 2.0.27 IDE integrations. No third-party packages. External art and audio must be logged
in [ASSET_LICENSES.md](ASSET_LICENSES.md).
