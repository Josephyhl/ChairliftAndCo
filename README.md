# Chairlift & Co.

A single-player ski hill management simulation for desktop, built with Unity 6 and URP.
The player runs a small inherited ski hill from above; every skier is a simulated guest.

![The demo resort from above: five lifts, and every trail in the color of its difficulty](docs/images/trail-map.jpg)

The design baseline is [Chairlift_and_Co.md](Chairlift_and_Co.md). Progress is tracked in
[docs/ROADMAP.md](docs/ROADMAP.md) and [docs/PROGRESS.md](docs/PROGRESS.md).

> Status: the business simulation (M8), its interface (M11), the winter with its calendar, market and weather (M9) and the snow on the
> ground (M10) are complete. The management loop is playable with the mouse from a small inherited resort: make and groom snow by night,
> open the season when the mountain is ready, build lifts, trails and buildings, set prices, plan for holidays, storms and warm spells,
> choose how fast a day runs, read the accounts, borrow and expand, winter after winter. The game begins at a title of its own; several companies
> at four levels of difficulty can be saved at any moment, by hand and by themselves, and sent as files (M12). The first
> playable alpha, 0.1.0-alpha, is packed for macOS and Windows and not published yet; it is older than the snow, and the Windows package
> has not been tried on a PC.

## Screenshots

| ![A double chair drawn on the mountain, with its price, height profile and costs](docs/images/build-a-lift.jpg) | ![The camera follows a skier down Pine Hollow; the card shows mood, energy and the last decision](docs/images/follow-a-guest.jpg) |
|---|---|
| **Build a lift.** Five models, from the double chair to the gondola. The card shows the line's profile, what is in the way and what every part costs. | **Follow a guest.** Everyone has a mood, energy, an appetite, a budget and a reason for where they go next. |
| ![The Base Lodge picked at the foot of the mountain, with its meals, seats, tickets and rental gear](docs/images/base-lodge.jpg) | ![The list of everyone at the resort, with what they are doing and how they feel](docs/images/guest-list.jpg) |
| **Look after a building.** Who was served, who went hungry, and how many meals to prepare for tomorrow. | **Know who is here.** What every guest is doing and how they feel, the saddest first. |
| ![The report at the end of day 2: earnings, guests, mood, reputation and what went well or badly](docs/images/end-of-day.jpg) | ![The accounts of day 1: what came in, what it cost and what each part made of it](docs/images/accounts.jpg) |
| **Read the evening's report.** What the day earned and why, what went wrong, and how far the first goal is. | **Check the accounts.** What came in, what it cost, and what each part of the resort made of it. |
| ![The forecast for the next seven days, with snow, wind, the guests to expect and what the wind does to each lift](docs/images/forecast.jpg) | ![The calendar of a month: weekends, holidays and how many guests each day is expected to bring](docs/images/calendar.jpg) |
| **Look a week ahead.** Snow, rain, cold and wind, the chance of a powder day or a closure, and which lifts will stand still. The further away, the less certain. | **Plan for the holidays.** Every weekday and holiday has its own demand; the season can open from November 1 on and ends on March 31. |

## Requirements

| | Version | Notes |
|---|---|---|
| Unity Editor | **6000.4.6f1** | Install through Unity Hub. The exact version is in `ProjectSettings/ProjectVersion.txt`. |
| Unity Hub | any current | Must be running and signed in for batch-mode commands (see Troubleshooting). |
| Unity license | Personal, Student or Pro | Activated in Unity Hub → Preferences → Licenses. |
| macOS | Apple silicon tested | Development and the macOS player target. |
| Windows Build Support (Mono) | same as the editor | Only for the Windows package: Unity Hub → Installs → 6000.4.6f1 → Add modules. |
| Git | 2.x | |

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
   double chair, three runs, a lodge, a parking lot and $50,000. A short welcome shows how it is played. It is November 1 and there may be no snow yet: the snow guns
   work by themselves when it is cold, **Wait a day** lets a day and its night pass, and **Open for Season** at the bottom right
   starts the winter as soon as a trail has enough snow. From then on time stands still while you plan, and **Open the resort** starts
   the day. It runs from 9:00 to 16:00: the four speeds beside the clock take it from real time to about four minutes. The night
   after it can be watched, skipped or left to the next opening. The winter ends on March 31; a look back shows how it went, and the
   next one starts with everything you own.
6. For a ready-built ski area, open `Assets/_Project/Scenes/DemoResort.unity` and press Play: five lifts
   and 24 trails (21 runs and 3 connectors between lifts) build themselves on a demo map (see [docs/DEMO_RESORT.md](docs/DEMO_RESORT.md)).
7. To play outside the editor, close the project there, run `tools/verify.sh build` and open
   `Builds/macOS/ChairliftAndCo.app`. It starts in full screen on the inherited hill of step 5; **Menu** has the switch to a window.
   This is the game as players get it, without the developer readouts.

## Playing (Play Mode)

Everything can be done with the mouse; the keys are shortcuts, listed in the game under **Menu → Keys**.

| Where | What it is for | Key |
|---|---|---|
| **Lifts, Trails, Buildings** (bottom left) | Choose a model, then click where it goes on the mountain; the card on the right shows the price and what is in the way | L, T, B |
| **Guests** | How they feel and why, a list of everyone, who comes | G |
| **Resort** | All lifts, trails and buildings, with their figures | O |
| **Money** | Results of the last days, prices, the accounts down to each entry, the bank | M |
| **Snow** | What lies on each trail and what it needs, snow guns, snowcats, the reservoir, and what the next night will cost | J |
| **Map** | Waits, crowding, connections, difficulty, steepness, snow and its depth, snow guns and grooming in color | V |
| **Winter** | The season so far, the calendar with its holidays, the market, what draws guests here, the weather and its forecast | K |
| **Menu** | Size of the interface, full screen, sandbox, start over; in the editor also the developer readouts | Esc |
| Pause and four speeds (bottom right) | Real time, 10×, 30×, 100× | Space, 1–4 |
| **Weather row** (bottom right) | Temperature, snow or rain and wind now; click it for more, or the button beside it for the seven-day forecast | |
| **Open the resort** | Starts the day; on a day the weather or the lack of snow closes the resort, ends it | N |
| **Night** | After the evening's accounts: let it pass at the speed you like, or skip to the morning | Space, 1–4, P |

Click a guest, lift, trail or building for its card. Click an alert at the left to go to what it is about.

| Camera | Mouse / trackpad | Keyboard |
|---|---|---|
| Pan | Left-drag or middle-drag: the snow you hold stays under the pointer | WASD or arrow keys (Shift = faster) |
| Rotate | Right-drag, or Option/Alt + left-drag | Q / E turn, R / F tilt |
| Zoom | Scroll or two-finger swipe (toward the pointer) | Z / X or + / − |
| Reset view | House button | Home or H |

There are camera buttons above the clock as well. The camera never goes below the terrain; tilt is limited to 10–85° and
distance to 25–3,500 m.

**Developer readouts** (switch in the menu, only in the editor: built games are without them): the raw figures of the simulation as text, with elevation, slope, grade, aspect and slope band
under the pointer. **I** hides the panel at the top left, **,** and **.** go through the guests.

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
| `tools/verify.sh build` | Builds the macOS game as players get it: `Builds/macOS/ChairliftAndCo.app` |
| `tools/verify.sh build-windows` | Builds the Windows x64 game into `Builds/Windows/` (needs Windows Build Support) |
| `tools/verify.sh all` | EditMode + PlayMode + build |

Each run writes `unity.log`, `summary.txt` and (for tests) `results.xml` to
`Logs/Verification/<UTC timestamp>-<command>/`, points `Logs/Verification/latest` at it and appends a
line to `Logs/Verification/history.tsv`. `tools/verify.sh --help` lists exit codes and options.
Test runs keep the GPU (no `-nographics`) because some EditMode tests render the terrain; compile,
setup and build run without it. Without a graphics device those rendering tests report inconclusive.

Inside the editor the same tests are available in **Window → General → Test Runner**.

## Release packages

```bash
tools/release.sh macos
```

builds the game and packs it with the player's readme into `Builds/Release/<version>/ChairliftAndCo-<version>-macOS.zip`, with
`SHA256SUMS.txt` beside it; `tools/release.sh windows` does the same for Windows x64. The version is the one in
**Project Settings → Player**. Nothing is uploaded. The macOS app is signed ad hoc and not notarized, so players have to allow
it once; the readme says how. The player's readme and the text for the itch.io page are in [docs/release](docs/release).

## Repository layout

```
Assets/_Project/
  Core/        Engine-free simulation code (no UnityEngine or UnityEditor references)
  Runtime/     MonoBehaviours and presentation; may use UnityEngine and Core
  Interface/   The game interface's icons, styles and panel settings (its code is in Runtime/Interface)
  Editor/      Editor-only tools (scene setup, inspectors)
  Scenes/      Bootstrap, DemoResort and StarterResort, generated by the setup command
  Tests/       EditMode and PlayMode test assemblies
Assets/Settings/   URP pipeline assets from the project template
docs/              Architecture, roadmap, progress, asset license log; images/ has the pictures on this page,
                   release/ the player's readme and the itch.io text
tools/verify.sh    Batch verification and builds
tools/release.sh   Packages for players
tools/pointer/     The drawings of the game's pointer, and draw.sh that makes its picture strip from them (macOS)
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
