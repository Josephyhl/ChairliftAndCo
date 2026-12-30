"""The band. Each instrument is a small model of how the real one sounds: bars and tines as a few dying sines, strings as their overtones, drums as noise and a falling tone.

An instrument gives the whole ring of a note once (`ring`) and keeps it; the score cuts it where the note ends."""
import numpy as np

from scipy import signal

from dsp import SR, bandpass, bell, db, highpass, hz, loudest, lowpass, shelf, times, warm

TAU = 2.0 * np.pi


def _dying(freq, dies, n):
    """A sine that dies away: exp(-t / dies) * sin(TAU * freq * t), made in blocks because each block is the first one times a number."""
    n = min(n, int(SR * dies * 9.0))
    turn = (-1.0 / dies + 1j * TAU * freq) / SR
    first = np.exp(turn * np.arange(1024))
    jumps = np.exp(turn * 1024 * np.arange(-(-n // 1024)))
    return np.outer(jumps, first).imag.ravel()[:n]


def _noise(seconds, seed):
    return np.random.default_rng(seed).standard_normal(int(SR * seconds))


def _knock(n, low, high, dies, seed):
    """The short dry sound of a mallet or a finger before the tone."""
    size = min(n, int(SR * dies * 9))
    out = np.zeros(n)
    out[:size] = bandpass(_noise(size / SR + 0.01, seed)[:size], low, high) * np.exp(-times(size) / dies)
    return out / max(1e-9, np.abs(out).max())


class Instrument:
    release = 0.12
    takes = 2  # how many slightly different takes of the same note there are
    steps = 9  # and how many strengths

    def __init__(self):
        self._kept = {}

    def note(self, m, v, take):
        """The whole ring of a note struck with v (0–1)."""
        key = (m, max(1, round(v * self.steps)), take % self.takes)
        if key not in self._kept:
            self._kept[key] = self.ring(m, key[1] / self.steps, np.random.default_rng(1000 * m + 10 * key[1] + key[2]))
        return self._kept[key]

    def ring(self, m, v, rng):
        raise NotImplementedError


class Bars(Instrument):
    """Marimba, vibraphone, kalimba, glockenspiel: they differ in their overtones and in how long they ring."""

    def __init__(self, modes, ring, slope, knock=(500, 1500, 0.004, 0.1), release=0.12, hard=1.2, bend=0.0, body=None):
        super().__init__()
        self.modes, self.rings, self.slope, self.knock, self.release, self.hard, self.bend, self.body = modes, ring, slope, knock, release, hard, bend, body

    def ring(self, m, v, rng):
        f, lasts = hz(m), self.rings * 2.0 ** (-(m - 60) / self.slope)
        n = int(SR * min(8.0, max(0.12, lasts * 7.0)))
        t = times(n)
        phase = TAU * f * (t + self.bend * 0.02 * (1.0 - np.exp(-t / 0.02)))
        out = np.zeros(n)
        for ratio, level, share in self.modes:
            if f * ratio > 14000:
                continue
            strength = level * (1.0 if ratio == 1 else v ** self.hard * rng.uniform(0.85, 1.15))
            out += strength * np.exp(-t / (lasts * share)) * np.sin(ratio * phase)
        out *= 1.0 - np.exp(-t / 0.0009)
        low, high, dies, level = self.knock
        out += level * v * _knock(n, low, high, dies, int(rng.integers(1 << 30)))
        if self.body:
            freq, dies, level = self.body
            out += level * v * np.exp(-t / dies) * np.sin(TAU * freq * t)
        return out


class ElectricPiano(Instrument):
    """A soft tine piano: nearly a sine when played quietly, and it growls a little when struck."""
    release = 0.16

    def __init__(self, bark=1.0, tine=1.0):
        super().__init__()
        self.bark, self.tine = bark, tine

    def ring(self, m, v, rng):
        f, lasts = hz(m), 1.9 * 2.0 ** (-(m - 60) / 22.0)
        n = int(SR * min(8.0, lasts * 5.5))
        t = times(n)
        w = TAU * f * t
        index = self.bark * (0.18 + 1.05 * v ** 1.4) * 2.0 ** (-(m - 60) / 30.0) * (0.35 + 0.65 * np.exp(-t / (0.3 * lasts)))
        body = np.sin(w + index * np.sin(w + 0.4)) + 0.10 * np.sin(2.0 * w)
        body *= 0.55 * np.exp(-t / (0.38 * lasts)) + 0.45 * np.exp(-t / (1.5 * lasts))
        ratio = 14 if f * 14 < 5200 else 7 if f * 7 < 6500 else 4
        ting = 0.09 * self.tine * v ** 1.5 * np.exp(-t / 0.055) * np.sin(ratio * w)
        out = (body + ting) * (1.0 - np.exp(-t / 0.0022))
        return out + 0.018 * v * _knock(n, 150, 600, 0.006, int(rng.integers(1 << 30)))


class Strings(Instrument):
    """Plucked strings from their overtones: where the finger plucks takes some away, and the high ones die first."""

    def __init__(self, ring=1.9, slope=22, pick=0.18, soft=2400.0, bodies=((104, 0.06, 0.10), (196, 0.045, 0.08)), finger=0.05, release=0.10, count=30, tilt=1.0, late=0.0, low=52):
        super().__init__()
        self.rings, self.slope, self.pick, self.soft, self.bodies, self.finger, self.release, self.count, self.tilt, self.late, self.low = ring, slope, pick, soft, bodies, finger, release, count, tilt, late, low

    def ring(self, m, v, rng):
        f, lasts = hz(m), self.rings * 2.0 ** (-(m - self.low) / self.slope)
        n = int(SR * min(6.0, max(0.15, lasts * 6.5)))
        t = times(n)
        pick = self.pick * rng.uniform(0.9, 1.1)
        out = np.zeros(n)
        total = 0.0
        for k in range(1, self.count + 1):
            fk = k * f * np.sqrt(1.0 + 3e-5 * k * k)
            if fk > 9500:
                break
            level = abs(np.sin(np.pi * k * pick)) / k ** self.tilt * np.exp(-fk / (self.soft * (0.55 + 0.75 * v)))
            total += level if k <= 3 else 0.0
            dies = lasts / (1.0 + 0.2 * (k - 1) + (fk / 3800.0) ** 2)
            stray = rng.uniform(0.15, 0.55)
            for share, freq, long in ((0.62, fk, dies), (0.38, fk + stray, 1.7 * dies)):
                tone = _dying(freq, long, n)
                swell = 1.0 if self.late == 0.0 or k == 1 else 1.0 - 0.6 * np.exp(-t[:len(tone)] / self.late)
                out[:len(tone)] += share * level * swell * tone
        out /= max(0.2, total)
        for freq, dies, level in self.bodies:
            out += level * v * np.exp(-t / dies) * np.sin(TAU * freq * t)
        out *= 1.0 - np.exp(-t / 0.0014)
        return out + self.finger * v * _knock(n, 900, 3800, 0.003, int(rng.integers(1 << 30)))


# ---- Those that hold their tone ----

PERIOD = 1 << 16


def _table(levels, seed=5):
    """One period of a tone from its overtones."""
    x = np.arange(PERIOD) / PERIOD
    phases = np.random.default_rng(seed).uniform(0.0, TAU, len(levels))
    phases[0] = 0.0
    return sum(level * np.sin(TAU * (k + 1) * x + phases[k]) for k, level in enumerate(levels))


def _follow(table, phase):
    return table.take((phase * PERIOD).astype(np.int64) & (PERIOD - 1))


def pad(notes, seconds, seed, attack=0.9, release=1.8, bright=850.0, tilt=1.0):
    """A choir of slightly untuned voices that comes and goes slowly."""
    rng = np.random.default_rng(seed)
    n = int(SR * (seconds + release))
    t = times(n)
    out = np.zeros((n, 2))
    for m in notes:
        count = max(1, min(24, int(5000 / hz(m))))
        levels = [np.exp(-k * hz(m) / bright) / k ** tilt for k in range(1, count + 1)]
        table = _table(np.array(levels) / levels[0], seed + int(m))
        for cents, pan in ((-6.0, -0.75), (0.5, 0.0), (6.5, 0.75)):
            drift = 2.2 * np.sin(TAU * (rng.uniform(0.08, 0.22) * t + rng.uniform()))
            f = hz(m) * 2.0 ** ((cents + drift) / 1200.0)
            voice = _follow(table, np.cumsum(f) / SR + rng.uniform())
            out[:, 0] += voice * np.sqrt(0.5 - 0.5 * pan)
            out[:, 1] += voice * np.sqrt(0.5 + 0.5 * pan)
    rise = np.minimum(1.0, t / attack)
    fall = np.clip((t - seconds) / release, 0.0, 1.0)
    return out / (2.2 * np.sqrt(len(notes))) * (np.sin(0.5 * np.pi * rise) ** 2 * np.cos(0.5 * np.pi * fall) ** 2)[:, None]


VOICES = {
    # overtones, breath, vibrato in cents, attack, release
    "flute": ((1.0, 0.22, 0.09, 0.03, 0.012), 0.05, 13.0, 0.055, 0.10),
    "whistle": ((1.0, 0.05, 0.015), 0.06, 20.0, 0.045, 0.09),
    "clarinet": ((1.0, 0.05, 0.36, 0.035, 0.13, 0.02, 0.045, 0.01, 0.015), 0.018, 6.0, 0.05, 0.09),
}


def line(voice, notes, total, seed):
    """A melody on one breath after another. notes: (start, seconds, midi, strength), in order; a note that follows at once is slurred."""
    overtones, breath, vibrato, attack, release = VOICES[voice]
    rng = np.random.default_rng(seed)
    n = int(SR * total)
    t = times(n)
    pitch, level, since = np.zeros(n), np.zeros(n), np.full(n, 0.0)
    first = int(SR * notes[0][0]) if notes else 0
    pitch[:max(0, first)] = notes[0][2] if notes else 60
    end = 0.0
    for i, (start, seconds, m, v) in enumerate(notes):
        a = int(SR * start)
        b = int(SR * notes[i + 1][0]) if i + 1 < len(notes) else n
        pitch[a:b] = m
        since[a:b] = t[:b - a]
        slurred = i > 0 and start - end < 0.06
        c = min(n, int(SR * (start + seconds)))
        swell = 0.86 + 0.14 * np.sin(np.pi * np.clip(t[:c - a] / max(seconds, 0.05), 0.0, 1.0))
        level[a:c] = v * swell
        if slurred:  # the breath goes on; the tongue only touches the note
            dip = int(SR * 0.018)
            level[a:a + dip] *= 0.72
        end = start + seconds
    # The pitch slides into the next note and a breath cannot jump.
    k = np.exp(-1.0 / (SR * 0.011))
    pitch = signal.lfilter([(1 - k) ** 2], [1.0, -2 * k, k * k], pitch - pitch[0]) + pitch[0]
    up, down = np.exp(-1.0 / (SR * attack / 2.6)), np.exp(-1.0 / (SR * release / 2.6))
    rise = signal.lfilter([(1 - up) ** 2], [1.0, -2 * up, up * up], level)
    fall = signal.lfilter([(1 - down) ** 2], [1.0, -2 * down, down * down], level)
    level = np.where(level > 0.0, rise, np.minimum(fall, np.maximum(rise, fall)))
    level = signal.filtfilt([1 - np.exp(-1.0 / (SR * 0.003))], [1.0, -np.exp(-1.0 / (SR * 0.003))], level)
    shake = vibrato * np.clip((since - 0.22) / 0.5, 0.0, 1.0) * np.sin(TAU * np.cumsum(4.9 + 0.35 * np.sin(TAU * 0.31 * t)) / SR)
    f = hz(pitch + shake / 100.0)
    phase = np.cumsum(f) / SR
    top = hz(max([m for _, _, m, _ in notes], default=60))
    out = _follow(_table([x for k, x in enumerate(overtones) if (k + 1) * top < 12000], 9), phase)
    air = rng.standard_normal(n)
    air = 0.6 * bandpass(air, 900, 5200, 1) + 0.4 * air * 0.12
    # Breath sounds mostly at the pitch itself: the pipe picks it out of the noise.
    near = np.sin(TAU * phase + 1.6 * lowpass(rng.standard_normal(n), 40, 2) * 6.0)
    return level * (out * (1.0 + 0.03 * np.sin(TAU * 4.9 * t)) + breath * (air * 0.8 + near * 0.7))


# ---- What lies under the music ----

def wind(seconds, seed):
    """Far away on the ridge, now more, now less."""
    rng = np.random.default_rng(seed)
    n = int(SR * seconds)
    t = times(n)
    noise = rng.standard_normal(n)
    gust = [0.55 + 0.45 * np.sin(TAU * (a * t + rng.uniform())) for a in (0.031, 0.047, 0.071)]
    return bandpass(noise, 180, 420, 1) * gust[0] + 0.7 * bandpass(noise, 420, 900, 1) * gust[1] * gust[0] + 0.35 * bandpass(noise, 900, 2200, 1) * gust[2] * gust[1]


def dust(seconds, seed):
    """An old record: a soft hiss and now and then a crackle."""
    rng = np.random.default_rng(seed)
    n = int(SR * seconds)
    clicks = np.zeros(n)
    at = rng.integers(0, n, int(seconds * 7))
    clicks[at] = rng.choice([-1.0, 1.0], len(at)) * rng.uniform(0.15, 0.6, len(at)) ** 2
    return 10.0 * bandpass(clicks, 600, 3800, 1) + 0.05 * bandpass(rng.standard_normal(n), 400, 5000, 1)


UNDER = {"wind": wind, "dust": dust}


# ---- Drums ----

class Drums:
    """A soft kit. Every hit has a few takes, so that a row of them does not sound like a machine."""

    # How loud each is next to a kick of the same strength, in decibels.
    BALANCE = {"kick": -3.0, "snare": -1.0, "rim": -6.0, "hat": -9.0, "open": -9.0, "shaker": -9.0, "swish": -10.0, "tap": -5.0, "ride": -9.0, "sleigh": -9.0, "snap": -5.0, "conga": -4.0,
               "puff": 0.0, "thud": 0.0, "hammer": 0.0, "whoosh": 0.0, "carve": 0.0, "rise": 0.0}

    def __init__(self):
        self._kept = {}

    def hit(self, name, take):
        if name not in self._kept:
            made = [getattr(self, "_" + name)(np.random.default_rng(hash_of(name) + 17 * i)) for i in range(4)]
            self._kept[name] = [x * db(self.BALANCE[name] - 20.0 - loudest(x)) for x in made]
        return self._kept[name][take % 4]

    @staticmethod
    def _kick(rng):
        t = times(int(SR * 0.42))
        f = 47.0 + 62.0 * np.exp(-t / 0.022) + 14.0 * np.exp(-t / 0.09)
        out = np.sin(TAU * np.cumsum(f) / SR) * np.exp(-t / 0.105) * (1.0 - np.exp(-t / 0.0012))
        return warm(1.25 * out + 0.05 * _knock(len(t), 900, 2600, 0.003, int(rng.integers(1 << 30))), 1.1)

    @staticmethod
    def _snare(rng):
        """Lo-fi: a dull tone, a papery noise."""
        t = times(int(SR * 0.3))
        tone = np.sin(TAU * (182.0 * t + 0.35 * (1.0 - np.exp(-t / 0.012)))) * np.exp(-t / 0.045) + 0.4 * np.sin(TAU * 331.0 * t) * np.exp(-t / 0.025)
        wires = bandpass(rng.standard_normal(len(t)), 900, 6200, 1) * (0.7 * np.exp(-t / 0.05) + 0.3 * np.exp(-t / 0.11))
        return (0.55 * tone + 0.55 * wires / np.abs(wires).max()) * (1.0 - np.exp(-t / 0.0008))

    @staticmethod
    def _rim(rng):
        t = times(int(SR * 0.12))
        out = sum(a * np.sin(TAU * f * rng.uniform(0.995, 1.005) * t) * np.exp(-t / d) for f, a, d in ((830, 0.5, 0.012), (1730, 1.0, 0.014), (2480, 0.55, 0.008), (4100, 0.2, 0.004)))
        return out * (1.0 - np.exp(-t / 0.0004)) * 0.7 + 0.08 * _knock(len(t), 1500, 5000, 0.002, int(rng.integers(1 << 30)))

    @staticmethod
    def _hat(rng):
        t = times(int(SR * 0.09))
        return lowpass(highpass(rng.standard_normal(len(t)), 6500, 3), 12500, 1) * np.exp(-t / 0.017) * (1.0 - np.exp(-t / 0.0007)) * 0.3

    @staticmethod
    def _open(rng):
        t = times(int(SR * 0.42))
        return lowpass(highpass(rng.standard_normal(len(t)), 6000, 3), 12000, 1) * np.exp(-t / 0.1) * (1.0 - np.exp(-t / 0.001)) * 0.25

    @staticmethod
    def _shaker(rng):
        """The beads fly for a moment before they hit the wall."""
        t = times(int(SR * 0.13))
        shape = np.exp(-0.5 * ((t - 0.032) / 0.014) ** 2) + 0.35 * np.exp(-np.maximum(t - 0.04, 0.0) / 0.018) * (t > 0.03)
        return lowpass(bandpass(rng.standard_normal(len(t)), 4200, 9800, 2), 9000, 1) * shape * 0.42

    @staticmethod
    def _swish(rng):
        """A brush drawn across the skin."""
        t = times(int(SR * 0.5))
        shape = np.sin(np.pi * np.clip(t / 0.42, 0.0, 1.0)) ** 1.6
        return bandpass(rng.standard_normal(len(t)), 1300, 7000, 1) * shape * 0.16

    @staticmethod
    def _tap(rng):
        """A brush falling on the skin."""
        t = times(int(SR * 0.2))
        out = bandpass(rng.standard_normal(len(t)), 1100, 6500, 1) * (np.exp(-t / 0.02) + 0.3 * np.exp(-t / 0.06)) * 0.4
        return (out + 0.22 * np.sin(TAU * 205.0 * t) * np.exp(-t / 0.035)) * (1.0 - np.exp(-t / 0.0012))

    @staticmethod
    def _ride(rng):
        t = times(int(SR * 0.9))
        out = sum(a * np.sin(TAU * f * t + rng.uniform(0, TAU)) * np.exp(-t / d) for f, a, d in ((3170, 0.5, 0.10), (4430, 0.5, 0.16), (5810, 0.45, 0.22), (7350, 0.4, 0.25), (8990, 0.3, 0.2)))
        return (0.10 * out + 0.10 * lowpass(highpass(rng.standard_normal(len(t)), 5200, 2), 11000, 1) * np.exp(-t / 0.13)) * (1.0 - np.exp(-t / 0.0015))

    @staticmethod
    def _sleigh(rng):
        t = times(int(SR * 0.5))
        out = np.zeros(len(t))
        for _ in range(4):  # the little bells do not hit together
            at = rng.uniform(0.0, 0.035)
            u = np.maximum(t - at, 0.0)
            for f in (5230.0, 6240.0, 7410.0, 8320.0):
                out += (t > at) * np.sin(TAU * f * rng.uniform(0.985, 1.015) * u) * np.exp(-u / rng.uniform(0.05, 0.12)) * (1.0 - np.exp(-u / 0.001)) * rng.uniform(0.4, 1.0)
        return 0.055 * out

    @staticmethod
    def _snap(rng):
        t = times(int(SR * 0.16))
        out = bandpass(rng.standard_normal(len(t)), 1500, 3400, 2) * (np.exp(-t / 0.012) + 0.7 * np.exp(-np.maximum(t - 0.011, 0) / 0.016) * (t > 0.011))
        return out * (1.0 - np.exp(-t / 0.0005)) * 0.5

    @staticmethod
    def _conga(rng):
        t = times(int(SR * 0.35))
        f = 196.0 * (1.0 + 0.10 * np.exp(-t / 0.018))
        return (np.sin(TAU * np.cumsum(f) / SR) * np.exp(-t / 0.075) + 0.2 * np.sin(TAU * np.cumsum(1.58 * f) / SR) * np.exp(-t / 0.03)) * (1.0 - np.exp(-t / 0.001)) + 0.08 * _knock(len(t), 700, 2500, 0.004, int(rng.integers(1 << 30)))


    @staticmethod
    def _puff(rng):
        """Snow falls off a roof."""
        t = times(int(SR * 0.45))
        shape = (1.0 - np.exp(-t / 0.012)) * np.exp(-t / 0.085)
        return lowpass(bandpass(rng.standard_normal(len(t)), 220, 2600, 1), 3200, 1) * shape

    @staticmethod
    def _thud(rng):
        """Something heavy is put down on snow."""
        t = times(int(SR * 0.4))
        f = 74.0 + 60.0 * np.exp(-t / 0.018)
        body = np.sin(TAU * np.cumsum(f) / SR) * np.exp(-t / 0.075) + 0.35 * np.sin(TAU * 168.0 * t) * np.exp(-t / 0.04)
        return (body + 0.35 * lowpass(rng.standard_normal(len(t)), 900, 2) * np.exp(-t / 0.03)) * (1.0 - np.exp(-t / 0.0015))

    @staticmethod
    def _hammer(rng):
        """A wooden mallet on a beam."""
        t = times(int(SR * 0.16))
        out = sum(a * np.sin(TAU * f * rng.uniform(0.985, 1.015) * t) * np.exp(-t / d) for f, a, d in ((349.0, 1.0, 0.022), (880.0, 0.5, 0.013), (1568.0, 0.3, 0.008), (2790.0, 0.12, 0.005)))
        return out * (1.0 - np.exp(-t / 0.0005)) + 0.14 * _knock(len(t), 700, 3200, 0.003, int(rng.integers(1 << 30)))

    @staticmethod
    def _whoosh(rng):
        """Air that opens up."""
        t = times(int(SR * 0.42))
        shape = np.sin(np.pi * np.clip(t / 0.36, 0.0, 1.0)) ** 2
        low, high = bandpass(rng.standard_normal(len(t)), 350, 1400, 1), bandpass(rng.standard_normal(len(t)), 1400, 5200, 1)
        share = np.clip(t / 0.3, 0.0, 1.0)
        return (low * (1.0 - share) + 0.8 * high * share) * shape

    @staticmethod
    def _carve(rng):
        """A ski drawn through corduroy: a long soft hiss that swings once to each side."""
        t = times(int(SR * 1.0))
        noise = rng.standard_normal(len(t))
        shape = np.sin(np.pi * np.clip(t / 0.5, 0.0, 1.0)) ** 1.5 + 0.75 * np.sin(np.pi * np.clip((t - 0.42) / 0.5, 0.0, 1.0)) ** 1.5
        return (bandpass(noise, 1100, 3800, 1) + 0.45 * bandpass(noise, 3800, 7600, 1)) * shape

    @staticmethod
    def _rise(rng):
        """A drive wheel that starts to turn: a low hum that climbs a fifth."""
        t = times(int(SR * 0.95))
        f = 87.3 * 2.0 ** (7.0 / 12.0 * np.clip(t / 0.7, 0.0, 1.0) ** 1.3)
        phase = TAU * np.cumsum(f) / SR
        shape = np.sin(np.pi * np.clip(t / 0.95, 0.0, 1.0)) ** 1.2
        return (np.sin(phase) + 0.4 * np.sin(2 * phase) + 0.22 * np.sin(3 * phase) + 0.1 * np.sin(4 * phase) + 0.12 * bandpass(rng.standard_normal(len(t)), 300, 1600, 1)) * shape


def hash_of(name):
    """A number for a word that is the same in every run."""
    out = 0
    for c in name:
        out = (out * 31 + ord(c)) % 1000003
    return out


# ---- The band ----

# Tuned to sit together: soft attacks, little above 6 kHz.
_BAND = {
    "epiano": lambda: ElectricPiano(),
    "marimba": lambda: Bars(((1, 1.0, 1.0), (3.96, 0.30, 0.16), (9.6, 0.10, 0.05)), ring=0.30, slope=17, knock=(450, 1700, 0.004, 0.09), release=0.2),
    "vibes": lambda: Bars(((1, 1.0, 1.0), (2.0, 0.05, 0.6), (4.0, 0.22, 0.25), (10.2, 0.06, 0.05)), ring=1.35, slope=24, knock=(350, 1100, 0.005, 0.05), release=0.35),
    "kalimba": lambda: Bars(((1, 1.0, 1.0), (2.0, 0.10, 0.5), (3.0, 0.05, 0.3), (5.95, 0.24, 0.10), (11.2, 0.05, 0.04)), ring=0.55, slope=26, knock=(800, 3200, 0.003, 0.14), release=0.4, bend=0.10, body=(178, 0.03, 0.10)),
    "bells": lambda: Bars(((1, 1.0, 1.0), (2.0, 0.07, 0.6), (4.05, 0.20, 0.28), (9.1, 0.05, 0.08)), ring=1.15, slope=26, knock=(2500, 6000, 0.002, 0.03), release=0.8),
    "guitar": lambda: Strings(),
    "ukulele": lambda: Strings(ring=0.62, slope=26, pick=0.24, soft=3100.0, bodies=((262, 0.03, 0.07), (410, 0.03, 0.07)), finger=0.07, release=0.08, count=22, low=64),
    "muted": lambda: Strings(ring=0.20, slope=30, pick=0.16, soft=1900.0, bodies=((110, 0.05, 0.12), (215, 0.035, 0.10)), finger=0.05, release=0.05, count=20, low=60),
    "pizz": lambda: Strings(ring=0.26, slope=24, pick=0.30, soft=1700.0, bodies=((290, 0.03, 0.12), (460, 0.025, 0.08)), finger=0.04, release=0.06, count=16, low=60),
    "bass": lambda: Strings(ring=0.95, slope=30, pick=0.21, soft=900.0, bodies=((92, 0.05, 0.08),), finger=0.035, release=0.07, count=14, tilt=0.8, late=0.035, low=36),
    "drums": Drums,
}
_players = {}


def player(name):
    if name not in _players:
        _players[name] = _BAND[name]()
    return _players[name]


# What the room and the microphone do to each of them before the mix.
TONES = {
    "epiano": lambda x: shelf(bell(highpass(x, 90, 1), 320, -1.5, 0.9), 3800, -2.0),
    "marimba": lambda x: shelf(highpass(x, 110, 1), 5000, -2.0),
    "vibes": lambda x: highpass(x, 140, 1),
    "kalimba": lambda x: shelf(highpass(x, 130, 1), 5000, -1.5),
    "bells": lambda x: shelf(highpass(x, 300, 1), 6000, -3.0),
    "guitar": lambda x: shelf(bell(bell(highpass(x, 80, 2), 205, 2.0, 1.4), 420, -2.0, 1.0), 4200, -2.5),
    "ukulele": lambda x: shelf(bell(highpass(x, 180, 2), 620, 1.5, 1.2), 5200, -2.0),
    "muted": lambda x: lowpass(highpass(x, 110, 2), 4200, 1),
    "pizz": lambda x: lowpass(highpass(x, 120, 2), 4500, 1),
    "bass": lambda x: lowpass(bell(warm(highpass(x, 32, 2), 1.4), 700, 2.0, 0.8), 2600, 2),
}
