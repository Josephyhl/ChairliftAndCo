"""The game's sounds: buttons, building, the course of a day. They are played by the band of the music and use only F, G, A, C and D, which belong to every piece.

The first notes of the title tune – C D F A – come back in the sounds that begin something. Times are in seconds."""
import numpy as np

from dsp import SR, db, fade, highpass, limit, loudest
from score import Piece

LEAD = 0.02  # Piece.render starts this late


class Sketch(Piece):
    """A sound as a tiny piece: one beat is one second."""

    def __init__(self, space="club", seed=1):
        super().__init__(60, seed=seed, space=space)
        self.by_name = {}

    def of(self, instrument, level=-20.0, pan=0.0, room=-16.0, **more):
        key = (instrument, level, pan, room)
        if key not in self.by_name:
            self.by_name[key] = self.part(instrument, level, pan, room=room, loose=0.0, **more)
        return self.by_name[key]


def run(part, names, start=0.0, step=0.06, lasts=0.5, strength=0.6, grow=0.0):
    """Notes one after another; each may be louder than the last."""
    for i, name in enumerate(names.split()):
        part.hit(start + i * step, name, lasts, min(1.0, strength + grow * i))


def hits(part, name, *when, strength=0.6):
    for at in when:
        part.events.append((at, 0.0, name, strength))


# ---- Buttons ----

def click(note):
    s = Sketch()
    s.of("marimba", -20, room=-20).hit(0, note, 0.10, 0.45)
    hits(s.of("drums", -31, room=-22), "rim", 0.0, strength=0.4)
    return s


def choose(note):
    s = Sketch()
    s.of("kalimba", -20, room=-18).hit(0, note, 0.16, 0.5)
    hits(s.of("drums", -33, room=-22), "rim", 0.0, strength=0.4)
    return s


def step(note):
    s = Sketch()
    s.of("pizz", -20, room=-22).hit(0, note, 0.07, 0.5)
    s.of("marimba", -25, room=-22).hit(0, note, 0.07, 0.4)
    return s


def pair(first, second, gap=0.075):
    s = Sketch()
    s.of("kalimba", -20, room=-17).hit(0, first, 0.12, 0.5)
    s.of("kalimba", -20, room=-17).hit(gap, second, 0.3, 0.58)
    hits(s.of("drums", -33, room=-22), "rim", 0.0, strength=0.4)
    return s


def opened():
    s = Sketch("lodge")
    run(s.of("kalimba", -20), "C5 F5 A5", 0.02, 0.055, 0.5, 0.45, 0.05)
    hits(s.of("drums", -29, room=-18), "whoosh", 0.0)
    return s


def closed():
    s = Sketch("lodge")
    run(s.of("kalimba", -20), "A5 F5 C5", 0.0, 0.05, 0.35, 0.5, -0.05)
    hits(s.of("drums", -32, room=-18), "swish", 0.0)
    return s


def denied():
    """No, but kindly: two dull notes."""
    s = Sketch()
    run(s.of("marimba", -20, room=-20), "A3 A3", 0, 0.12, 0.08, 0.55, -0.08)
    run(s.of("pizz", -22, room=-20), "A3 A3", 0, 0.12, 0.07, 0.5, -0.08)
    hits(s.of("drums", -29, room=-22), "conga", 0.0, 0.12, strength=0.4)
    return s


def pick():
    s = Sketch("lodge")
    s.of("vibes", -20, -0.1).hit(0, "C5", 0.4, 0.42)
    s.of("kalimba", -24, 0.1).hit(0.012, "G5", 0.4, 0.42)
    return s


def turned():
    s = Sketch()
    hits(s.of("drums", -22, room=-20), "rim", 0.0, 0.055, strength=0.5)
    s.of("marimba", -21, room=-20).hit(0.055, "D4", 0.1, 0.5)
    return s


def point():
    """A stake in the snow. The game raises it note by note while a trail grows."""
    s = Sketch("lodge")
    s.of("kalimba", -20).hit(0, "A4", 0.5, 0.55)
    hits(s.of("drums", -28, room=-20), "thud", 0.0, strength=0.4)
    return s


def undo():
    s = Sketch()
    run(s.of("kalimba", -20, room=-17), "D5 A4", 0, 0.07, 0.2, 0.5, -0.06)
    hits(s.of("drums", -30, room=-20), "swish", 0.0)
    return s


# ---- Time ----

def pause():
    s = Sketch("lodge")
    run(s.of("epiano", -20, wide=0.3), "A4 D4", 0, 0.11, 0.55, 0.5, -0.06)
    s.of("vibes", -26).hit(0.11, "D5", 0.5, 0.35)
    return s


def resume():
    s = Sketch("lodge")
    run(s.of("epiano", -20, wide=0.3), "D4 A4", 0, 0.10, 0.5, 0.46, 0.06)
    s.of("vibes", -25).hit(0.10, "A5", 0.5, 0.4)
    return s


def speed(number):
    s = Sketch("lodge")
    names = "F4 A4 C5 F5".split()[:number]
    run(s.of("kalimba", -20), " ".join(names), 0, 0.055, 0.35, 0.48, 0.05)
    hits(s.of("drums", -29, 0.2, room=-20), "shaker", *[i * 0.055 for i in range(number)], strength=0.55)
    return s


# ---- Building ----

def build_lift():
    """The wheel starts to turn, the towers stand one after another up the hill."""
    s = Sketch("valley")
    hits(s.of("drums", -25, room=-20), "rise", 0.0)
    hits(s.of("drums", -27, -0.2, room=-18), "thud", 0.0, 0.14, 0.28, 0.42, strength=0.5)
    run(s.of("marimba", -20, -0.15), "F4 A4 C5 D5 F5", 0, 0.14, 0.3, 0.52, 0.04)
    run(s.of("kalimba", -21, 0.15), "C5 F5 A5 C6", 0.14, 0.14, 0.6, 0.46, 0.05)
    s.of("bells", -26, 0.2, room=-10).hit(0.70, "F6", 1.0, 0.5)
    s.of("vibes", -23, 0.0, room=-12).strum(0.70, "F4 A4 C5 G5", 1.2, 0.46, 0.012)
    s.of("epiano", -23, -0.1, wide=0.4).strum(0.70, "F3 C4 A4", 1.1, 0.44, 0.012)
    return s


def build_trail():
    """Down the hill in two turns, and stop in a spray of snow."""
    s = Sketch("valley")
    hits(s.of("drums", -23, room=-16), "carve", 0.0)
    run(s.of("vibes", -21, 0.1, room=-13), "C6 A5 G5 F5", 0.02, 0.10, 0.5, 0.5)
    run(s.of("kalimba", -22, -0.15), "A5 G5 F5 D5 C5", 0.42, 0.09, 0.5, 0.46)
    s.of("epiano", -21, 0.0, wide=0.4).strum(0.90, "F3 C4 G4 A4", 1.1, 0.46, 0.012)
    s.of("kalimba", -20, 0.12, room=-13).strum(0.90, "F5 A5", 0.9, 0.55, 0.05)
    hits(s.of("drums", -27, room=-16), "puff", 0.88)
    return s


def build_building():
    """Three knocks of the mallet, and somebody lights the stove."""
    s = Sketch("lodge")
    hits(s.of("drums", -20, -0.12, room=-17), "hammer", 0.0, 0.17, 0.27, strength=0.62)
    run(s.of("marimba", -24, 0.0), "F3 F3 C4", 0, 0.17, 0.12, 0.5)
    hits(s.of("drums", -25, room=-20), "thud", 0.46, strength=0.6)
    s.of("epiano", -20, 0.0, wide=0.4).strum(0.46, "F3 C4 F4 A4", 1.1, 0.5, 0.014)
    s.of("ukulele", -23, 0.25).strum(0.46, "A4 C5 F5 A5", 0.8, 0.5, 0.018)
    run(s.of("kalimba", -22, 0.1), "C6 D6", 0.60, 0.11, 0.6, 0.46)
    return s


def upgrade():
    """The same house, one floor higher: up the five notes to a light in the window."""
    s = Sketch("valley")
    run(s.of("kalimba", -20, 0.0), "F4 G4 A4 C5 D5 F5", 0, 0.065, 0.4, 0.55, 0.03)
    run(s.of("bells", -25, 0.2, room=-10), "A5 C6 D6 F6", 0.26, 0.075, 0.9, 0.42, 0.05)
    s.of("epiano", -21, -0.1, wide=0.4).strum(0.40, "F3 C4 G4 A4 D5", 1.2, 0.5, 0.014)
    s.of("vibes", -23, 0.1, room=-12).strum(0.40, "C5 F5 A5", 1.2, 0.44, 0.012)
    hits(s.of("drums", -29, 0.15, room=-14), "sleigh", 0.40, 0.56, strength=0.6)
    return s


def equip():
    """New machines roll out of the garage."""
    s = Sketch("lodge")
    hits(s.of("drums", -26, room=-20), "rise", 0.0)
    run(s.of("pizz", -21, -0.15), "G4 C5 D5 G5", 0, 0.09, 0.12, 0.52, 0.03)
    run(s.of("marimba", -21, 0.1), "G3 C4 D4 G4", 0, 0.09, 0.2, 0.52, 0.03)
    hits(s.of("drums", -28, 0.2, room=-18), "sleigh", 0.0, 0.18, 0.36, strength=0.6)
    s.of("kalimba", -21, 0.0, room=-13).strum(0.40, "G5 C6", 0.7, 0.52, 0.04)
    return s


def money():
    """Two coins."""
    s = Sketch("lodge")
    run(s.of("bells", -20, 0.1), "A5 D6", 0, 0.08, 0.6, 0.5)
    run(s.of("kalimba", -22, -0.1), "A5 D6", 0, 0.08, 0.4, 0.5)
    hits(s.of("drums", -31, room=-18), "sleigh", 0.0, 0.08, strength=0.5)
    return s


def removed():
    """It comes down, and the snow settles."""
    s = Sketch("lodge")
    run(s.of("marimba", -20, -0.1), "A4 F4 D4", 0, 0.085, 0.2, 0.55, -0.03)
    run(s.of("pizz", -24, 0.15), "A4 F4 D4", 0, 0.085, 0.1, 0.5)
    hits(s.of("drums", -22, room=-18), "thud", 0.24, strength=0.6)
    hits(s.of("drums", -25, room=-14), "puff", 0.25)
    return s


# ---- The course of a day ----

def morning():
    """The first light: the tune's first notes, slowly, on a kalimba far away."""
    s = Sketch("valley")
    run(s.of("kalimba", -21, 0.1, room=-10), "C5 F5 G5 C6", 0.0, 0.24, 1.2, 0.44, 0.02)
    s.of("pad", -26, room=-12).hold(0.0, "F3 C4 G4 A4", 1.5, 0.6, attack=0.5, release=1.3)
    s.of("bells", -28, 0.3, room=-8).hit(0.97, "A6", 1.2, 0.36)
    s.of("epiano", -23, -0.1, wide=0.4).strum(0.72, "F3 C4 G4 A4", 1.4, 0.42, 0.05)
    return s


def day_open():
    """The lifts start: C D F A, and a strum."""
    s = Sketch("lodge")
    run(s.of("kalimba", -20, 0.12, room=-14), "C5 D5 F5", 0, 0.13, 0.4, 0.52, 0.03)
    s.of("kalimba", -20, 0.12, room=-14).hit(0.39, "A5", 1.0, 0.62)
    run(s.of("marimba", -23, -0.15), "F4 F4 A4", 0, 0.13, 0.2, 0.5)
    s.of("ukulele", -21, -0.2).strum(0.39, "A4 C5 F5 A5", 0.7, 0.54, 0.014)
    s.of("ukulele", -21, -0.2).strum(0.65, "A4 D5 F5 A5", 0.25, 0.42, 0.010, down=False)
    s.of("ukulele", -21, -0.2).strum(0.78, "A4 C5 F5 C6", 1.0, 0.56, 0.016)
    s.of("bass", -21).hit(0.0, "C3", 0.3, 0.5)
    s.of("bass", -21).hit(0.39, "F2", 1.2, 0.56)
    hits(s.of("drums", -25, 0.1, room=-16), "snap", 0.52, 0.78, strength=0.55)
    hits(s.of("drums", -28, 0.25, room=-14), "sleigh", 0.0, 0.13, 0.26, 0.39, 0.78, strength=0.55)
    s.of("bells", -26, 0.3, room=-10).hit(0.78, "C6", 1.2, 0.46)
    return s


def day_good():
    """The last chair has come down and there is money in the till."""
    s = Sketch("valley")
    run(s.of("vibes", -20, 0.1, room=-12), "A4 C5 F5", 0, 0.16, 0.6, 0.48, 0.03)
    s.of("vibes", -20, 0.1, room=-12).hit(0.48, "G5", 0.4, 0.55)
    s.of("vibes", -20, 0.1, room=-12).hit(0.80, "A5", 1.6, 0.56)
    s.of("epiano", -21, -0.1, wide=0.4).strum(0.0, "F3 C4 A4", 0.7, 0.42, 0.02)
    s.of("epiano", -21, -0.1, wide=0.4).strum(0.80, "F3 C4 G4 A4 D5", 1.7, 0.48, 0.03)
    s.of("bass", -22).hit(0.0, "C3", 0.6, 0.46)
    s.of("bass", -22).hit(0.80, "F2", 1.6, 0.52)
    run(s.of("bells", -26, 0.3, room=-9), "C6 F6", 0.96, 0.16, 1.2, 0.42)
    return s


def day_bad():
    """A day that cost more than it brought. Tomorrow is another one."""
    s = Sketch("valley")
    run(s.of("vibes", -20, 0.1, room=-12), "A4 G4 F4", 0, 0.19, 0.6, 0.46, -0.02)
    s.of("vibes", -20, 0.1, room=-12).hit(0.62, "D4", 1.6, 0.46)
    s.of("epiano", -21, -0.1, wide=0.4).strum(0.0, "D3 A3 F4", 0.6, 0.4, 0.02)
    s.of("epiano", -21, -0.1, wide=0.4).strum(0.62, "D3 A3 C4 F4", 1.7, 0.42, 0.04)
    s.of("bass", -23).hit(0.62, "D2", 1.6, 0.48)
    return s


def goal():
    """What the season was for."""
    s = Sketch("valley")
    run(s.of("kalimba", -20, 0.12, room=-13), "C5 D5 F5", 0, 0.12, 0.4, 0.54, 0.03)
    s.of("kalimba", -20, 0.12, room=-13).hit(0.36, "A5", 0.5, 0.62)
    run(s.of("kalimba", -20, 0.12, room=-13), "G5 A5", 0.72, 0.12, 0.3, 0.56)
    s.of("kalimba", -20, 0.12, room=-13).hit(0.96, "C6", 0.5, 0.64)
    s.of("kalimba", -20, 0.12, room=-13).hit(1.32, "D6", 0.3, 0.6)
    s.of("kalimba", -20, 0.12, room=-13).hit(1.56, "F6", 1.6, 0.62)
    for at, tones, long in ((0.36, "A4 C5 F5 A5", 0.5), (0.96, "A4 C5 F5 C6", 0.5), (1.32, "A4 D5 F5 A5", 0.2), (1.56, "A4 C5 F5 A5", 1.2)):
        s.of("ukulele", -21, -0.22).strum(at, tones, long, 0.56, 0.014)
    s.of("vibes", -23, 0.0, room=-11).strum(1.56, "F4 A4 C5 G5", 1.8, 0.5, 0.03)
    s.of("epiano", -22, -0.05, wide=0.4).strum(0.36, "F3 C4 G4", 1.1, 0.46, 0.02)
    s.of("epiano", -22, -0.05, wide=0.4).strum(1.56, "F3 C4 G4 A4 D5", 1.9, 0.5, 0.03)
    for at, note, long in ((0.36, "F2", 0.5), (0.96, "A2", 0.5), (1.32, "D3", 0.2), (1.56, "F2", 1.7)):
        s.of("bass", -21).hit(at, note, long, 0.56)
    hits(s.of("drums", -24, 0.1, room=-15), "snap", 0.60, 1.20, strength=0.6)
    hits(s.of("drums", -27, 0.25, room=-13), "sleigh", 0.36, 0.60, 0.96, 1.20, 1.56, 1.68, 1.80, strength=0.55)
    run(s.of("bells", -26, 0.3, room=-9), "A5 C6 F6 A6", 1.62, 0.09, 1.4, 0.44)
    return s


def bankrupt():
    """The lights go out in the office."""
    s = Sketch("valley")
    for at, note, long in ((0.0, "A4", 0.5), (0.5, "G4", 0.5), (1.0, "F4", 0.5), (1.6, "D4", 2.4)):
        s.of("vibes", -20, 0.08, room=-11).hit(at, note, long, 0.44)
    s.of("epiano", -20, -0.08, wide=0.5).strum(0.0, "D3 A3 C4 F4", 0.95, 0.42, 0.03)
    s.of("epiano", -20, -0.08, wide=0.5).strum(1.0, "C3 G3 C4 F4", 0.6, 0.38, 0.03)
    s.of("epiano", -20, -0.08, wide=0.5).strum(1.6, "D3 A3 C4 F4", 2.4, 0.4, 0.06)
    s.of("pad", -26, room=-10).hold(0.0, "D3 A3 C4 F4", 2.6, 0.6, attack=0.7, release=1.6)
    s.of("bass", -23).hit(0.0, "D2", 1.4, 0.44)
    s.of("bass", -23).hit(1.6, "D2", 2.2, 0.44)
    return s


def new_winter():
    """The first snow of another winter: sleigh bells and the tune."""
    s = Sketch("valley")
    hits(s.of("drums", -26, 0.2, room=-12), "sleigh", *[i * 0.2 for i in range(10)], strength=0.55)
    for at, note in ((0.0, "C5"), (0.2, "D5"), (0.4, "F5"), (0.8, "A5"), (1.2, "G5"), (1.4, "F5"), (1.6, "A5")):
        s.of("kalimba", -20, 0.1, room=-12).hit(at, note, 0.9, 0.54)
        s.of("bells", -26, 0.3, room=-9).hit(at, note.replace("5", "6"), 0.9, 0.42)
    s.of("epiano", -22, -0.1, wide=0.4).strum(0.4, "F3 C4 A4", 1.1, 0.44, 0.02)
    s.of("epiano", -22, -0.1, wide=0.4).strum(1.6, "F3 C4 G4 A4 D5", 1.9, 0.48, 0.05)
    s.of("bass", -22).hit(0.4, "F2", 1.0, 0.5)
    s.of("bass", -22).hit(1.6, "F2", 1.7, 0.5)
    return s


# ---- News ----

def alert():
    """Knock, knock: somebody should look at this."""
    s = Sketch("lodge")
    run(s.of("marimba", -20, 0.0), "D5 D5", 0, 0.12, 0.15, 0.6)
    s.of("marimba", -20, 0.0).hit(0.26, "G5", 0.4, 0.6)
    run(s.of("vibes", -22, 0.1), "D4 D4", 0, 0.12, 0.2, 0.5)
    s.of("vibes", -22, 0.1).hit(0.26, "G4", 0.7, 0.5)
    return s


def good():
    s = Sketch("lodge")
    run(s.of("kalimba", -20), "A5 C6", 0, 0.085, 0.5, 0.5, 0.05)
    s.of("vibes", -25, 0.1).strum(0.085, "F4 C5", 0.6, 0.4, 0.01)
    return s


def info():
    s = Sketch("lodge")
    s.of("vibes", -20).hit(0, "C5", 0.5, 0.4)
    s.of("marimba", -25).hit(0, "C4", 0.2, 0.4)
    return s


def bad():
    s = Sketch("lodge")
    run(s.of("marimba", -20), "C4 G3", 0, 0.11, 0.2, 0.52)
    run(s.of("epiano", -23, wide=0.3), "C4 G3", 0, 0.11, 0.4, 0.42)
    return s


def saved():
    s = Sketch("lodge")
    s.of("kalimba", -20, -0.1).hit(0, "F5", 0.4, 0.5)
    s.of("bells", -23, 0.15).hit(0.11, "C6", 0.7, 0.45)
    s.of("vibes", -24).hit(0.11, "A4", 0.6, 0.4)
    hits(s.of("drums", -28, room=-18), "puff", 0.0, strength=0.6)
    return s


def question():
    s = Sketch("lodge")
    run(s.of("vibes", -20), "A4 D5", 0, 0.13, 0.6, 0.46, 0.04)
    run(s.of("kalimba", -24, 0.1), "A4 D5", 0, 0.13, 0.5, 0.42)
    return s


def start():
    """Off to the mountain: the tune's first notes behind a curtain that closes."""
    s = Sketch("valley")
    run(s.of("kalimba", -20, 0.1, room=-12), "C5 D5 F5 A5 C6", 0.02, 0.095, 1.0, 0.5, 0.03)
    run(s.of("bells", -26, 0.3, room=-9), "A5 C6 F6", 0.30, 0.095, 1.2, 0.42)
    s.of("epiano", -21, -0.1, wide=0.4).strum(0.40, "F3 C4 G4 A4 D5", 1.6, 0.46, 0.03)
    s.of("bass", -23).hit(0.40, "F2", 1.5, 0.5)
    hits(s.of("drums", -28, room=-14), "whoosh", 0.0)
    return s


# File name: how it is made, and how loud its loudest moment is (LUFS). Several takes of one sound end in a number.
ALL = {
    "Click1": (lambda: click("A4"), -28.0), "Click2": (lambda: click("C5"), -28.0), "Click3": (lambda: click("G4"), -28.0),
    "Choose1": (lambda: choose("F5"), -26.5), "Choose2": (lambda: choose("G5"), -26.5), "Choose3": (lambda: choose("A5"), -26.5),
    "StepUp": (lambda: step("D5"), -28.0), "StepDown": (lambda: step("A4"), -28.0),
    "SwitchOn": (lambda: pair("C5", "F5"), -25.0), "SwitchOff": (lambda: pair("F5", "C5"), -25.0),
    "Open": (opened, -25.0), "Close": (closed, -26.0), "Denied": (denied, -24.0),
    "Pick": (pick, -26.0), "Turn": (turned, -26.0), "Point": (point, -24.0), "Undo": (undo, -25.0),
    "Pause": (pause, -23.0), "Resume": (resume, -23.0), "Speed1": (lambda: speed(1), -25.0), "Speed2": (lambda: speed(2), -24.5), "Speed3": (lambda: speed(3), -24.0), "Speed4": (lambda: speed(4), -23.5),
    "BuildLift": (build_lift, -18.5), "BuildTrail": (build_trail, -18.5), "BuildBuilding": (build_building, -18.5), "Upgrade": (upgrade, -18.5), "Equip": (equip, -19.5), "Money": (money, -21.5), "Remove": (removed, -20.0),
    "Morning": (morning, -20.0), "DayOpen": (day_open, -18.0), "DayGood": (day_good, -19.0), "DayBad": (day_bad, -20.0), "Goal": (goal, -17.0), "Bankrupt": (bankrupt, -19.0), "NewWinter": (new_winter, -18.0),
    "Alert": (alert, -21.0), "Good": (good, -22.5), "Info": (info, -24.0), "Bad": (bad, -22.0), "Save": (saved, -22.0), "Question": (question, -22.5), "Start": (start, -18.5),
}


def finish(sketch, level):
    """Starts at once, ends when it can no longer be heard, and is as loud as it should be."""
    x = highpass(sketch.render(tail=3.0), 70, 2)[int(SR * (LEAD - 0.002)):]
    x = limit(x * db(level - loudest(x)), -3.0)
    heard = np.flatnonzero(np.abs(x).max(axis=1) > db(level - 40.0))
    x = x[:min(len(x), heard[-1] + int(SR * 0.05))]
    return fade(x, 0.001, min(0.12, 0.3 * len(x) / SR))
