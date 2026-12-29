# M12 menus: main menu, saves and settings

What the player sees before, around and after a game: the title with its living mountain, a new company, the saves, the menu in the game,
settings, loading. Built on `feature/m12-ui` beside the worlds and saves of `feature/m12-core`; the two meet only in the contract of D112
(`Core/Saves/ICampaign.cs`). The menus **show and ask**: no save is written, no figure of a company or difficulty is worked out here.

Joined with the real saves on `feature/m12-core` on 2026-12-29; how those work is in [ARCHITECTURE.md](ARCHITECTURE.md).

Contents: [style reference](#style-reference) · [rules for the menus](#rules-for-the-menus) · [the pieces](#the-pieces) · [joining](#joining-with-the-real-saves) · [progress](#progress)

## Style reference

What M11 decided (D96), read from the code and from the running game. The menus use exactly this and extend it only where a line below says so.

**In one sentence**: a friendly toy-like mountain. Thick snow plates and deep-blue night plates with faceted light, snow on their top edges, one
bright color for each part of the game, a timber sign with the name. Never glass, neon, plain web rectangles or a second framework.

### Where it lives

| What | Where |
|---|---|
| Colors and tones | `Runtime/Interface/Kit/Palette.cs` (code), repeated in `Interface/Resort.uss` where a style needs them |
| Layout, lettering, motion | `Interface/Resort.uss` through `Resort.tss`; one panel asset `ResortPanel.asset` |
| Surfaces | `Kit/Plate.cs`: Snow, Night, Ice, Well, Card; `Kit/Paint.cs` draws facets, shadows, snow caps |
| Buttons | `Kit/PuffButton.cs`, made with `Kit.Push(tone, icon, text, click, height)` |
| Choices | `Kit/Controls.cs` (`Stepper`, `TabStrip`, `Switch`), `Kit/Lists.cs` (`Pills`, `Tile`, `ListRow`) |
| Windows, questions, words in passing | `Kit/Window.cs`, `Kit/Question.cs`, `Hud/Toasts.cs`, `Kit/Tips.cs` |
| Figures | `Kit/Facts.cs` (`Fact`, `Line`, `Notes`), formatting in `Kit/Kit.cs` |
| Icons | `Interface/Icons/*.svg`, one color, tinted by code; no photographs, no outside set |

### Colors

| Use | Values |
|---|---|
| Words on light | Ink `1B2E4B`, soft `526A8A`; faint `8CA2BD` only for what need not be read |
| Snow plate | `FBFDFF` → `E6F0FA`, line `CFE0F0`, quiet field `E3EEF9`, card white |
| Night plate | `274673` → `172B4C`, line `3F659B`, well `0F1F3A`, words white and `A9C1DE` |
| Good, warn, bad as words | on light `15803F` `AD5C00` `C62C33`; on night `6FE3A1` `FFC45C` `FF8F8F` |
| Veil behind a question | `0E1C36` at 45 % |

A tone has light, main, dark, a lip and its lettering. Each means one thing everywhere:

| Tone | Means | In the menus |
|---|---|---|
| Green | go on, open, done | Continue, Start, Save, Resume |
| Blue | choose, trails, information | Load, steppers |
| Teal | the resort itself | New game |
| Ice | snow | — |
| Amber | lifts, building, attention | what is damaged but can be rescued |
| Gold | money, winters | saves of a season's end |
| Purple | the sandbox | the sandbox |
| Slate | the menu, tools | Settings, automatic saves |
| Red | cannot be taken back; close | Delete, leave without saving |
| Snow | the quiet second choice | Back, Cancel |

### Lettering

Avenir Next Demi Bold, and Heavy for bold (`UiFonts`; Segoe UI on Windows), from the player's computer. Text 18, buttons 19, small 15 and never
less, window titles 28, a question 28, large figures 26 and 34, small headings 13 in spaced capitals. Letters not in the font (中文, 日本語, emoji)
come from the system's own fonts.

### Shapes, sizes, motion

- Radii: window 22, question 24, card 15–16, button 13, small button 11–12, field 11, picture 9–10.
- Buttons: 44 high beside figures, 50 in a question, 58 for the choices of a menu. Lip 4. Never wider than their column.
- Windows: header 68 with badge-size icon, body padding 20 × 24, usual size 1080 × 700. Snow cap on top. Space between cards 9–12, between groups 18–22.
- Pictures 16:9 or as the cards of the lifts, corners 9–10, on `CDDEEF` while there is none.
- Everything is drawn for 1920 × 1080 and scales with the window; the player's own size is 80–130 % and never under 0.6 of the drawn one.
- Motion: a plate comes in with 140 ms of fade and 14 px of rise; hover lifts a button by 2 px, a press sinks it by 3. Nothing loops in a panel.

### States

| State | Look |
|---|---|
| Hover | face up 2 px and a light shine; the pointer is a hand (`GamePointer.Clickable`) |
| Pressed, chosen | face down 3 px; chosen has a white ring |
| Not now | pale with its words still readable; `Blocked` holds the reason, told by the tip and by a click |
| Keyboard focus | new in M12, see below |
| Empty list | large icon, one bold line, one soft line that says what to do |

### Words and numbers

Plain, warm, short; a sentence ends with a full stop, a button does not. Buttons say what happens ("Delete save"), never "OK". Real minus sign.
Whole dollars `$12,340` (`Kit.Dollars`), short `$12.4k` (`Kit.Brief`), percent without decimals, time `08:00`, dates `Sat, Nov 28` with the year where it
matters. Invariant culture always, whatever the computer is set to.

### What the audit found

1. Buttons could not be reached by keyboard (`focusable = false`), on purpose: W A S D steer the camera. The menus need it → focus is allowed only in them.
2. A question had two answers. Leaving with unsaved progress needs three → `Question.Other`.
3. The menu mixed the game's settings with leaving and starting over → settings get a window of their own, used by the title too.
4. Size and full screen were the only settings kept for the computer → `UiOptions` becomes the one place for all of them.
5. Nothing covered the time a scene needs to build itself → the curtain.
6. No multi-color pictures in the interface but pictures of its own models → pictures of saves and of the mountain are real renders of this game.

## Rules for the menus

- **One kit.** Menus are `Window`s with `Page`s, `Kit.Push` buttons and the same style sheet. New classes start with `menu`, `save` or `title`.
- **One settings window, one save window**, opened from the title and from the game.
- **Keyboard**: arrows and Tab walk, Enter presses, Esc goes one step back. The focus ring is amber, outside the button, and only shows once a key was used.
  Enter answers a question only when the answer can be taken back; red answers want a click or the player's own walk to them.
- **Reduced motion** stops the moving background, camera glides of the title and the pop of the plates.
- **A result is told only when the task says so** (`SaveTask.Finished`), never when it was started.
- **The menus never touch time.** Holding time while the menu is open stays with `ResortUi.HoldTime`, which lets go only of its own pause.

## The pieces

### The title and its mountain (12B.1, 12B.2)

- **`Scenes/Title.unity`** is made by *Chairlift & Co. > Setup > Create or Update Title Scene* (`TitleSceneSetup`, `tools/m12_menus.sh scene`) out of the demo resort's scene: the
  same mountain, tools, buildings and winter stage, without business, guests, the player's camera, the game's interface and everything for development. It is the first scene.
- **`MountainShowcase`** builds the demo resort with play money, one lift or trail a frame, so the curtain can show how far it is. Then the chairs run by the scene's own clock, about 120
  people ski (`ShowcaseSkiers`, the game's own rules for turns, speed and distance), and the camera drifts through five pictures of 22 to 26 seconds (`ShowcaseShot.All`): the mountain, a
  lift line, a groomed trail, the lodge, sunset. Between two of them the picture goes through snow light or dusk. Everything is the same every time; no save, ledger or day exists there.
- **`ShowcaseMountain`** is what the winter's stage reads: deep groomed snow, with the hour and weather of the picture.
- **Held still** (animated background off, or reduced motion): the first picture, chairs and people stand.
- **`TitleScreen`** asks the `ICampaign` beside it. *Continue* is green and says where it goes on; without a good save it is not there and *New Game* is green. A window stands beside the
  menu while there is room, otherwise in its place.
- The curtain's and the regions' pictures are renders of this mountain: `tools/m12_menus.sh pictures`.

### A new company (12B.3, 12B.4)

- **`NewGameWindow`** has two pages: *Your company* (names, first winter, region) and *Difficulty*. The footer says in one sentence what would be started, or what is missing; the
  green button is blocked for as long as `NewCompany.Problem()` has something to say. Only *Start the game* calls `StartNew`.
- **Regions** are the ones of `WorldRegion.All`, with their own text and list of what is there. A choice between them appears by itself when there is more than one. A new region's
  picture is a class `.region__picture--<id>` in `Menus.uss`.
- **Levels** are the four of `DifficultyPreset.All`, signed like trails: circle, square, diamond. Every figure is the preset's; better than Normal is green, worse red.
- Names are written in the usual text field, so every script and input method works; what the interface's own font lacks comes from the system's (checked with Chinese and accents).

### Saved games (12B.5)

- **`SavesWindow`** is the same in the title and in the game: by company at the left, everything known of the chosen save at the right, the one thing to do with it at the bottom. It reads
  `SaveSummary` only. Who opened it does the loading, because only they know what would be lost.
- **`SaveShelf`** holds the filter, the order, the choice and the task under way; it asks before deleting, blocks every button while something runs and says how it ended with the
  task's own words. Nothing is called done before `SaveTask.Succeeded`.
- **What cannot be loaded** has a tag in the list, a sentence that says what can be done, and a blocked button with the reason. A save with a backup offers *Recover the backup* instead.
- **`SavePictures`** reads a picture when its row is first seen, one a frame, keeps 24 and gives them all back when the window closes. A save without one shows the mountain's sign.
- **From a file** lists what lies in `ICampaign.SharedFolder` and opens the folder; the game has no file dialog of the system.
- **`Question`** can now have a third answer and a field to write in. Enter gives the answer that does something, unless the question is red.

### The menu in the game (12B.6, 12B.7)

- **`GameMenus`** owns what belongs to menus in the running game: the menu, *Save Game*, *Load Game*, *Settings*, the veil behind them, the curtain and the news of saves. `ResortUi` opens
  and closes them like its other panels (`MainPanel.Menu` and everything after it). Esc goes back one step: question, window, menu, game.
- **Time** stands still in all of them by the pause `ResortUi.HoldTime` always had: it ends with the menu, and one that the player made stays. The veil keeps every click from the mountain, and
  no letter reaches a tool.
- **`Departure`** is the one way out: to the title, to another save or for good. With something to lose it asks: *Cancel*, *Exit without saving*, *Save and exit*. Saving first is an automatic
  save, and only when it has succeeded does the game go.
- **`GamePicture`** draws the player's camera once more into 16:9 (640 × 360, JPEG, about 60 to 120 KB). A camera does not see the interface, the pointer or the readouts, so nothing has to be hidden.
- **Notices**: automatic saves are a small plate beside the resort's sign (*Saving…*, *Saved*) and get a loud word only when they fail. Everything the player asked for ends with a toast in the
  words of `SaveWords.Done`.
- Without an `ICampaign` in the scene there is no saving, loading or title, and *Start Over* is where *Return to Main Menu* would be.

### Settings (12B.8)

- One window for the title and the game: *General*, *Graphics*, *Controls*, *Keys*. What belongs to a running resort is shown only there. Everything is kept in `PlayerPrefs`, nothing in a save, but for *The next day opens by itself*, which belongs to the game that is played;
  automatic saves are `ICampaign.Autosave` and `AutosaveMinutes`.
- **`GraphicsOptions`**: *High* is the game as it is shipped. Lower settings go on a copy of the render pipeline asset; the asset itself never changes. VSync is on unless the player says otherwise
  (before M12 the frame rate had no limit at all).
- **`CameraOptions`**: speed and zoom from 40 to 200 %, both directions can be turned around. Dragging the map is not affected, the ground stays under the pointer.
- **No sound settings**: the game has no sound yet, so there is nothing to set.

### Loading and transitions (12B.9)

- **`Curtain`** is closed whenever one place becomes another. The work behind it begins when nothing is seen any more and the curtain opens when it is done; there is no waiting for its own sake.
  The chair on the cable rides as far as `SaveTask.Progress` or the building of the mountain has come; where nobody knows how far that is, it rides on without a figure.
- A load that fails before the old game is gone leaves it as it was, with the reason. One that fails later ends at the title, which says why.

### Keyboard and screens (12B.10)

- **`KeyWalk`** walks over the buttons and fields of what is on top (question, window, menu) with arrows and Tab. In the game without a menu the keys belong to the camera. The ring shows only
  while the keys are used.
- Looked at in 1280 × 720, 1440 × 900, 1920 × 1080, 2560 × 1440, 3024 × 1964 and 2560 × 1080: `tools/m12_menus.sh gallery size Sizes`.

## Joining with the real saves

Done with the merge into `feature/m12-core`. What the menus rely on:

1. **`Campaign` is the `ICampaign` of both scenes**: beside `ResortBusiness` in `StarterResort.unity` and beside `TitleScreen` in `Title.unity`, put there by the scene setups. `AtTitle` is true exactly in the title scene.
2. **Changes of scene are the campaign's**: `StartNew` and `Load` go to the resort, `ReturnToTitle` to the title. The menus only close the curtain first.
3. **`Loading` lives longer than a scene.** The new scene's curtain follows it until it is done. A load that fails after the old game is gone ends at the title with `Loading` still holding the
   failed task, so the title can say why.
4. **`Title.unity` is first in the build**, then `StarterResort.unity` (`ReleaseBuild`); `tools/verify.sh setup` makes it after the demo resort, which it is made from.
5. **`TimeHeld`** tells the campaign that time stands still only because a menu is open, so a game saved from the menu goes on when it is loaded.
6. `SampleCampaign`, with its made-up saves, is for tests only.

## Progress

| Step | What | State |
|---|---|---|
| 12B.0 | Audit of M11 and this reference | done |
| 12B.1 | Main menu | done, joined with the real saves |
| 12B.2 | The living mountain behind it | done |
| 12B.3 | New game | done, joined with the real saves |
| 12B.4 | Difficulty | done |
| 12B.5 | Saves | done, joined with the real saves |
| 12B.6 | The menu in the game | done, joined with the real saves |
| 12B.7 | Pictures and notices | done |
| 12B.8 | Settings | done |
| 12B.9 | Loading and transitions | done, joined with the real saves |
| 12B.10 | Keyboard, sizes, screens | done |
| 12B.11 | Review, measurements, real saves | |
