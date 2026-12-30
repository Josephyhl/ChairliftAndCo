# Music and sounds

Step 14.6, decision D119, the owner's request A16 of 2026-12-29: simple, chill music for the whole game, and sounds in the same easy-going style for buttons, building and
upgrading. *Dave the Diver* and *Grand Mountain Adventure* were named for the mood; no melody, sound or recording of theirs, or of anybody else, is in the game.
The owner accepted the sound the same day.

Everything is made by the programs in `tools/audio`, from oscillators and noise up: no samples, no downloads, no licenses to keep track of. All of it is played by one small band
(electric piano, nylon guitar, marimba, vibraphone, kalimba, ukulele, flute, clarinet, a whistle, upright bass, brushed drums), and F, G, A, C and D belong to the key of every piece. The
sounds use only those five notes, so a click or a new lift is never out of tune with the music. The title tune begins C–D–F–A; the same four notes open the day, a new winter and a new game.

## The music

| Piece | Heard | What it is | Beats a minute | Length |
|---|---|---|---|---|
| *First Chair* | title | a kalimba tune over a warm electric piano | 72 | 2:18 |
| *Corduroy* | planning, now and then by day | a small jazz trio before the lifts start | 86 | 2:17 |
| *Trail Map* | planning, now and then by day | marimba, plucked strings and a clarinet that thinks aloud | 92 | 2:15 |
| *Bluebird* | day | a bossa nova for guitar, flute and vibraphone | 126 | 2:06 |
| *Long Green Run* | day | slow drums with a swing, electric piano, a muted guitar | 77 | 2:52 |
| *Gondola* | day | a ukulele, somebody whistles, fingers snap | 104 | 2:13 |
| *Hot Chocolate* | day | a waltz for vibraphone and clarinet | 124 | 2:22 |
| *Last Groomer* | night | wide chords and single notes far up on the slope | 58 | 2:34 |
| *Moonlit Run* | night | an electric piano in no hurry | 66 | 2:23 |

- **Day** is while the resort is open, **night** from 18:00 to 6:00 while it is closed, **planning** the rest. Behind the closed curtain there is no music.
- A piece is heard to its end. Then it is quiet for 5 to 11 seconds, and another follows that has not been heard for longest.
- When the time of day changes the piece fades and one for the new time follows, but only if the change lasts 2 seconds and the piece has been heard for 90: at 420× a day is over in a minute
  and a night in ten seconds, and that must not tear the music apart. Opening a day is the exception: its own music follows on its tune at once.
- The music goes down to half while one of the tunes below is played.

## The sounds

| What happens | Heard |
|---|---|
| Buttons | a soft wooden click (three takes, never the same twice running); cards, tabs and choices a little brighter; + and − up and down; switches up and down; a button that cannot be used two dull notes |
| Windows, panels, cards | open upwards, close downwards; a question asks |
| Time | pause, go on, and one more note for each of the four speeds; skipping a day sounds like the last of them |
| On the mountain | something picked; a station or a trail point set — a trail climbs the five notes as it grows; taken back; turned, wider or another model |
| Built | **lift**: the wheel starts to turn, the towers stand one after another up the hill; **trail**: down in two turns and a spray of snow; **building**: three knocks of the mallet and somebody lights the stove |
| Upgraded | a building or the reservoir: the same house one floor higher; snow guns and snowcats: new machines roll out of the garage |
| Money | borrowed, paid back, a building sold: two coins |
| Taken down | it comes down and the snow settles |
| The day | opened (C–D–F–A and a strum), over with a profit, over with a loss, the next morning; a day waited out has only its morning |
| The winter | a new one (sleigh bells), the goal met, bankrupt |
| News | good, bad, for information, and an alert that knocks twice |
| Saved; a game begins | a short chord; the tune's first notes, heard on while the next scene loads |

- **One thing is one sound.** Everything a click sets off asks for its sound, and of all that is asked for in one frame only the weightiest is heard (the order of `Cue`); what weighs less and comes
  within the next 0.07 s belongs to it too.
- News wait while a tune is played, an alert is heard once and again only when the matter was over for a minute, and mornings and evenings are not rung in more than every ten seconds.

## Settings

*Settings → Sound*: **Volume** for everything (100 %), **Music** (70 %) and **Sounds** (80 %), in steps of ten down to *Off*, kept for the computer like the other settings and part of *Reset all*. Loudness goes with
the square of the figure, so that half sounds about half as loud.

## In the code

- `Runtime/Audio` knows nothing of the resort. `GameSound` (scene object `Sound`, one in every scene) plays: one voice for the music, eight for the sounds. What is heard is decided by two plain classes
  that count time and play nothing: `MusicProgram` (which piece when) and `CueChoice` (which sound of those asked for). Their chance is their own; nothing in the simulation shares it.
- `SoundBank` (`Assets/_Project/Audio/SoundBank.asset`) lists the files. A sound is found by its name: `Click2` is a take of `Cue.Click`. Music is streamed from the disk, sounds are ready in memory. Unity packs both once
  more as Vorbis: the music in its best quality, which costs quiet music only a tenth to a fifth more room, the sounds at 0.7.
- **The interface asks with an event.** `element.Sound(Cue.Click)` sends a `CueEvent` to the root of its panel, where `ResortUi` or `TitleScreen` hands it to `GameSound`; a button needs to know nobody for it.
  `PuffButton`, `Stepper`, `Switch`, `TabStrip`, `Pills`, `ListRow`, `Window`, `SideCard`, `QuestionBox` and `Toasts` do it by themselves, so whatever is made of them has its sounds already.
- `ToolSounds` listens to the three building tools, so keys, buttons and clicks on the mountain sound the same. Putting back a saved game is silent.
- `ResortUi.MoodNow` says which music goes with the hour. The simulation was not touched.
- In batch mode (tests) everything runs, but the listener is turned down: nobody has to hear the tests.

## Making and changing it

```
tools/audio/make.py                  everything, into Assets/_Project/Audio (about a minute)
tools/audio/make.py Bluebird Click1  only these
tools/audio/make.py --check          measures the finished files
```

Needs Python 3 with numpy and scipy, and libsndfile to write the files. `pieces.py` is the music and `effects.py` the sounds, written down as notes; `score.py` plays a piece and masters it, `instruments.py` is the
band, `dsp.py` filters, rooms, loudness and files. The same source gives the same sound every time, to the last sample, and a file that would sound as before is left alone.

- **Another take or another piece**: write it, name it in `ALL`, run `make.py` with its name, then *Chairlift & Co. → Setup → Create or Update Sound Bank* (or `tools/verify.sh setup`).
- **A new kind of sound**: a line in `Cue` where its weight belongs, a file with that name, and `Sound(Cue.…)` where it happens. `SoundTests` fails while one of them is missing.
- A file from somewhere else can take the place of any of these; it needs its line in [ASSET_LICENSES.md](ASSET_LICENSES.md) first.

## Measured

- `make.py --check`: 53 files, 17.0 MB. Music −18 LUFS (night −19 and −20), clicks −28, tunes −17 to −22 at their loudest; no peak over −1 dB, nothing cut off, every sound starts within 30 ms, and no note outside the five.
- At the volumes the game starts with, every sound stands at least 8 dB above nine tenths of the music in the part of the hearing range it is heard by, and 17 dB or more above half of it.
- Recorded at the listener of the running game: each sound comes within 22 ms of the click (a new trail within 100), and music and sounds are as loud as they are meant to be. A minute of play is about −25 LUFS, with 9 dB to spare.
- `SoundTests` (EditMode) and `SoundPlayModeTests`: every sound has its file, ninety minutes of music at a time with five different beginnings, one sound and the right one for each thing the player does, and the music through a day.

## Known limits

- Nothing on the mountain itself is heard: no lifts, skiers, wind or snow guns.
- Not tried: Windows, and changing headphones or speakers while the game runs (the music is started again then).
