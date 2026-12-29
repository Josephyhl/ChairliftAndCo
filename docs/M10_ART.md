# M10 art and visual effects

What the winter looks like: snow that comes and goes, seven surfaces, snow guns, groomers, reservoirs, a full day and night, and
weather. Built on `feature/m10-art` beside the gameplay of `feature/m10-gameplay`; the two meet only in the contract of D109
(`Core/Snow/IMountainConditions.cs`). The art **reads** and never decides: no weather, temperature, snow, schedule, price or guest
is computed here, and nothing here changes a simulation result, a saved game or the shape of the ground.

Everything is original: meshes and marks are built by code, icons are drawn for this project, no outside file was added
(`ASSET_LICENSES.md` needs no entry).

Contents: [putting it into the game](#putting-it-into-the-game) · [what is asked of the contract](#what-is-asked-of-the-contract) ·
[the pieces](#the-pieces) · [preview and tools](#preview-and-tools) · [cost](#cost) · [limits](#known-limits) · [pictures](#pictures) ·
[commits](#commits)

## Putting it into the game

One object does it all: `Prefabs/Winter/WinterStage.prefab`. No production scene was touched; this is left to the Gameplay session.

1. In `BootstrapSceneSetup`, instantiate the prefab once per scene and link it, the way `WinterAssets.CreateOrUpdatePreviewScene`
   does for the preview:

   ```csharp
   stage.Link(terrain, trailTool, liftTool, facilityTool, cloudView, directionalLight, mainCamera, business);
   ```

   The same eight references can be set in the inspector. The four materials are already in the prefab.
2. Nothing else is needed for snow, surfaces, guns, groomers, light and weather. `WinterStage` reads `business.Mountain`: the M10
   simulation where it runs, and groomed snow everywhere where it does not.
3. After loading a game or jumping in time, call `stage.Settle()`; otherwise a change of the snow takes about two seconds to show.
4. Reservoirs, and guns that are out of use, are not in the contract yet. Until they are, whoever owns them sets
   `stage.Reservoirs` and `stage.OutOfUse`.
5. For the interface add `Interface/SnowIcons.uss` to the panel's style sheets (see [10.9](#109--map-views-and-icons)).

| Binding | Type | Needed | Without it |
|---|---|---|---|
| `terrain`, `trails` | `TerrainView`, `TrailDrawingTool` | yes | the stage does nothing |
| `business` or `Conditions` | `ResortBusiness` / `IMountainConditions` | yes | the resort looks as before M10 |
| `sun` | directional `Light` | for day and night | light and sky stay as the scene has them |
| `lifts`, `facilities` | placement tools | for lights at doors and stations | no pools of light; windows still glow |
| `clouds` | `CloudView` | for closed skies | the haze and the sky color alone |
| `viewCamera` | `Camera` | no | `Camera.main` |
| `equipment`, `water`, `mist`, `precipitation` | materials | in the prefab | — |

`Conditions` can be set by code to show anything else that keeps the contract, as the preview does. Disabling the object gives the
scene back exactly as it was: light, fog, ambient light, sky, terrain and materials. This is tested.

**What the Gameplay session has to keep**

- `SnowVersion` changes when snow or trails change, not every frame. The art reads segments only then (hourly is fine).
- Ids of guns and groomers stay the same as long as the thing exists; a new position means it was moved.
- Groomers move steadily: `Position` and `HeadingDegrees` are followed, a jump of more than 80 m is shown as a new start and leaves no
  corduroy. The art turns them gently, lays them on the slope and draws the corduroy behind them; it plans no route.
- `SegmentsOf` may hand out the same list again and again; the art keeps a copy.

## What is asked of the contract

The contract was not changed. These gaps are worked around as said; adding them is for the Gameplay session to agree to.

| Gap | Asked for | Until then |
|---|---|---|
| Reservoirs are not in it | `IReadOnlyList<ReservoirView> Reservoirs` with id, size (Small, Medium, Large), position, facing (degrees, the pump house side) and level 0–1 | `WinterStage.Reservoirs` takes `ReservoirSite` with the same five values |
| A gun is running or idle, never out of use | a state on `SnowmakerView`: idle, running, out of use | `WinterStage.OutOfUse` (a function), null = none |
| Wind has no direction | degrees it blows to, beside the strength of `Weather.WindAt` | always 68° (east-north-east) |

**Colors.** Gameplay's map views (`Interface/World/MapViews.cs`, Step 10.3) have their own seven colors, close to but not the same as those
here. One definition should serve both: `SnowStyle.ColorOf`, `InkOf`, `IconOf` and `NameOf`. Which shades win is the owner's choice; they
are set in one place, `SnowStyle.cs`, and a test keeps `SnowIcons.uss` equal to it.

## The pieces

All code is in `Runtime/Winter/`, all shaders in `Shaders/`, prefabs in `Prefabs/Winter/`, materials in `Materials/Winter/`.

### 10.1 · Snow on the mountain

`SnowCoverView`, `TrailSnowMap` · `Winter.hlsl`, `WinterGround.hlsl`, used by `TerrainSnow.shader`

- The mountain's natural snow is read into a 96 × 96 grid, twelve rows a frame, and only when `SnowVersion` changed. The terrain shader
  turns depth into grass, soil, rock, thin snow and full snow. Borders are broken up by noise, hollows and gentle ground keep snow longer,
  steep faces lose it first; so snow lines follow height without looking like contour lines.
- Trails are painted once into a 1024² map (which trail, which segment, how far across) and take their look from a small table of three
  texels a segment. A change of snow writes the table and never the map. White runs through green meadows come from `MadeCm`.
- Roofs, rocks, lift stations and the land beyond the map thaw with the ground around them (`FacetedVertexColor.shader`). Mesh builders mark their snow
  in the vertex color for this: `PropMeshBuilder`, `BuildingKit`, `LiftModel`, `RockScatter`, `TerrainSkirt`.
- With no winter in the scene every changed shader draws what it drew before; the older shading tests still pass unchanged. (The one
  lasting change: the glass of lift huts is marked like that of other buildings, so it can light up at night.)

### 10.2 · Seven surfaces

`WinterGround.hlsl`, `MogulField`

| Condition | What tells it apart |
|---|---|
| Powder | soft, bright, rolling, no lines |
| Groomed | fine corduroy along the run |
| Hardpack | flatter, grayer, scraped marks |
| Icy | blue, smooth, with a sheen |
| Slush | darker, wet, gray-blue ruts |
| Thin Cover | grass and stones showing through |
| Moguls | packed mounds, about half a meter high |

Each segment has its own; neighbors blend over a few meters. Patterns fade out with distance before they could flicker. Moguls are real
mounds within a reach of the camera: fine sheets lying exactly on the terrain's triangles, one built a frame, drawn with the
terrain's own material so there is no seam. Farther away the same mounds are only shaded.

### 10.3 · Snow guns

`EquipmentMeshes`, `SnowGunFleet`, `SnowMist` · `SnowGun1–3.prefab`

| Level | Form | Color | Mist reaches |
|---|---|---|---|
| 1 | fan on a tripod | ochre | about 20 m |
| 2 | fan in a wheeled cradle | rust red | about 29 m |
| 3 | fan on a tower | petrol | about 39 m |

- They stand upright on the slope, a little larger than life (× 1.3), instanced, with a plain model from afar.
- Working: the fan turns, a green lamp, mist where the barrel points, bent by the wind. Idle: nothing moves. Out of use: tarpaulin and red lamp.
- **Placement:** 1.6 m radius of free ground; `Position` at the trail's edge, `DirectionDegrees` across the trail.

### 10.4 · Groomers

`GroomerFleet`, `ResortLamps` · `GroomingTrace.shader` · `GroomerUsed`, `GroomerStandard`, `GroomerAdvanced`

| Model | Color | Tracks (length × width) | Corduroy |
|---|---|---|---|
| Used | faded mustard | 3.7 × 3.3 m | 3.8 m |
| Standard | signal red | 4.5 × 4.1 m | 4.8 m |
| Advanced | deep blue and silver | 5.2 × 4.7 m | 5.6 m |

- They lie on the slope, turn like something heavy and roll their tracks. Blade and tiller go down when `Activity` is Grooming.
  Headlights and working lights come up with the dark; snow sprays behind the tiller.
- Fresh corduroy is drawn into one map of the mountain behind each of them, as wide as its tiller, and stays until noon; by then the
  segments say `Groomed` themselves.
- **Routes** come from Gameplay. Passes about half a meter narrower than the tiller leave no gaps.

### 10.5 · Reservoirs

`ReservoirMeshes`, `ReservoirFleet` · `ReservoirWater.shader` · `ReservoirSmall`, `ReservoirMedium`, `ReservoirLarge`

| Size | Water when full | Depth | Free ground needed (radius) |
|---|---|---|---|
| Small | 415 m² | 2.2 m | 30 m |
| Medium | 1,075 m² | 2.8 m | 44 m |
| Large | 2,640 m² | 3.6 m | 65 m |

- An earth bank around the water with a path on it, a pump house with its pumps and pipes, and from Medium on a landing with a gauge board. The mountain is not dug into: the bank
  runs out to the ground on every side, so on a slope it becomes a dam.
- The water follows the level and shows a wet rim as it falls; it freezes from the shore in hard cold.
- **Placement** (for Gameplay to check): `ReservoirMeshes.Of(size).SiteRadius` free of trails, lifts, buildings and other reservoirs; no
  ground steeper than `ReservoirMeshes.SteepestGrade` (0.12, or 12 %) within it; trees cleared, e.g. with an `ExclusionZone`.
  `FacingDegrees` is best uphill or level.

### 10.6 · Day and night

`SkyCycle` · `WinterSky.hlsl`, `SkyGradient.shader`

Dawn, day, golden sunset, blue hour and moonlit night from the scene's one directional light, the skylight, the haze and the sky. Sunrise
and sunset come from `Daylight`, so days are short in December and long in March. Clouds and falling snow take color and
contrast out. A clear winter noon is exactly the light the game had. Nights stay bright enough to manage by. Night skiing is
not suggested: no trail is lit.

### 10.7 · Lights of the resort

`ResortLamps` · `Winter.hlsl`

Windows, lanterns and signs glow in the shader. Pools of light at doors, stations, car parks, pump houses and the beams of groomers are
plain numbers that surface shaders add up: no light objects and no extra shadows. At most 24 are drawn, those that matter most to the camera.

### 10.8 · Weather

`Precipitation`, `SkyCycle`, `WinterStage` · `Precipitation.shader`

- Snow and rain come from `SnowfallCmPerHour` and `RainMmPerHour` at the height the camera looks at, so it can rain at the base and snow on
  top. Strength, wind and cloud are those of M9's `DayWeather`; nothing is invented.
- Light snow is a few flakes, a storm is dense and flies flat. Haze closes in but stops short of hiding the resort. Rain darkens and
  wets the ground. More and grayer clouds grow in as the sky closes.
- All of it is computed in the shader around the camera; there are no particle systems.

### 10.9 · Map views and icons

`SnowStyle`, `SnowCoverView.View` · `Interface/SnowIcons/*.svg`, `Interface/SnowIcons.uss`

| Condition | Color | Icon |
|---|---|---|
| Powder | purple `#9B5DE5` | `snow-powder` |
| Groomed | green `#35B35F` | `snow-groomed` |
| Hardpack | gray `#8C96A3` | `snow-hardpack` |
| Icy | blue `#2F8FF0` | `snow-icy` |
| Slush | yellow `#F5C82E` | `snow-slush` |
| Thin Cover | red `#E5484D` | `snow-thin` |
| Moguls | orange `#F58A2B` | `snow-moguls` |

- Depth has a scale of its own, brown through white to deep blue over 0–100 cm: `SnowStyle.DepthColor`, or `CreateDepthRamp()` for a legend.
- Icons: elements with the classes `icon icon--snow-powder` and so on; `snow-chip--powder` is a colored field with an ink that reads on it.
  There are also `snow-depth`, `snow-gun`, `groomer` and `reservoir`. Every condition has its own drawing, so color is never the only sign.
- On the mountain, `stage.Cover.View = SnowMapView.Condition` or `Depth` colors the ground itself. `Custom` with
  `SetColor(trailId, segment, color)` colors segments by anything else, such as snowmaking or tonight's grooming. No interface logic is included.

## Preview and tools

- `Scenes/M10ArtPreview.unity`: the demo resort with the stage and made-up conditions, without the interface. It is not in the build settings.
  In Play Mode, Page Up/Down change the scenario, Home/End the hour, Pause lets time run, 0–2 change the map view.
- Thirteen fixed scenarios (`WinterScenario`): `early-november`, `snowmaking-in-grass`, `midwinter`, `spring`, `seven-conditions`,
  `guns-at-dusk`, `groomers-at-night`, `snow-light`, `snow-moderate`, `snow-heavy`, `snowstorm`, `rain-light`, `rain-heavy`. They are always
  the same and exist in the editor only.
- Menu **Chairlift & Co. ▸ Winter Art**: makes materials, prefabs and the preview scene again. Existing assets are left as they are.

```bash
tools/winter_art.sh assets            # materials, prefabs, preview scene
tools/winter_art.sh gallery [regex]   # pictures at 1920×1080 and 1280×720 in Logs/WinterGallery
tools/winter_art.sh small             # the starter resort
tools/winter_art.sh measure           # what it costs, Logs/WinterGallery/measure.csv
```

Tests: `WinterArtTests` (EditMode, 23) and `WinterGalleryTests.Stage_ShowsEveryScenario_ReadsOnly_AndGoesWithoutATrace` (PlayMode), both
part of `tools/verify.sh test`.

## Cost

The demo resort without guests and interface, in the editor on an Apple M1 Pro, 2026-12-28: `tools/winter_art.sh measure`, and the same test on a copy of the
version before the art. Three views: the whole resort (home) / 700 m away / 170 m away.

| 1920 × 1080, 4× MSAA | CPU + GPU, ms | of it CPU, ms | Draw calls | Triangles, million |
|---|---|---|---|---|
| Before the art (`3c95951`) | 18.2 / 30.4 / 28.2 | 5.4 / 9.1 / 8.5 | 950 / 1,919 / 1,502 | 9.8 / 22.3 / 21.9 |
| With the art, stage switched off | 19.0 / 30.9 / 28.5 | 5.5 / 9.1 / 8.5 | 950 / 1,919 / 1,502 | 9.8 / 22.3 / 21.8 |
| Midwinter, noon | 19.9 / 32.8 / 31.0 | 5.5 / 9.4 / 9.0 | 959 / 2,501 / 2,275 | 9.8 / 23.1 / 23.4 |
| Early November | 23.4 / 36.8 / 33.2 | 5.6 / 9.7 / 9.1 | 959 / 2,486 / 2,322 | 9.8 / 23.9 / 23.3 |
| Snowmaking at dusk | 23.6 / 36.3 / 30.9 | 5.6 / 9.3 / 8.6 | 963 / 1,746 / 1,348 | 9.8 / 22.3 / 20.5 |
| Grooming at night | 20.2 / 34.0 / 30.4 | 5.6 / 9.7 / 8.8 | 984 / 2,481 / 2,071 | 9.8 / 23.8 / 22.5 |
| Snowstorm | 20.2 / 33.6 / 31.3 | 5.7 / 9.7 / 9.0 | 962 / 2,486 / 2,312 | 9.9 / 23.9 / 23.4 |

- Means of two runs in turn, each within 0.4 ms of the mean. Two other programs kept a processor core busy each. Every picture was drawn and waited for by itself, so
  CPU and GPU never overlapped; the player's frame is shorter than their sum.
- The winter takes 2 to 3 ms of the graphics card, and up to 6 ms where the ground is bare or half covered (November, and snowmaking in it). It takes under 1 ms of CPU for drawing,
  and `WinterStage` itself 0.01 to 0.13 ms. Set-pass calls go from 229 / 315 / 238 to at most 235 / 351 / 269. Texture memory grows from 54 to 62 MB. A frame allocates nothing.
- The goal of the design (30 FPS at 1080p, with 500 guests in view) leaves 33 ms a frame. **It is not proven by this**: guests, interface and player build were not measured.
- Each spot looks only at the lamps that reach it (`ResortLamps.Reach`), which saved up to 5 ms at night. If autumn has to be faster, bake the pattern
  of the bare ground (`Ground` in `WinterGround.hlsl`, about 3 ms) into a texture, as `TerrainRelief` does with the relief. Skipping cells in its search made it slower.

## Known limits

- The macOS build of this branch does not hold the stage, since no scene of the game has it yet: it proves the changed shaders, not those of mist, falling snow,
  water and grooming. They have to be looked at in a build once the stage is in the scenes.
- Guests ski on the ground, not on the mounds: close up, skis can sink into a mogul by up to half a meter. Raising them would be for the guests' view.
- Wind always comes from the same side (see the contract).
- 24 pools of light and 128 sources of mist are drawn at once, the most important first. A very large resort at night leaves out far ones.
- Lift stations and buildings show the natural snow of their place; the plowed ground at the base thaws with it.
- The pictures of models in the interface are always taken on a clear winter day, whatever the hour.
- A trail may have up to 255 segments; about 12 km at 50 m a segment.
- Windows was not tried: the shaders are plain URP HLSL, but only Metal on an Apple M1 Pro has drawn them.

## Pictures

Taken by `tools/winter_art.sh gallery` and `small` from the preview scene with fixed conditions, reduced for this page. All shots, at 1920×1080
and 1280×720 (close-ups at 1280×720 only), are in `Logs/WinterGallery` after a run. They are of the preview, not of the game in play.

### The season

| | |
|---|---|
| ![Early November](images/m10/season-1-early-november.jpg)<br>Early November | ![Late November: made snow in the grass](images/m10/season-2-snowmaking-in-grass.jpg)<br>Late November: made snow in the grass |
| ![Made runs from nearer](images/m10/season-2-snowmaking-in-grass-near.jpg)<br>Made runs from nearer | ![Midwinter](images/m10/season-3-midwinter.jpg)<br>Midwinter |
| ![Midwinter from nearer](images/m10/season-3-midwinter-near.jpg)<br>Midwinter from nearer | ![Late March](images/m10/season-4-spring.jpg)<br>Late March |
| ![Slush on a run in spring](images/m10/season-4-spring-near.jpg)<br>Slush on a run in spring | ![From far beyond the map](images/m10/distant-ridge.jpg)<br>From far beyond the map |
| ![The starter resort](images/m10/small-resort-midwinter.jpg)<br>The starter resort | ![The starter resort at eight in the evening](images/m10/small-resort-night.jpg)<br>The starter resort at eight in the evening |

### Seven surfaces

| |
|---|
| ![All seven side by side](images/m10/conditions-overview.jpg)<br>All seven side by side |

| | |
|---|---|
| ![Powder](images/m10/condition-0-powder.jpg)<br>Powder | ![Groomed](images/m10/condition-1-groomed.jpg)<br>Groomed |
| ![Hardpack](images/m10/condition-2-hardpack.jpg)<br>Hardpack | ![Icy](images/m10/condition-3-icy.jpg)<br>Icy |
| ![Slush](images/m10/condition-4-slush.jpg)<br>Slush | ![Thin Cover](images/m10/condition-5-thincover.jpg)<br>Thin Cover |
| ![Moguls](images/m10/condition-6-moguls.jpg)<br>Moguls | ![Moguls close up](images/m10/condition-6-moguls-close.jpg)<br>Moguls close up |

### Equipment

| |
|---|
| ![Snowmaking at dusk](images/m10/guns-at-dusk.jpg)<br>Snowmaking at dusk |

| | | |
|---|---|---|
| ![Level 1](images/m10/gun-level-1.jpg)<br>Level 1 | ![Level 2](images/m10/gun-level-2.jpg)<br>Level 2 | ![Level 3](images/m10/gun-level-3.jpg)<br>Level 3 |
| ![Used](images/m10/groomer-used.jpg)<br>Used | ![Standard](images/m10/groomer-standard.jpg)<br>Standard | ![Advanced](images/m10/groomer-advanced.jpg)<br>Advanced |

| | |
|---|---|
| ![Grooming at night](images/m10/groomers-at-night.jpg)<br>Grooming at night | ![Three reservoirs, icing over](images/m10/reservoirs.jpg)<br>Three reservoirs, icing over |
| ![Medium reservoir in November](images/m10/reservoir-close.jpg)<br>Medium reservoir in November | ![The base at eight in the evening](images/m10/night-base.jpg)<br>The base at eight in the evening |

### Day, night and weather

| | |
|---|---|
| ![Sunrise](images/m10/day-2-sunrise.jpg)<br>Sunrise | ![Noon](images/m10/day-3-noon.jpg)<br>Noon |
| ![Sunset](images/m10/day-5-sunset-low.jpg)<br>Sunset | ![Blue hour](images/m10/day-6-twilight.jpg)<br>Blue hour |
| ![Midnight](images/m10/day-7-midnight.jpg)<br>Midnight | ![Heavy snow](images/m10/weather-snow-heavy.jpg)<br>Heavy snow |
| ![Snowstorm](images/m10/weather-snowstorm.jpg)<br>Snowstorm | ![Heavy rain](images/m10/weather-rain-heavy.jpg)<br>Heavy rain |

### Maps

| | |
|---|---|
| ![Conditions](images/m10/map-conditions.jpg)<br>Conditions | ![Depth, in spring](images/m10/map-depth.jpg)<br>Depth, in spring |

## Commits

On `feature/m10-art`, on top of `3c95951` (the shared contract). Each compiles by itself without errors, warnings or shader errors.

| Commit | What |
|---|---|
| `a19bd67` | M10 art 10.1: Let the mountain whiten and thaw |
| `d28a07f` | M10 art 10.2: Raise real mounds on mogul runs |
| `cc53d77` | M10 art 10.3: Add three snow guns and their mist |
| `67c8435` | M10 art 10.4: Add three groomers that leave corduroy behind |
| `dfe1b88` | M10 art 10.5: Add reservoirs in three sizes |
| `aedd4fd` | M10 art 10.6, 10.7: Turn day into night and light the resort |
| `74bb131` | M10 art 10.8: Let it snow and rain |
| `124b4d9` | M10 art 10.9: Draw icons for snow conditions and equipment |
| `3de1a8d` | M10 art 10.10: Put the winter on one stage, with preview, tests and tools |
| `e5c67b0` | M10 art 10.10: Light every spot only by the lamps that reach it |

This document and its pictures have commits of their own.
