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
| `ChairliftCo.Runtime` | `Assets/_Project/Runtime` | yes | UnityEngine + Core; no UnityEditor outside `#if UNITY_EDITOR` |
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
- Material: `Assets/_Project/Materials/TerrainPlaceholder.mat` (URP Lit, snow white), created by the
  bootstrap setup if missing and never overwritten.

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
- MonoBehaviour on `SimulationRoot`; calls `Step(Time.unscaledDeltaTime)` every frame, so simulation
  speed is independent of `Time.timeScale`. No per-frame allocation, no per-tick logging.
- Inspector: tick duration (applied on creation), speed (live), start paused, max ticks per frame.
  `SimulationClockDriverEditor` shows read-only diagnostics in Play Mode.

### Bootstrap scene setup (`Editor/Setup/BootstrapSceneSetup.cs`)
- Menu **Chairlift & Co. → Setup → Create or Update Bootstrap Scene**, API
  `BootstrapSceneSetup.CreateOrUpdate(path)`, batch entry `CreateOrUpdateDefaultScene`.
- Ensures `Main Camera` (perspective, AudioListener, URP camera data), `Directional Light`
  (soft shadows, URP light data), `SimulationRoot` (clock driver) and `Terrain` (terrain view with the
  placeholder material) in
  `Assets/_Project/Scenes/Bootstrap.unity`.
- Objects are identified by `BootstrapMarker` id (`bootstrap.main-camera`, `bootstrap.directional-light`,
  `bootstrap.simulation-root`, `bootstrap.terrain`), not by name. Missing objects or components are added; existing
  settings and unrelated objects are left alone; the file is saved only when something changed.
- Refuses to run while any open scene has unsaved changes (the menu first offers to save).

## Development fixtures

| Fixture | Stands in for | Replace when |
|---|---|---|
| Flat terrain (`HeightField.Flat`, 400 m) shown by `TerrainView` on Start | Generated mountain | Step 1.3 (seeded peaks, ridges and valleys) |
| Terrain visible only in Play Mode | Edit-mode terrain preview | When inspection tools need it (Step 1.8) |
| Fixed-step clock with no calendar | Dates, weekends, business hours | M9 (calendar and weather) |
| `Assets/Scenes/SampleScene.unity` (template) | Still the only scene in Build Settings | When the bootstrap scene becomes the build entry point |
| `MapFrame.Default` constants in code | An authored map configuration asset | When terrain generation needs adjustable settings (Step 1.2/1.3) |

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
| D10 | 2026-12-25 | World origin at the map center, Y = elevation above sea level; map and grid spaces measured from the south-west corner | Camera and terrain share one frame; the bootstrap camera (y 450, z −650) will sit inside the terrain until Step 1.7 repositions it |

## Package dependencies

From `Packages/manifest.json` (non-module packages): URP 17.4.0, Test Framework 1.6.0,
Input System 1.19.0, uGUI 2.0.0, Timeline 1.8.12, AI Navigation 2.0.12, Visual Scripting 1.9.11,
2D Sprite/Tilemap 1.0.0, XR Legacy Input Helpers 3.0.1, Collab Proxy 2.12.4, Rider 3.0.39 and
Visual Studio 2.0.27 IDE integrations. No third-party packages. External art and audio must be logged
in [ASSET_LICENSES.md](ASSET_LICENSES.md).
