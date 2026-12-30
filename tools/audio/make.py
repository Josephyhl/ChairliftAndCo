#!/usr/bin/env python3
"""Makes the game's music and sounds.

    tools/audio/make.py                  all of them, into Assets/_Project/Audio
    tools/audio/make.py Bluebird Click1  only these
    tools/audio/make.py --check          reads the finished files and measures them

Needs Python 3 with numpy and scipy, and libsndfile for writing the files. The same source gives the same sound every time."""
import os
import shutil
import sys
import tempfile
import time

# Several files are made at once, so each keeps to one core.
for name in ("OMP_NUM_THREADS", "OPENBLAS_NUM_THREADS", "VECLIB_MAXIMUM_THREADS"):
    os.environ.setdefault(name, "1")

from multiprocessing import Pool

import numpy as np

import effects
import pieces
from dsp import SR, loudest, loudness, read, true_peak, write
from score import master

HOME = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Project", "Audio")
FIVE = {5, 7, 9, 0, 2}  # F G A C D


def path(name):
    """Music lies in the folder of the mood it plays in."""
    return os.path.normpath(os.path.join(HOME, *(("Music", pieces.ALL[name][1]) if name in pieces.ALL else ("Effects",)), name + ".ogg"))


def make(name):
    began = time.time()
    if name in pieces.ALL:
        compose, _, level = pieces.ALL[name]
        sound = master(compose().render(), level)
    else:
        compose, level = effects.ALL[name]
        sound = effects.finish(compose(), level)
    os.makedirs(os.path.dirname(path(name)), exist_ok=True)
    with tempfile.TemporaryDirectory() as folder:
        new = os.path.join(folder, name + ".ogg")
        write(new, sound, 0.4 if name in pieces.ALL else 0.5)
        # Every OGG file carries a number drawn by chance. One that would sound the same is left alone, or git would see it as changed.
        same = os.path.exists(path(name)) and np.array_equal(read(new), read(path(name)))
        if not same:
            shutil.copyfile(new, path(name))
    return "%-14s %6.1f s long, made in %.0f s%s" % (name, len(sound) / SR, time.time() - began, ", as it was" if same else "")


def measure(name):
    """What is wrong with a finished file, and its numbers."""
    if not os.path.exists(path(name)):
        return name, ["missing"], ""
    sound, wrong = read(path(name)), []
    music = name in pieces.ALL
    wanted = pieces.ALL[name][2] if music else effects.ALL[name][1]
    level, peak, long = (loudness if music else loudest)(sound), true_peak(sound), len(sound) / SR
    if abs(level - wanted) > 0.7:
        wrong.append("%.1f LUFS instead of %.1f" % (level, wanted))
    if peak > -1.0:
        wrong.append("a peak of %.1f dB" % peak)
    if music and not 100 < long < 200:
        wrong.append("%.0f s long" % long)
    if not music and long > 6.5:
        wrong.append("%.1f s long" % long)
    if abs(sound[-1]).max() > 0.002:
        wrong.append("cut off at the end")
    if abs(sound.mean(axis=0)).max() > 0.002:
        wrong.append("not around zero")
    if not music:
        first = next(i for i, x in enumerate(abs(sound).max(axis=1)) if x > 0.001) / SR
        if first > 0.03:
            wrong.append("starts only after %.0f ms" % (first * 1000))
        strange = sorted({m for part in effects.ALL[name][0]().parts for _, _, m, _ in part.events if not isinstance(m, str) and m % 12 not in FIVE})
        if strange:
            wrong.append("notes outside the five: %s" % strange)
    return name, wrong, "%6.1f s  %6.1f LUFS  peak %5.1f dB  %5.0f kB" % (long, level, peak, os.path.getsize(path(name)) / 1000)


def main(words):
    check = "--check" in words
    names = [w for w in words if not w.startswith("-")] or list(pieces.ALL) + list(effects.ALL)
    unknown = [n for n in names if n not in pieces.ALL and n not in effects.ALL]
    if unknown:
        sys.exit("unknown: %s" % ", ".join(unknown))
    bad = 0
    with Pool(min(len(names), max(1, (os.cpu_count() or 2) // 2))) as pool:
        if not check:
            for line in pool.imap_unordered(make, names, 1):
                print(line, flush=True)
        for name, wrong, numbers in pool.map(measure, names, 1):
            bad += bool(wrong)
            print("%-14s %s%s" % (name, numbers, "   WRONG: " + "; ".join(wrong) if wrong else ""))
    total = sum(os.path.getsize(path(n)) for n in names if os.path.exists(path(n)))
    print("%d sounds, %.1f MB, %s" % (len(names), total / 1e6, "all as they should be" if not bad else "%d wrong" % bad))
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
