# Chairlift & Co.

A ski resort management game for macOS and Windows, built with Unity 6. You inherit a small hill with one old
double chair, three runs and $50,000. Build lifts, draw trails, make snow and look after your guests, winter after winter.

![The demo resort from above: five lifts, and every trail in the color of its difficulty](docs/images/trail-map.jpg)

| ![A double chair drawn on the mountain, with its price, height profile and costs](docs/images/build-a-lift.jpg) | ![The camera follows a skier; the card shows mood, energy and the last decision](docs/images/follow-a-guest.jpg) |
|---|---|
| **Build lifts and draw trails.** The ground decides what is green, blue or black. | **Follow anyone.** Every guest has a skill, a mood, an appetite and a budget. |
| ![The report at the end of a day: earnings, guests, mood and what went well or badly](docs/images/end-of-day.jpg) | ![The forecast for the next seven days, with snow, wind and the guests to expect](docs/images/forecast.jpg) |
| **Read the evening's report.** What the day earned, and what went wrong. | **Plan ahead.** Snow, storms, weekends and holidays. |

**Status:** early alpha, 0.3.0. The whole management loop is playable, with saves, four difficulties, music and a tour for new
players. It is not published yet, and the Windows version has not been tried on a PC.

## Play

There is no download yet, so build it from the source:

1. Install Unity **6000.4.6f1** through Unity Hub, and sign in there.
2. Clone the repository and add the folder in Unity Hub. The first import takes a few minutes.
3. Open `Assets/_Project/Scenes/StarterResort.unity` and press Play; or close the editor, run `tools/verify.sh build` and open
   `Builds/macOS/ChairliftAndCo.app`.

In the game choose **Show me around** for a tour; it is also under **Menu → How to Play**. Everything works with the mouse:
drag to move, right-drag to turn, scroll to zoom, click things to look at them. The keys are listed under **Settings → Keys**.

## Develop

Close the Unity editor for this project first; Unity Hub must be running and signed in.

| Command | What it does |
|---|---|
| `tools/verify.sh test` | All tests (`editmode` or `playmode` for one half) |
| `tools/verify.sh setup` | Creates or updates the scenes |
| `tools/verify.sh build` | The macOS game; `build-windows` needs Windows Build Support |
| `tools/release.sh macos windows` | Packs both for players into `Builds/Release/` |
| `tools/benchmark.sh` | Measures the built game with large crowds and maps |

Logs are in `Logs/Verification/latest/`; `tools/verify.sh --help` explains the exit codes.

| Folder | Contents |
|---|---|
| `Assets/_Project/Core` | The simulation, plain C# without Unity |
| `Assets/_Project/Runtime`, `Interface`, `Audio` | The game in Unity, its interface and its sound |
| `Assets/_Project/Editor`, `Tests` | Scene setup and builds; EditMode and PlayMode tests |
| `tools` | Checks, builds, and the scripts that make the music and the pointer |

## Documents

[Design](Chairlift_and_Co.md) · [Roadmap](docs/ROADMAP.md) · [Progress](docs/PROGRESS.md) · [Architecture and decisions](docs/ARCHITECTURE.md) ·
[Sound](docs/SOUND.md) · [Demo resort](docs/DEMO_RESORT.md) · [Asset licenses](docs/ASSET_LICENSES.md)
