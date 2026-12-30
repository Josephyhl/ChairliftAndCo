# Chairlift & Co.

A ski resort management game for macOS and Windows, built with Unity 6. You inherit a small hill with one old double chair,
three runs and $50,000. Build lifts, draw trails, make snow and look after your guests, winter after winter.

![A large resort at noon: four lifts at the base, the lodge, a parking lot and guests all over the trails](docs/images/resort.jpg)

**Status:** early alpha, version 0.3.0. The whole management loop is playable. It is not published yet, and the Windows version has not
been tried on a PC.

## What you do

### Build the mountain

| ![A trail drawn from the top of the lift to its bottom, with its color, length, steepness and price](docs/images/draw-a-trail.jpg) | ![A double chair drawn through the forest, with its height profile and what every part costs](docs/images/build-a-lift.jpg) |
|---|---|
| **Draw your own trails**, point by point. The slope of the ground makes them green, blue or black. | **Build lifts** with two clicks, from an old double chair to a gondola. |
| ![Every trail of the resort in the color of its difficulty](docs/images/trail-map.jpg) | ![How crowded every trail is, in green, amber and red](docs/images/crowding.jpg) |
| **Plan with nine map views**: difficulty, steepness, connections, snow, grooming and more. | **See where it gets tight**: crowded trails and long lines, as they happen. |

### Look after your guests

| ![The camera follows a skier under the gondola; the card shows mood, energy and appetite](docs/images/follow-a-guest.jpg) | ![The base lodge with its meals, seats, tickets and rental gear](docs/images/base-lodge.jpg) |
|---|---|
| **Follow anyone.** Every guest is simulated, with a skill, a mood, an appetite and a budget, and picks their own way down. | **Run the base**: tickets, rental gear, meals and parking. Decide how much the kitchens cook. |

### Make the winter pay

| ![The snow window: depth and surface of every trail, and what the next night will cost](docs/images/snow.jpg) | ![The resort at night, with lit stations and buildings](docs/images/night.jpg) |
|---|---|
| **Make and groom snow.** It falls, wears off, turns to ice and melts. Guns, snowcats and the reservoir are yours to direct. | **Work through the night.** The guns run in the cold and the snowcats smooth the trails before the first chair. |
| ![The forecast for seven days, with snow, wind and the guests to expect](docs/images/forecast.jpg) | ![A month in the calendar, with weekends, holidays and the guests expected](docs/images/calendar.jpg) |
| **Look a week ahead.** Powder days bring crowds, wind stops lifts, and a storm can close the resort. | **Be ready for the holidays.** The season runs from November to the end of March. |
| ![The report at the end of a day: what it earned, how guests felt and what went wrong](docs/images/end-of-day.jpg) | ![The accounts: what came in, what it cost and what each part made of it](docs/images/accounts.jpg) |
| **Read the evening's report**: what the day earned, and what to fix tomorrow. | **Know where the money goes**, down to every ticket and bowl of soup. |

### And also

- **A tour for new players**: 17 short steps through the first day, done in your own resort.
- **Four levels of difficulty**, from Easy to Hard and a sandbox without limits.
- **Saves at any moment**, by hand and automatic, that can be sent to another computer as a file.
- **Music and sounds** made for the game: nine pieces and 44 effects.
- **Real time or a day in a minute**, and buttons to skip to the evening or the next morning.
- **English or Simplified Chinese (简体中文)**, changed at any moment.

![The tour asks the player to turn on the snow guns and points at the right buttons](docs/images/first-steps.jpg)

The large resort in these pictures was built in the sandbox; the others show the hill every game begins with.

## Play

There is no download yet, so build it from the source:

1. Install Unity **6000.4.6f1** through Unity Hub, and sign in there.
2. Clone the repository and add the folder in Unity Hub. The first import takes a few minutes.
3. Open `Assets/_Project/Scenes/StarterResort.unity` and press Play; or close the editor, run `tools/verify.sh build` and open
   `Builds/macOS/ChairliftAndCo.app`.

**Your first day:** turn on the snow guns under **Snow → Snowmaking**, let the days pass with **Wait a day** until a trail has enough
snow, then press **Open for Season**. Or choose **Show me around** in the welcome; it is also under **Menu → How to Play**.

Everything works with the mouse. The keys are shortcuts:

| | Mouse | Keys |
|---|---|---|
| Move, turn, zoom | Drag, right-drag, scroll | W A S D, Q E, Z X |
| Tilt, back to the start | | R F, H |
| Pause, speed | Buttons at the bottom right | Space, 1–4 |
| Open the day, to the evening, to the morning | The same | N, 5, P |
| Lifts, trails, buildings | Buttons at the bottom left | L, T, B |
| Guests, resort, snow, money, map, winter | The same | G, O, J, M, V, K |
| Close a window, menu | | Esc |

## What comes next

The next steps are finer buildings, lifts and guests. After that the game grows into regions on a map of the real world: start
in New England or Northeast China, earn a good rating, and move up to larger mountains in California, Japan, Colorado and the
Alps. None of the other regions is built yet. The plan is in the [roadmap](docs/ROADMAP.md).

## Develop

Close the Unity editor for this project first; Unity Hub must be running and signed in.

| Command | What it does |
|---|---|
| `tools/verify.sh test` | All tests (`editmode` or `playmode` for one half) |
| `tools/verify.sh compile` | Only checks that the code compiles |
| `tools/verify.sh setup` | Creates or updates the scenes |
| `tools/verify.sh build` | The macOS game; `build-windows` needs Windows Build Support |
| `tools/release.sh macos windows` | Packs both for players into `Builds/Release/` |
| `tools/benchmark.sh` | Measures the built game with large crowds and maps |

Logs are in `Logs/Verification/latest/`; `tools/verify.sh --help` explains the exit codes.

| Folder | Contents |
|---|---|
| `Assets/_Project/Core` | The simulation: guests, lifts, snow, weather and money in plain C#, without Unity |
| `Assets/_Project/Runtime` | The game in Unity: the mountain, the building tools and the windows |
| `Assets/_Project/Interface`, `Audio` | Icons and styles; music and sounds |
| `Assets/_Project/Editor`, `Tests` | Scene setup and builds; more than 1,300 automatic tests |
| `tools` | Checks and builds, and the scripts that make the music and the pointer |

The same start and the same decisions always give the same winter, and all money is counted in whole cents.

## Documents

[Design](Chairlift_and_Co.md) · [Roadmap](docs/ROADMAP.md) · [Progress](docs/PROGRESS.md) · [Architecture and decisions](docs/ARCHITECTURE.md) ·
[Sound](docs/SOUND.md) · [Demo resort](docs/DEMO_RESORT.md) · [Asset licenses](docs/ASSET_LICENSES.md)
