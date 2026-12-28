# Chairlift & Co.

A single-player ski hill management simulation for desktop, built with Unity 6 and URP.
The player runs a small inherited ski hill from above; every skier is a simulated guest.

The design baseline is [Chairlift_and_Co.md](Chairlift_and_Co.md). Progress is tracked in
[docs/ROADMAP.md](docs/ROADMAP.md) and [docs/PROGRESS.md](docs/PROGRESS.md).

> Status: milestone M8 (business simulation). The management loop is playable from a small inherited resort: build
> lifts, trails and buildings, set prices, open the day, read the accounts, borrow and expand. Calendar, weather and
> speed controls (M9) are still to come: the clock's speed is set in the Inspector for now.

## Requirements

| | Version | Notes |
|---|---|---|
| Unity Editor | **6000.4.6f1** | Install through Unity Hub. The exact version is in `ProjectSettings/ProjectVersion.txt`. |
| Unity Hub | any current | Must be running and signed in for batch-mode commands (see Troubleshooting). |
| Unity license | Personal, Student or Pro | Activated in Unity Hub → Preferences → Licenses. |
| macOS | Apple silicon tested | Development and the macOS player target. Windows is a later build target (M14). |
| Git | 2.x | |

Windows Build Support is not required until M14.

## Getting started

1. Clone the repository:
   ```bash
   git clone https://github.com/Josephyhl/ChairliftAndCo.git
   ```
2. In Unity Hub choose **Add → Add project from disk** and select the cloned `ChairliftAndCo` folder.
   Open it with 6000.4.6f1. The first import builds `Library/` and takes a few minutes.
3. Open the bootstrap scene `Assets/_Project/Scenes/Bootstrap.unity`.
   If it is missing or incomplete, run **Chairlift & Co. → Setup → Create or Update Bootstrap Scene**.
4. Select `SimulationRoot` and press Play. The **Diagnostics** section of the Simulation Clock Driver
   inspector shows simulation time and tick count increasing (10 ticks per second at speed 1).
5. To play a new game, open `Assets/_Project/Scenes/StarterResort.unity` and press Play: an inherited hill with one
   double chair, three runs, a lodge, a parking lot and $50,000. Time stands still while you plan; set the prices
   in the panel at the top right and press **N** to open the day (**M** hides the panel). Its pages show visitors,
   buildings (close, enlarge, sell), the accounts, the history, and the goal and the bank. A day lasts seven hours
   of simulated time: raise **Speed** on `SimulationRoot`'s Simulation Clock Driver (up to 100) to see it through in minutes.
6. For a ready-built ski area, open `Assets/_Project/Scenes/DemoResort.unity` and press Play: five lifts
   and 24 trails (21 runs and 3 connectors between lifts) build themselves on a demo map (see [docs/DEMO_RESORT.md](docs/DEMO_RESORT.md)).

## Camera controls (Play Mode)

| Action | Mouse / trackpad | Keyboard |
|---|---|---|
| Pan | Left-drag or middle-drag | WASD or arrow keys (Shift = faster) |
| Rotate | Right-drag, or Option/Alt + left-drag | Q / E turn, R / F tilt |
| Zoom | Scroll or two-finger swipe (toward the pointer) | Z / X or + / − |
| Reset view | — | Home or H |

The camera never goes below the terrain; tilt is limited to 10–85° and distance to 25–3,500 m.

Terrain inspection: the panel at the top left shows elevation, slope, grade, aspect and slope band of
the sample under the pointer. **O** toggles the slope overlay (green < 10°, blue 10–20°,
black 20–30°, orange ≥ 30°), **I** toggles the panel.

## Running tests and checks

From a terminal in the project root, with the Unity editor for this project **closed**:

```bash
tools/verify.sh test
```

| Command | What it does |
|---|---|
| `tools/verify.sh compile` | Opens the project in batch mode and fails on C# compiler errors |
| `tools/verify.sh editmode` | Runs EditMode tests |
| `tools/verify.sh playmode` | Runs PlayMode tests |
| `tools/verify.sh test` | EditMode + PlayMode |
| `tools/verify.sh setup` | Creates or updates the bootstrap, demo resort and starter resort scenes (can modify `Bootstrap.unity`, `DemoResort.unity` and `StarterResort.unity`) |
| `tools/verify.sh build` | Builds a macOS development player into `Builds/macOS/` |
| `tools/verify.sh all` | EditMode + PlayMode + build |

Each run writes `unity.log`, `summary.txt` and (for tests) `results.xml` to
`Logs/Verification/<UTC timestamp>-<command>/`, points `Logs/Verification/latest` at it and appends a
line to `Logs/Verification/history.tsv`. `tools/verify.sh --help` lists exit codes and options.
Test runs keep the GPU (no `-nographics`) because some EditMode tests render the terrain; compile,
setup and build run without it. Without a graphics device those rendering tests report inconclusive.

Inside the editor the same tests are available in **Window → General → Test Runner**.

## Repository layout

```
Assets/_Project/
  Core/        Engine-free simulation code (no UnityEngine or UnityEditor references)
  Runtime/     MonoBehaviours and presentation; may use UnityEngine and Core
  Editor/      Editor-only tools (scene setup, inspectors)
  Scenes/      Bootstrap, DemoResort and StarterResort, generated by the setup command
  Tests/       EditMode and PlayMode test assemblies
Assets/Settings/   URP pipeline assets from the project template
docs/              Architecture, roadmap, progress and asset license log
tools/verify.sh    Batch verification
```

Generated folders (`Library/`, `Temp/`, `Logs/`, `Builds/`, `UserSettings/`) are ignored by Git.
See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for assembly rules and design decisions.

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| Batch command exits **198**, log says `Access token is unavailable` or `com.unity.editor.headless was not found` | Unity Hub is not running or not signed in. `tools/verify.sh` starts Hub automatically; sign in if Hub asks. |
| `tools/verify.sh` exits **12** | The project is open in the Unity editor. Close it; batch mode cannot share the project. |
| `tools/verify.sh` exits **10** | Unity 6000.4.6f1 is not installed at the Hub default path. Install it or set `UNITY_PATH`. |
| First run on a fresh clone reports `pkg errors: 2` (ShaderGraph `GUID` not found) with exit 0 | Transient package compile during the first import; Unity resolves it itself. Only project errors (`cs errors`) fail a run. |
| Unity Hub lists the project at an old path | Remove the entry in Hub and add the folder again. |
