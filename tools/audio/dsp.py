"""Signals for the game's music and sounds: filters, rooms, loudness and files. Everything is made here from sines and noise; no recording is used."""
import ctypes
import ctypes.util
import os
import sys

import numpy as np
from scipy import ndimage, signal

SR = 44100

NAMES = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def midi(name):
    """"A4" is 69, "Bb3" is 58, "F#5" is 78."""
    step, rest = NAMES[name[0]], name[1:]
    while rest[0] in "b#":
        step += 1 if rest[0] == "#" else -1
        rest = rest[1:]
    return step + 12 * (int(rest) + 1)


def hz(m):
    return 440.0 * 2.0 ** ((m - 69.0) / 12.0)


def db(x):
    return 10.0 ** (x / 20.0)


def times(n):
    return np.arange(n) / SR


def stereo(x):
    return x if x.ndim == 2 else np.repeat(x[:, None], 2, axis=1)


# ---- Filters ----

def _butter(x, freq, kind, order):
    sos = signal.butter(order, np.clip(np.atleast_1d(freq), 10.0, 0.49 * SR) if kind == "bandpass" else min(freq, 0.49 * SR), kind, fs=SR, output="sos")
    return signal.sosfilt(sos, x, axis=0)


def lowpass(x, freq, order=2):
    return _butter(x, freq, "lowpass", order)


def highpass(x, freq, order=2):
    return _butter(x, freq, "highpass", order)


def bandpass(x, low, high, order=2):
    return _butter(x, (low, high), "bandpass", order)


def bell(x, freq, gain, q=1.0):
    """Raises or lowers the surroundings of a frequency by so many decibels."""
    a, w = 10.0 ** (gain / 40.0), 2.0 * np.pi * freq / SR
    alpha, c = np.sin(w) / (2.0 * q), np.cos(w)
    b0, b1, b2, a0, a1, a2 = 1 + alpha * a, -2 * c, 1 - alpha * a, 1 + alpha / a, -2 * c, 1 - alpha / a
    return signal.lfilter([b0 / a0, b1 / a0, b2 / a0], [1.0, a1 / a0, a2 / a0], x, axis=0)


def shelf(x, freq, gain, high=True, q=0.7071):
    """Raises or lowers everything above (or below) a frequency by so many decibels."""
    a, w = 10.0 ** (gain / 40.0), 2.0 * np.pi * freq / SR
    alpha, c, r = np.sin(w) / (2.0 * q), np.cos(w), 2.0 * np.sqrt(a)
    s = 1.0 if high else -1.0
    b0, b1, b2 = a * ((a + 1) + s * (a - 1) * c + r * alpha), -2 * s * a * ((a - 1) + s * (a + 1) * c), a * ((a + 1) + s * (a - 1) * c - r * alpha)
    a0, a1, a2 = (a + 1) - s * (a - 1) * c + r * alpha, 2 * s * ((a - 1) - s * (a + 1) * c), (a + 1) - s * (a - 1) * c - r * alpha
    return signal.lfilter([b0 / a0, b1 / a0, b2 / a0], [1.0, a1 / a0, a2 / a0], x, axis=0)


# ---- Rooms, echoes, movement ----

def room(seconds, bright=0.6, predelay=0.012, seed=1):
    """How a clap sounds in a room: a few early reflections, then noise that dies away, the high tones first."""
    rng = np.random.default_rng(seed)
    n = int(SR * (seconds * 1.15 + predelay))
    t = times(n)[:, None]
    out = np.zeros((n, 2))
    for low, high, share, level in ((90, 300, 1.0, 0.8), (300, 1200, 1.0, 1.0), (1200, 3500, 0.55 + 0.4 * bright, 0.9), (3500, 9000, 0.25 + 0.4 * bright, 0.35 + 0.5 * bright)):
        out += level * bandpass(rng.standard_normal((n, 2)), low, high) * np.exp(-6.91 * t / (seconds * share))
    out *= 1.0 - np.exp(-t / 0.012)
    for _ in range(9):
        at, pan = int(SR * rng.uniform(0.007, 0.06)), rng.uniform(-0.8, 0.8)
        out[at] += np.array([1.0 - pan, 1.0 + pan]) * rng.choice([-1.0, 1.0]) * 14.0 * np.exp(-at / SR / 0.05)
    out = lowpass(out, 3500 + 7000 * bright, 1)
    out = np.vstack([np.zeros((int(SR * predelay), 2)), out])[:n]
    return out / np.sqrt(np.sum(out ** 2) / 2.0)


def convolve(x, ir):
    x = stereo(x)
    return np.stack([signal.oaconvolve(x[:, c], ir[:, c]) for c in (0, 1)], axis=1)


def echo(x, seconds, feedback=0.35, damp=3200.0, times_heard=6):
    """An echo that jumps from side to side and gets duller each time."""
    x = stereo(x)
    step = int(SR * seconds)
    out = np.zeros((len(x) + step * times_heard, 2))
    again, gain = lowpass(x.mean(axis=1), damp, 1), 1.0
    for i in range(1, times_heard + 1):
        side = np.array([0.95, 0.35]) if i % 2 else np.array([0.35, 0.95])
        out[i * step:i * step + len(x)] += gain * again[:, None] * side
        again, gain = lowpass(again, damp, 1), gain * feedback
    return out


def wander(x, base=0.012, depth=0.0016, rate=0.6, spread=0.25):
    """Chorus: a second and third voice whose pitch strays a little, one on each side."""
    x = stereo(x)
    at = np.arange(len(x))
    out = np.empty_like(x)
    for c in (0, 1):
        where = np.maximum(at - SR * (base + depth * np.sin(2.0 * np.pi * (rate * at / SR + spread * c))), 0.0)
        before = where.astype(np.int64)
        share = where - before
        out[:, c] = (1.0 - share) * x[before, c] + share * x[np.minimum(before + 1, len(x) - 1), c]
    return out


def tremolo(x, rate=4.6, depth=0.2):
    """Swings between the sides, as the speakers of an electric piano do."""
    x = stereo(x)
    s = depth * np.sin(2.0 * np.pi * rate * times(len(x)))
    return x * np.stack([1.0 + s, 1.0 - s], axis=1)


def warm(x, drive=1.0):
    """Rounds off peaks as tape does; quiet passages stay as they are."""
    return np.tanh(drive * x) / drive


# ---- Loudness ----

def _weighted(x):
    """What the ear makes of it, by ITU-R BS.1770: more of the high tones, less of the lowest."""
    def biquad(kind, gain, q, fc):
        k = np.tan(np.pi * fc / SR)
        if kind == "shelf":
            vh = 10.0 ** (gain / 20.0)
            vb = vh ** 0.4996667741545416
            a0 = 1.0 + k / q + k * k
            return [(vh + vb * k / q + k * k) / a0, 2.0 * (k * k - vh) / a0, (vh - vb * k / q + k * k) / a0], [1.0, 2.0 * (k * k - 1.0) / a0, (1.0 - k / q + k * k) / a0]
        a0 = 1.0 + k / q + k * k
        return [1.0, -2.0, 1.0], [1.0, 2.0 * (k * k - 1.0) / a0, (1.0 - k / q + k * k) / a0]

    for args in (("shelf", 3.999843853973347, 0.7071752369554196, 1681.974450955533), ("pass", 0.0, 0.5003270373238773, 38.13547087602444)):
        b, a = biquad(*args)
        x = signal.lfilter(b, a, x, axis=0)
    return x


def _blocks(x, size, hop):
    """The power of each stretch of so many samples, both sides together; one channel stands for two equal ones."""
    y = _weighted(x)
    power = 2.0 * y ** 2 if y.ndim == 1 else (y ** 2).sum(axis=1)
    power = np.concatenate([[0.0], np.cumsum(power)])
    if len(power) <= size:
        power = np.concatenate([power, np.full(size + 1 - len(power), power[-1])])
    starts = np.arange(0, len(power) - size, hop)
    return (power[starts + size] - power[starts]) / size


def loudness(x, block=0.4):
    """LUFS over all of it, silence left out."""
    size = int(SR * block)
    blocks = _blocks(x, size, size // 4)
    level = -0.691 + 10.0 * np.log10(np.maximum(blocks, 1e-14))
    heard = blocks[level > -70.0]
    if len(heard) == 0:
        return -99.0
    gate = -0.691 + 10.0 * np.log10(heard.mean()) - 10.0
    heard = blocks[(level > -70.0) & (level > gate)]
    return -0.691 + 10.0 * np.log10(heard.mean())


def loudest(x, block=0.4):
    """The loudest moment, LUFS."""
    return -0.691 + 10.0 * np.log10(max(1e-14, _blocks(x, int(SR * block), 441).max()))


def true_peak(x):
    """The highest point between the samples too, in decibels."""
    return 20.0 * np.log10(max(1e-9, np.abs(signal.resample_poly(stereo(x), 4, 1, axis=0)).max()))


def even(x, ratio=1.6, below=-24.0, seconds=0.18):
    """A slow hand on the fader: what is louder than so many decibels rises less."""
    x = stereo(x)
    power = np.maximum(_weighted(x).__pow__(2).sum(axis=1), 1e-12)
    k = np.exp(-1.0 / (SR * seconds))
    level = 10.0 * np.log10(np.maximum(signal.filtfilt([1.0 - k], [1.0, -k], power), 1e-12))
    return x * db(-np.maximum(level - below, 0.0) * (1.0 - 1.0 / ratio))[:, None]


def limit(x, ceiling=-1.5, ahead=0.004):
    """Lowers the few peaks that would be too high, softly and in time."""
    x = stereo(x)
    top = db(ceiling)
    if np.abs(x).max() < 0.7 * top:  # nor can anything be too high between the samples
        return x
    fine = np.abs(signal.resample_poly(x, 4, 1, axis=0)).max(axis=1)
    peaks = fine[:len(fine) // 4 * 4].reshape(-1, 4).max(axis=1)[:len(x)]
    need = np.minimum(1.0, top / np.maximum(peaks, 1e-9))
    size = int(SR * ahead) | 1
    gain = ndimage.minimum_filter1d(need, 2 * size + 1)
    return x * ndimage.uniform_filter1d(gain, size)[:, None]


def fade(x, start=0.0, end=0.0):
    x = x.copy()
    a, b = int(SR * start), int(SR * end)
    if a > 0:
        ramp = 0.5 - 0.5 * np.cos(np.pi * np.arange(a) / a)
        x[:a] *= ramp[:, None] if x.ndim == 2 else ramp
    if b > 0:
        ramp = 0.5 + 0.5 * np.cos(np.pi * np.arange(b) / b)
        x[-b:] *= ramp[:, None] if x.ndim == 2 else ramp
    return x


# ---- Files ----

class _Info(ctypes.Structure):
    _fields_ = [("frames", ctypes.c_int64), ("samplerate", ctypes.c_int), ("channels", ctypes.c_int), ("format", ctypes.c_int), ("sections", ctypes.c_int), ("seekable", ctypes.c_int)]


def _library():
    for name in (os.path.join(sys.prefix, "lib", "libsndfile.dylib"), os.path.join(sys.prefix, "lib", "libsndfile.so"), "/opt/homebrew/lib/libsndfile.dylib", ctypes.util.find_library("sndfile")):
        if name and (os.path.exists(name) or not os.path.isabs(name)):
            try:
                return ctypes.CDLL(name)
            except OSError:
                pass
    sys.exit("libsndfile is needed to write the files: conda install libsndfile, or brew install libsndfile")


def write(path, x, quality=0.6):
    """Writes .ogg (Vorbis, quality 0–1) or .wav (16 bit, with a little noise instead of steps)."""
    lib = _library()
    lib.sf_open.restype = ctypes.c_void_p
    lib.sf_open.argtypes = [ctypes.c_char_p, ctypes.c_int, ctypes.POINTER(_Info)]
    lib.sf_command.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_void_p, ctypes.c_int]
    lib.sf_writef_float.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_int64]
    lib.sf_writef_float.restype = ctypes.c_int64
    lib.sf_close.argtypes = [ctypes.c_void_p]
    ogg = path.endswith(".ogg")
    channels = 1 if x.ndim == 1 else 2
    info = _Info(0, SR, channels, 0x200000 | 0x0060 if ogg else 0x010000 | 0x0002, 0, 0)
    file = lib.sf_open(path.encode(), 0x20, ctypes.byref(info))
    if not file:
        sys.exit("cannot write " + path)
    if ogg:
        q = ctypes.c_double(quality)
        lib.sf_command(file, 0x1300, ctypes.byref(q), 8)
    else:
        rng = np.random.default_rng(1)
        x = x + (rng.random(x.shape) - rng.random(x.shape)) / 32768.0
    data = np.ascontiguousarray(np.clip(x, -1.0, 1.0), dtype=np.float32)
    for start in range(0, len(data), 4096):  # the encoder cannot take all of it at once
        part = data[start:start + 4096]
        lib.sf_writef_float(file, part.ctypes.data_as(ctypes.c_void_p), len(part))
    lib.sf_close(file)


def read(path):
    lib = _library()
    lib.sf_open.restype = ctypes.c_void_p
    lib.sf_open.argtypes = [ctypes.c_char_p, ctypes.c_int, ctypes.POINTER(_Info)]
    lib.sf_readf_float.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_int64]
    lib.sf_readf_float.restype = ctypes.c_int64
    lib.sf_close.argtypes = [ctypes.c_void_p]
    info = _Info()
    file = lib.sf_open(path.encode(), 0x10, ctypes.byref(info))
    if not file:
        sys.exit("cannot read " + path)
    data = np.zeros((info.frames, info.channels), dtype=np.float32)
    got = lib.sf_readf_float(file, data.ctypes.data_as(ctypes.c_void_p), info.frames)
    lib.sf_close(file)
    return data[:got].astype(np.float64)
