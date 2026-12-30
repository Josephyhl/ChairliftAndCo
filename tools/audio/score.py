"""How music is written down here, and how it becomes sound: bars of notes in text, parts for the instruments, a mix.

A line of notes: "C5:1 D5:.5 E5 r:2 | …" – name, colon, beats; without beats as long as the one before; r is a rest; | ends a bar.
Every bar is counted, so a slip of the pen stops the run."""
import numpy as np

import instruments
from dsp import SR, convolve, db, echo, even, fade, highpass, limit, loudness, midi, room, shelf, stereo, times, tremolo, wander, warm

SPACES = {"club": (0.8, 0.45, 0.006, 6), "lodge": (1.3, 0.5, 0.010, 3), "valley": (3.2, 0.55, 0.028, 4)}
_rooms = {}

DRUMS = {"k": "kick", "s": "snare", "r": "rim", "h": "hat", "o": "open", "a": "shaker", "w": "swish", "t": "tap", "d": "ride", "l": "sleigh", "n": "snap", "c": "conga"}


def space(name):
    if name not in _rooms:
        _rooms[name] = room(*SPACES[name])
    return _rooms[name]


def notes(text, bar=4.0):
    """[(beat, beats, midi)] and the length of it all."""
    out, at, long = [], 0.0, 1.0
    for number, one in enumerate(b for b in text.split("|") if b.strip()):
        begin = at
        for word in one.split():
            name, _, beats = word.partition(":")
            long = float(beats) if beats else long
            if name != "r":
                out.append((at, long, midi(name)))
            at += long
        if abs(at - begin - bar) > 1e-6:
            raise ValueError("bar %d has %.3f beats instead of %g: %s" % (number + 1, at - begin, bar, one.strip()))
    return out, at


def chord(text):
    return [midi(name) for name in text.split()]


class Part:
    """What one instrument plays, and where it sits in the mix.

    level: how loud it is while it plays, in LUFS. room, echo: how much of it goes there, in decibels. tune: it carries a melody, for which the chords make way.
    loose: how far from the beat it strays, in seconds. wide: chorus. sway: tremolo from side to side."""

    def __init__(self, piece, instrument, level, pan=0.0, room=-14.0, echo=None, tune=False, loose=0.005, wide=0.0, sway=0.0, tone=None):
        self.piece, self.instrument, self.level, self.pan, self.room, self.echo, self.tune, self.loose, self.wide, self.sway, self.tone = piece, instrument, level, pan, room, echo, tune, loose, wide, sway, tone
        self.events, self.pads = [], []
        self.rng = np.random.default_rng(piece.seed * 7919 + instruments.hash_of(instrument) + len(piece.parts))
        piece.parts.append(self)

    def play(self, at, line, strength=0.6, up=0):
        """Plays a line of notes from a beat on."""
        for beat, beats, m in notes(line, self.piece.bar)[0]:
            self.events.append((at + beat, beats, m + up, strength))

    def hit(self, at, note, beats, strength=0.6):
        self.events.append((at, beats, midi(note) if isinstance(note, str) else note, strength))

    def strum(self, at, tones, beats, strength=0.6, spread=0.018, down=True):
        """A chord whose notes follow each other quickly, as a thumb or a hand plays it. spread: seconds between them."""
        tones = chord(tones) if isinstance(tones, str) else tones
        for i, m in enumerate(tones if down else tones[::-1]):
            self.events.append((at + i * spread * self.piece.bpm / 60.0, beats, m, strength * (1.0 - 0.05 * i)))

    def hold(self, at, tones, beats, strength=0.6, **how):
        """A chord of the pad."""
        self.pads.append((at, chord(tones) if isinstance(tones, str) else tones, beats, strength, how))

    def beats(self, at, pattern, step=0.5, strength=0.6):
        """Drums drawn as letters, one for each step (see DRUMS). Small letters are soft, dots are rests."""
        for i, c in enumerate(pattern.replace(" ", "")):
            if c != ".":
                self.events.append((at + i * step, 0.0, DRUMS[c.lower()], strength * (1.0 if c.isupper() else 0.6)))


class Piece:
    def __init__(self, bpm, bar=4.0, swing=0.5, grid=1.0, seed=1, space="lodge"):
        """swing: where in its pair the second note of a pair falls (0.5 even, 0.66 triplets). grid: beats in such a pair."""
        self.bpm, self.bar, self.swing, self.grid, self.seed, self.space = bpm, bar, swing, grid, seed, space
        self.parts = []

    def part(self, instrument, level, pan=0.0, **more):
        return Part(self, instrument, level, pan, **more)

    def seconds(self, beat):
        whole, rest = divmod(beat / self.grid, 1.0)
        rest = rest / 0.5 * self.swing if rest < 0.5 else self.swing + (rest - 0.5) / 0.5 * (1.0 - self.swing)
        return (whole + rest) * self.grid * 60.0 / self.bpm

    def end(self):
        return max([at + beats for part in self.parts for at, beats, _, _ in part.events] + [at + beats for part in self.parts for at, _, beats, _, _ in part.pads])

    def make_way(self):
        """A chord does not hold the note just below a long note of the tune, which would grate: it takes the next one down."""
        tune = [(at, at + beats, m) for part in self.parts if part.tune for at, beats, m, _ in part.events if beats >= 0.75]

        def moved(at, beats, m):
            grates = any(a < at + beats - 0.2 and at < b - 0.2 and (t - m) % 12 == 1 for a, b, t in tune)
            return m - 2 if grates else m

        for part in self.parts:
            if not part.tune and part.instrument not in ("bass", "drums", "wind", "dust"):
                part.events = [(at, beats, moved(at, beats, m), v) for at, beats, m, v in part.events]
                part.pads = [(at, [moved(at, beats, m) for m in tones], beats, v, how) for at, tones, beats, v, how in part.pads]

    def _voice(self, part, number, total, lead):
        """The part alone, from near by."""
        if part.instrument in instruments.VOICES:
            sung = [(lead + self.seconds(at) + part.rng.normal(0.0, part.loose), self.seconds(at + beats) - self.seconds(at), m, v ** 1.2) for at, beats, m, v in sorted(part.events)]
            sung = [(a, max(0.05, min(s, sung[i + 1][0] - a) if i + 1 < len(sung) else s), m, v) for i, (a, s, m, v) in enumerate(sung)]
            return instruments.line(part.instrument, sung, total / SR, self.seed + number)[:total]
        if part.instrument in instruments.UNDER:
            out = np.zeros(total)
            for at, beats, _, _ in part.events:
                start, long = int(SR * self.seconds(at)), self.seconds(at + beats) - self.seconds(at)
                under = fade(instruments.UNDER[part.instrument](long, self.seed), 4.0, 6.0)[:total - start]
                out[start:start + len(under)] += under
            return out
        if part.instrument == "pad":
            out = np.zeros((total, 2))
            for i, (at, tones, beats, v, how) in enumerate(part.pads):
                start = int(SR * (lead + self.seconds(at)))
                held = instruments.pad(tones, self.seconds(at + beats) - self.seconds(at), self.seed * 31 + number * 7 + i, **how)
                size = min(len(held), total - start)
                out[start:start + size] += held[:size] * v
            return out
        out = np.zeros(total)
        player = instruments.player(part.instrument)
        for at, beats, m, v in sorted(part.events, key=lambda e: e[0]):
            stray = np.clip(part.rng.normal(0.0, part.loose), -2.5 * part.loose, 2.5 * part.loose)
            start = int(SR * max(0.0, lead + self.seconds(at) + stray))
            v, take = float(np.clip(v * part.rng.normal(1.0, 0.07), 0.05, 1.0)), int(part.rng.integers(4))
            if part.instrument == "drums":
                ring = player.hit(m, take)
                size = min(len(ring), total - start)
                out[start:start + size] += ring[:size] * v ** 1.3
                continue
            ring = player.note(m, v, take)
            held = int(SR * max(0.04, self.seconds(at + beats) - self.seconds(at)))
            size = min(len(ring), held + int(SR * player.release * 7), total - start)
            if size <= 0:
                continue
            tone = ring[:size] * v ** 1.3
            if size > held:
                tone[held:] *= np.exp(-times(size - held) / player.release)
            out[start:start + size] += tone
        return instruments.TONES[part.instrument](out) if part.instrument in instruments.TONES else out

    def render(self, tail=4.5):
        """The mix, not yet at its final loudness."""
        self.make_way()
        lead = 0.02  # nothing can start before the beginning
        total = int(SR * (self.seconds(self.end()) + tail))
        dry, wet, far = np.zeros((total, 2)), np.zeros((total, 2)), np.zeros((total, 2))
        for number, part in enumerate(self.parts):
            if not part.events and not part.pads:
                continue
            one = self._voice(part, number, total, lead)
            if part.tone:
                one = part.tone(one)
            if part.wide:
                one = (1.0 - 0.35 * part.wide) * stereo(one) + part.wide * wander(one)
            if part.sway:
                one = tremolo(one, 4.4, part.sway)
            gain = db(part.level - loudness(one)) * np.sqrt(2.0)
            angle = (np.clip(part.pan, -1.0, 1.0) + 1.0) * np.pi / 4.0
            for side, share in ((0, np.cos(angle)), (1, np.sin(angle))):
                heard = (one if one.ndim == 1 else one[:, side]) * (gain * share)
                dry[:, side] += heard
                if part.room is not None:
                    wet[:, side] += heard * db(part.room)
                if part.echo is not None:
                    far[:, side] += heard * db(part.echo)
        if np.any(far):
            heard = echo(highpass(far, 250, 1), (0.75 if self.bpm > 95 else 0.5) * 60.0 / self.bpm, 0.42)[:total]
            dry += heard
            wet += 0.35 * heard
        return dry + highpass(convolve(wet, space(self.space))[:total], 160, 1) * 1.4


def master(x, target=-18.0, ceiling=-1.5, end=3.0, air=1.5):
    """Brings a piece to the common loudness, evens it out a little and lets it end in silence."""
    x = shelf(highpass(x, 28.0, 2), 3500, air)
    x = x * db(target - loudness(x))
    x = even(x, 1.5, target - 2.0, 0.25)
    x = warm(x * db(3.0), 0.55) * db(-3.0)
    for _ in range(2):
        x = limit(x * db(target - loudness(x)), ceiling)
    return fade(x, 0.0, end)
