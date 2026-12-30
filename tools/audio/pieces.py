"""The game's music, written for it: nine quiet pieces. F, G, A, C and D belong to the key of every one of them, and the effects use only those five notes, so an effect is never wrong in the music.

Each function returns a Piece; ALL says where in the game it plays."""
from dsp import highpass, lowpass, shelf
from score import Piece, chord

# Chords without their lowest note, which the bass plays. Open, and without two neighbours that rub.
SHAPES = {
    "Fmaj9": "A3 C4 E4 G4", "Dm9": "F3 C4 E4 A4", "Bbmaj9": "A3 C4 D4 F4", "C9sus": "Bb3 D4 F4 G4", "Gm9": "Bb3 D4 F4 A4", "C13": "Bb3 D4 E4 A4", "C/Bb": "C4 D4 E4 G4",
    "Am7": "G3 C4 E4 A4", "Am11": "G3 C4 D4 E4", "Cm9": "Eb3 Bb3 D4 G4", "F9sus": "Bb3 C4 Eb4 G4", "F13": "Eb3 A3 D4 G4", "Ebmaj9": "G3 Bb3 D4 F4", "Bb6": "G3 Bb3 D4 F4",
    "Dm7": "A3 C4 D4 F4", "Gm7": "Bb3 D4 F4 G4", "Bbadd9": "F3 C4 D4", "C": "G3 C4 E4", "F": "A3 C4 F4", "G": "G3 B3 D4", "Em7": "G3 B3 D4 E4", "Fmaj7": "F3 A3 C4 E4", "G7sus": "G3 C4 D4 F4", "C7sus": "Bb3 C4 D4 F4",
}
# The bass: the lowest note of a chord and the one it goes to in between.
ROOTS = {"F": ("F2", "C2"), "D": ("D2", "A1"), "Bb": ("Bb1", "F2"), "C": ("C2", "G2"), "G": ("G2", "D2"), "A": ("A1", "E2"), "Eb": ("Eb2", "Bb1"), "E": ("E2", "B1")}


def root(name):
    return ROOTS[name[:2] if name[1:2] == "b" else name[:1]]


def plan(at, text, bar=4.0):
    """The chords of a passage: "Fmaj9 | Gm9 C9sus | …"; those of one bar share it. Returns [(beat, beats, name)]."""
    out = []
    for one in text.split("|"):
        names = one.split()
        out += [(at + i * bar / len(names), bar / len(names), name) for i, name in enumerate(names)]
        at += bar
    return out


def cushion(pad, chords, strength=0.5, **how):
    for at, beats, name in chords:
        pad.hold(at, SHAPES[name], beats, strength, **{"attack": 0.9, "release": 1.5, **how})


def dull(freq):
    return lambda x: lowpass(x, freq, 1)


def mellow(gain):
    return lambda x: shelf(x, 3000, gain)


def first_chair():
    """The first chair of the morning: a kalimba tune over a warm electric piano."""
    p = Piece(72, swing=0.54, seed=11, space="valley")
    thumb = p.part("kalimba", -22.5, 0.14, room=-12, echo=-16, tune=True)
    keys = p.part("epiano", -22.0, -0.12, room=-14, sway=0.16, wide=0.3)
    air = p.part("pad", -28.0, room=-10)
    bass = p.part("bass", -20.5, room=None)
    vibes = p.part("vibes", -28.0, -0.3, room=-10, echo=-15, tune=True)
    flute = p.part("flute", -24.0, 0.08, room=-8, echo=-18, tune=True, tone=mellow(-5.0))
    guitar = p.part("guitar", -26.0, 0.38, room=-13)
    bells = p.part("bells", -31.0, 0.4, room=-7, echo=-14, tune=True)
    drums = p.part("drums", -28.0, room=-14, tone=dull(7000))

    def comp(chords, strength=0.5, again=True):
        for at, beats, name in chords:
            twice = again and beats > 3
            keys.strum(at, SHAPES[name], 2.45 if twice else beats * 0.97, strength, 0.022)
            if twice:
                keys.strum(at + 2.5, chord(SHAPES[name])[1:], 1.4, strength * 0.62, 0.012)

    def low(chords, strength=0.55, busy=True):
        for i, (at, beats, name) in enumerate(chords):
            one, other = root(name)
            bass.hit(at, one, min(beats * 0.92, 1.4), strength)
            if beats > 3:
                bass.hit(at + 2.0, other, 1.4, strength * 0.8)
                if busy:
                    bass.hit(at + 1.5, one, 0.45, strength * 0.62)
                if busy and i % 2:
                    bass.hit(at + 3.5, one, 0.45, strength * 0.6)

    waves = {"Fmaj9": "F4:.5 C5 G4 A4 E5 C5 G4 C5", "Bbmaj9": "F4:.5 C5 A4 D5 F5 D5 A4 C5", "C9sus": "G4:.5 D5 F4 G4 D5 C5 G4 D5"}
    tune = "r:1 C5:.5 D5 F5:1 A5 | G5:1.5 F5:.5 D5:2 | r:1 D5:.5 F5 A5:1 G5 | G5:1 F5:.5 D5 C5:2 | r:1 C5:.5 D5 F5:1 A5 | C6:1.5 A5:.5 F5:1 G5 | A5:1 G5:.5 F5 D5:1 F5 | G5:3 r:1"
    again = "r:1 C5:.5 D5 F5:1 A5:.5 G5 | A5:1.5 F5:.5 D5:1 C5 | r:.5 D5 F5 A5 C6:1 A5 | G5:1 A5:.5 G5 F5:1 D5 | r:1 C5:.5 D5 F5:1 A5 | C6:1.5 D6:.5 C6:1 A5 | G5:1 A5:.5 G5 F5:1 D5 | F5:3 r:1"
    song = "D5:1 F5 A5:1.5 G5:.5 | G5:1.5 E5:.5 C5:2 | Bb4:1 D5 F5:1.5 D5:.5 | C5:1 A4 G4:.5 A4:1.5 | D5:1 F5 A5:1.5 C6:.5 | C6:1 G5:.5 E5 G5:2 | F5:1.5 G5:.5 A5:1 F5 | G5:3 r:1"
    verse = "Fmaj9 | Dm9 | Bbmaj9 | C9sus | Fmaj9 | Dm9 | Gm9 C9sus | Fmaj9"

    # Before the sun
    chords = plan(0, "Fmaj9 | Bbmaj9 | Fmaj9 | C9sus")
    cushion(air, chords, 0.55)
    comp(chords[2:], 0.34, False)
    for at, _, name in chords:
        thumb.play(at, waves[name], 0.36)

    chords = plan(16, "Fmaj9 | Dm9 | Bbmaj9 | C9sus | Fmaj9 | Dm9 | Gm9 | C9sus")
    thumb.play(16, tune, 0.62)
    comp(chords)
    cushion(air, chords, 0.4)
    low(chords, 0.5, busy=False)

    chords = plan(48, verse)
    thumb.play(48, again, 0.64)
    vibes.play(48, "r:4 | r:3 A4:.5 C5 | D5:2 r:2 | r:3 F4:.5 G4 | A4:2 r:2 | r:3 E5:.5 F5 | D5:2 Bb4 | A4:3 r:1", 0.45)
    comp(chords)
    cushion(air, chords, 0.42)
    low(chords)

    chords = plan(80, "Bbmaj9 | Am7 | Gm9 | Fmaj9 | Bbmaj9 | Am7 | Gm9 | C9sus")
    flute.play(80, song, 0.62)
    for at, _, name in chords:  # broken chords on the guitar
        tones = chord(SHAPES[name])
        for i, k in enumerate((0, 1, 2, 3, 2, 1, 2, 3)):
            guitar.hit(at + i * 0.5, tones[k], 1.6, 0.5 if i % 4 == 0 else 0.36)
    comp(chords, 0.42, False)
    cushion(air, chords, 0.5)
    low(chords)

    chords = plan(112, verse)
    thumb.play(112, again, 0.66)
    bells.play(112, "r:4 | r:2 A5:.5 C6 D6:1 | r:4 | r:2 G5:.5 A5 C6:1 | r:4 | r:2 F6:1 C6 | r:4 | r:1 C6:.5 A5 G5:1 C6", 0.5)
    flute.play(112, "A4:4 | A4:3 C5:1 | D5:4 | D5:2 C5 | A4:4 | F5:3 E5:1 | D5:2 C5 | A4:3 r:1", 0.3)
    comp(chords, 0.52)
    cushion(air, chords, 0.5)
    low(chords)

    chords = plan(144, "Bbmaj9 | C9sus | Fmaj9")
    for at, _, name in chords:
        thumb.play(at, waves[name], 0.42)
    comp(chords, 0.4, False)
    cushion(air, chords, 0.5)
    low(chords[:2], 0.45, busy=False)
    bass.hit(152, "F2", 5, 0.45)
    keys.strum(156, "F3 C4 E4 G4 C5", 4, 0.4, 0.09)
    bells.hit(157.5, "G5", 2, 0.4)
    bells.hit(158, "C6", 2, 0.42)

    for bar in range(12, 36):  # brushes from the second verse on
        drums.beats(bar * 4, "K....k..", 0.5, 0.5)
        drums.beats(bar * 4, "w.T.w.T.", 0.5, 0.5)
        drums.beats(bar * 4, "aaaaaaaa" if bar % 4 != 3 else "aaaaaaAa", 0.5, 0.5)
    return p


def corduroy():
    """Fresh corduroy: a small jazz trio before the lifts start."""
    p = Piece(86, swing=0.63, seed=22, space="lodge")
    vibes = p.part("vibes", -23.0, 0.18, room=-12, echo=-20, tune=True, sway=0.12)
    reed = p.part("clarinet", -23.0, -0.05, room=-10, tune=True, tone=mellow(-4.0))
    keys = p.part("epiano", -22.5, -0.22, room=-14, sway=0.18, wide=0.25)
    bass = p.part("bass", -19.0, room=-24)
    drums = p.part("drums", -26.0, 0.1, room=-13, tone=dull(8000))

    def comp(chords, strength=0.46, kind=0):
        for i, (at, beats, name) in enumerate(chords):
            if (i + kind) % 2 == 0:
                keys.strum(at, SHAPES[name], 1.3, strength, 0.01)
                keys.strum(at + 2.5, SHAPES[name], 1.2, strength * 0.8, 0.01)
            else:
                keys.strum(at + 0.5, SHAPES[name], 1.9, strength * 0.9, 0.01)
                keys.strum(at + 3.5, SHAPES[name], 0.45, strength * 0.7, 0.01)

    def two(chords, strength=0.6):
        for at, _, name in chords:
            one, other = root(name)
            bass.hit(at, one, 1.8, strength)
            bass.hit(at + 2, other, 1.4, strength * 0.85)
            bass.hit(at + 3.5, other, 0.4, strength * 0.5)

    def brushes(start, bars, ride=False):
        for bar in range(bars):
            at = start + bar * 4
            drums.beats(at, "w.T.w.Tt" if bar % 4 == 3 else "w.T.w.T.", 0.5, 0.55)
            drums.beats(at, "k...k...", 0.5, 0.45)
            if ride:
                drums.beats(at, "D.DdD.Dd", 0.5, 0.45)

    first = "Gm9 | C13 | Fmaj9 | Dm9 | Gm9 | C13 | Am7 | Dm9"
    second = "Gm9 | C13 | Fmaj9 | Dm9 | Gm9 | C13 | Fmaj9 | Dm9"
    middle = "Bbmaj9 | C/Bb | Am7 | Dm9 | Gm9 | C9sus | Fmaj9 | Fmaj9"
    walk = "G2:1 Bb2 D3 Db3 | C3:1 Bb2 G2 E2 | F2:1 A2 C3 C#3 | D3:1 C3 A2 Ab2 | G2:1 D2 G2 Bb2 | C3:1 Bb2 G2 E2"
    tune = "r:1 D5:.5 F5 A5:1.5 G5:.5 | A5:.5 G5 E5:1 D5:2 | r:.5 C5 A4 C5 E5:1 D5:.5 C5 | A4:3 r:1 | r:1 Bb4:.5 D5 F5:1.5 D5:.5 | G5:1 E5:.5 D5 E5:1 C5 | G5:1.5 E5:.5 C5:1 D5 | E5:.5 D5 C5:1 A4:2"
    again = "r:1 D5:.5 F5 A5:1 C6:.5 A5 | G5:1 A5:.5 G5 E5:2 | r:.5 C5 E5 G5 A5:1 G5:.5 E5 | F5:1.5 E5:.5 D5:1 A4 | r:1 Bb4:.5 D5 F5:1 A5:.5 F5 | G5:1 E5:.5 G5 A5:2 | G5:1 E5:.5 D5 C5:1 A4 | C5:3 r:1"
    song = "D5:1.5 C5:.5 A4:1 F4 | G4:1.5 A4:.5 C5:2 | E5:1.5 D5:.5 C5:1 G4 | A4:3 r:1 | Bb4:1.5 A4:.5 G4:1 D5 | F5:1.5 D5:.5 C5:2 | A4:1 C5 E5:1.5 D5:.5 | C5:3 r:1"

    comp(plan(0, "Fmaj9 | Dm9 | Gm9 | C13"), 0.42)
    bass.play(8, "G2:2 D2:1.5 G2:.5 | C2:2 E2:1 G2", 0.5)
    brushes(8, 2)

    chords = plan(16, first)
    vibes.play(16, tune, 0.6)
    comp(chords)
    two(chords)
    brushes(16, 8)

    vibes.play(48, again, 0.62)
    comp(plan(48, second), kind=1)
    bass.play(48, walk + "| F2:1 C3 A2 F2 | D2:1 F2 A2 F#2", 0.56)
    brushes(48, 8, ride=True)

    chords = plan(80, middle)
    reed.play(80, song, 0.6)
    vibes.play(80, "r:4 | r:2 E5:.5 G5 E5:1 | r:4 | r:1 E5:.5 F5 E5:1 C5 | r:4 | r:2 G5:.5 F5 D5:1 | r:4 | r:1 G5:.5 E5 D5:1 C5", 0.4)
    comp(chords, 0.42)
    two(chords, 0.56)
    brushes(80, 8)

    vibes.play(112, tune, 0.6)
    keys.play(112, "r:4 | r:2 G5:.5 A5 G5:.5 E5 | r:4 | C5:1 E5:.5 F5 A5:2 | r:4 | r:2 A5:.5 G5 E5:.5 D5 | r:4 | r:1 A5:.5 G5 F5:1 E5", 0.42)
    comp(plan(112, first), 0.4)
    bass.play(112, walk + "| A2:1 E2 G2 C#3 | D3:1 A2 F2 F#2", 0.56)
    brushes(112, 8, ride=True)

    chords = plan(144, middle)
    reed.play(144, song, 0.6)
    vibes.play(144, "r:2 F5:1 D5 | E5:2 r | r:2 G5:1 E5 | F5:2 r | r:2 D5:1 F5 | A5:2 r | r:2 G5:1 E5 | E5:3 r:1", 0.36)
    comp(chords, 0.44, kind=1)
    two(chords, 0.58)
    brushes(144, 8)

    comp(plan(176, "Gm9 | C13"), 0.4)
    bass.play(176, "G2:2 D2 | C2:2 E2 | F2:4", 0.5)
    brushes(176, 2)
    vibes.play(176, "r:1 D5:.5 F5 A5:1.5 G5:.5 | A5:.5 G5 E5:1 D5:2 | r:.5 C5 A4 C5 G4:2", 0.5)
    keys.strum(184, "A3 C4 E4 G4 C5", 6, 0.42, 0.07)
    return p


def trail_map():
    """A pencil on the trail map: marimba, plucked strings and a clarinet that thinks aloud."""
    p = Piece(92, seed=33, space="lodge")
    reed = p.part("clarinet", -23.0, 0.02, room=-10, tune=True, tone=mellow(-4.0))
    vibes = p.part("vibes", -23.0, -0.1, room=-11, echo=-19, tune=True)
    wood = p.part("marimba", -23.5, -0.25, room=-13, echo=-23)
    pluck = p.part("pizz", -26.0, 0.3, room=-12)
    bells = p.part("bells", -30.0, 0.35, room=-9, echo=-15, tune=True)
    bass = p.part("bass", -20.0, room=-24)
    air = p.part("pad", -30.0, room=-9)
    drums = p.part("drums", -28.0, room=-13, tone=dull(8000))
    waves = {"Bbadd9": "F4 Bb4 D5", "Gm7": "F4 Bb4 D5", "Ebmaj9": "G4 Bb4 D5", "F9sus": "F4 Bb4 C5", "Cm9": "G4 Bb4 Eb5", "Dm7": "F4 A4 C5"}

    def ripple(chords, strength=0.5):
        """Threes across the fours."""
        for at, beats, name in chords:
            tones = chord(waves[name])
            for i in range(int(beats * 2)):
                k = (0, 1, 2, 0, 1, 2, 0, 1)[i]
                wood.hit(at + i * 0.5, tones[k], 0.6, strength * (1.0 if k == 0 else 0.72))

    def between(chords, strength=0.42):
        for at, beats, name in chords:
            for i in range(int(beats)):
                for m in chord(SHAPES[name])[-3:]:
                    pluck.hit(at + i + 0.5, m, 0.3, strength * (1.0 if i % 2 else 0.8))

    def steps(chords, strength=0.55):
        for at, beats, name in chords:
            one, other = root(name)
            bass.hit(at, one, 0.9, strength)
            if beats > 3:
                bass.hit(at + 2, other, 0.9, strength * 0.85)
                bass.hit(at + 3.5, other, 0.4, strength * 0.5)

    def light(start, bars, more=False):
        for bar in range(bars):
            at = start + bar * 4
            drums.beats(at, "a.aaa.aa", 0.5, 0.5)
            drums.beats(at, "k...k...", 0.5, 0.5)
            if more:
                drums.beats(at, "..R...R." if bar % 4 != 3 else "..R..rR.", 0.5, 0.45)

    first = "Bbadd9 | Gm7 | Ebmaj9 | F9sus | Bbadd9 | Gm7 | Cm9 | F9sus"
    middle = "Ebmaj9 | Dm7 | Cm9 | Bbadd9 | Ebmaj9 | Dm7 | Gm7 Cm9 | F9sus"
    tune = "F4:1.5 G4:.5 Bb4:1 D5 | C5:1.5 Bb4:.5 G4:2 | G4:1.5 Bb4:.5 D5:1 F5 | Eb5:1 C5 Bb4 C5 | D5:1.5 F5:.5 D5:1 Bb4 | C5:1.5 D5:.5 Bb4:2 | Eb5:1 D5:.5 C5 Bb4:1 G4 | F4:1 G4:.5 Bb4 C5:2"
    song = "G5:1.5 F5:.5 D5:1 Bb4 | F5:1.5 D5:.5 C5:1 A4 | Eb5:1.5 D5:.5 C5:1 G4 | D5:3 r:1 | G5:1.5 F5:.5 D5:1 F5 | A5:1.5 F5:.5 C5:1 D5 | Bb4:1 D5 C5 Eb5 | C5:3 r:1"

    chords = plan(0, "Bbadd9 | Gm7 | Ebmaj9 | F9sus")
    ripple(chords, 0.46)
    between(chords[2:], 0.36)

    chords = plan(16, first)
    reed.play(16, tune, 0.6)
    ripple(chords)
    between(chords)
    steps(chords)
    light(16, 8)

    chords = plan(48, first)
    reed.play(48, tune, 0.6)
    bells.play(48, "r:4 | r:2 F5:.5 G5 Bb5:1 | r:4 | r:2 G5:.5 F5 C6:1 | r:4 | r:2 D6:.5 C6 Bb5:1 | r:4 | r:2 F5:.5 G5 F5:1", 0.5)
    ripple(chords)
    between(chords)
    steps(chords)
    cushion(air, chords)
    light(48, 8, more=True)

    chords = plan(80, middle)
    vibes.play(80, song, 0.6)
    ripple(chords, 0.42)
    steps(chords)
    cushion(air, chords, 0.6)
    light(80, 8)

    chords = plan(112, first)
    wood.play(112, "r:4 | r:2 F5:.5 G5 Bb5:1 | r:4 | r:1 C5:.5 Eb5 F5:1 G5 | r:4 | r:1 G5:.5 F5 D5:1 C5 | r:4 | C5:.5 D5 F5:1 G5:2", 0.6)
    bells.play(112, "D6:2 C6:1 A5 | Bb5:4 | G5:2 Bb5 | C6:4 | D6:2 F6:1 D6 | Bb5:4 | G5:2 C6 | C6:4", 0.4)
    ripple(chords, 0.44)
    between(chords, 0.46)
    steps(chords)
    light(112, 8, more=True)

    chords = plan(144, middle)
    vibes.play(144, song, 0.58)
    reed.play(144, "Bb4:4 | A4:4 | G4:4 | F4:3 r:1 | Bb4:4 | A4:2 F4 | G4:4 | F4:3 r:1", 0.38)
    ripple(chords, 0.44)
    between(chords, 0.36)
    steps(chords)
    cushion(air, chords, 0.6)
    light(144, 8, more=True)

    chords = plan(176, "Bbadd9 | Gm7 | Ebmaj9 | F9sus")
    reed.play(176, "F4:1.5 G4:.5 Bb4:1 D5 | C5:1.5 Bb4:.5 G4:2 | G4:1.5 Bb4:.5 D5:1 C5 | Bb4:1 C5 Bb4 G4 | F4:4", 0.55)
    ripple(chords, 0.42)
    steps(chords, 0.48)
    cushion(air, chords, 0.5)
    light(176, 3)
    wood.play(192, "F4:.5 A4 D5 F5 A5:1 r:1", 0.45)
    bass.hit(192, "Bb1", 4, 0.5)
    vibes.strum(194, "A4 D5 F5 C6", 5, 0.42, 0.10)
    return p


def bluebird():
    """A bluebird day: a bossa nova for a nylon guitar, a flute and a vibraphone."""
    p = Piece(126, swing=0.515, seed=44, space="lodge")
    flute = p.part("flute", -23.0, 0.1, room=-9, echo=-21, tune=True, tone=mellow(-5.0))
    vibes = p.part("vibes", -22.5, 0.25, room=-12, echo=-21, tune=True)
    guitar = p.part("guitar", -21.5, -0.22, room=-15, loose=0.006)
    wood = p.part("marimba", -26.5, 0.32, room=-12, tune=True)
    keys = p.part("epiano", -27.0, 0.3, room=-12, sway=0.18, wide=0.3)
    bass = p.part("bass", -19.5, room=None)
    drums = p.part("drums", -26.5, 0.12, room=-14, tone=dull(8500))
    air = p.part("pad", -31.0, room=-9)
    shapes = {"Fmaj9": "A3 E4 G4 C5", "Dm9": "F3 C4 E4 A4", "Gm9": "Bb3 F4 A4 D5", "C13": "Bb3 E4 A4 D5", "Am7": "G3 C4 E4 A4", "Bbmaj9": "A3 D4 F4 C5", "C9sus": "Bb3 F4 G4 D5"}
    # The right hand: two bars that belong together, the second answers the first between the beats. (beat, beats, strength)
    hands = (((0, 0.9, 1.0), (1.5, 0.7, 0.8), (3.0, 1.1, 0.95), (5.0, 0.8, 0.9), (6.5, 1.0, 0.85)), ((0, 0.7, 1.0), (1.0, 0.3, 0.55), (1.5, 0.8, 0.85), (3.5, 1.0, 0.95), (5.0, 0.8, 0.8), (6.5, 1.0, 0.9)))

    def comp(chords, strength=0.5):
        names = [name for _, _, name in chords]
        for bar in range(0, len(names), 2):
            for beat, beats, level in hands[bar // 2 % 2]:
                now = bar + int((beat + (0.5 if beat == 3.5 else 0.0)) // 4)  # the early chord is already the next one
                if now < len(names):
                    guitar.strum(chords[0][0] + bar * 4 + beat, shapes[names[now]], beats, strength * level, 0.007)

    def low(chords, strength=0.55):
        for at, _, name in chords:
            one, other = root(name)
            bass.hit(at, one, 1.35, strength)
            bass.hit(at + 1.5, other, 0.4, strength * 0.6)
            bass.hit(at + 2, other, 1.35, strength * 0.88)
            bass.hit(at + 3.5, one, 0.4, strength * 0.6)

    def groove(start, bars, rim=True):
        for bar in range(0, bars, 2):
            at = start + bar * 4
            drums.beats(at, "aaAaaaAa aaAaaaAa", 0.5, 0.5)
            drums.beats(at, "k..kk..k k..kk..k", 0.5, 0.5)
            if rim:
                drums.beats(at, "R..R..R. ..R..R..", 0.5, 0.5)

    verse = "Fmaj9 | Fmaj9 | Dm9 | Dm9 | Gm9 | Gm9 | C13 | C13 | Am7 | Am7 | Dm9 | Dm9 | Gm9 | C13 | Fmaj9 | C9sus"
    bridge = "Bbmaj9 | Bbmaj9 | Am7 | Am7 | Gm9 | Gm9 | Fmaj9 | Fmaj9 | Bbmaj9 | Bbmaj9 | Am7 | Dm9 | Gm9 | Gm9 | C9sus | C9sus"
    tune = "A5:1.5 G5:1 E5:1.5 | C5:2.5 r:.5 D5 E5 | F5:1.5 E5:1 C5:1.5 | A4:2.5 r:.5 C5 D5 | F5:1.5 D5:1 Bb4:1.5 | A4:1 Bb4 D5 F5 | E5:2.5 D5:.5 E5 G5 | A5:2.5 r:1.5 | G5:1.5 E5:1 C5:1.5 | E5:1 G5 C6:1.5 A5:.5 | A5:1.5 F5:1 D5:1.5 | F5:1 E5 D5 C5 | D5:1.5 F5:1 A5:1.5 | G5:1.5 E5:1 D5:1.5 | C5:3.5 r:.5 | r:2.5 C5:.5 D5 F5"
    song = "D5:1.5 F5:1 A5:1.5 | C6:2.5 A5:.5 G5 F5 | G5:1.5 E5:1 C5:1.5 | E5:3.5 r:.5 | Bb4:1.5 D5:1 F5:1.5 | A5:2.5 F5:.5 D5 F5 | E5:1.5 C5:1 A4:1.5 | G4:2.5 r:.5 A4 C5 | D5:1.5 F5:1 A5:1.5 | C6:1.5 D6:1 C6:1.5 | G5:1.5 E5:1 C5:1.5 | F5:1.5 E5:1 D5:1.5 | Bb4:1 D5 F5 A5 | G5:2.5 F5:.5 D5 Bb4 | C5:3.5 r:.5 | r:4"

    chords = plan(0, "Fmaj9 | Fmaj9 | Gm9 | C13 | Fmaj9 | Fmaj9 | Gm9 | C13")
    comp(chords)
    low(chords[4:], 0.5)
    groove(16, 4, rim=False)
    flute.play(28, "r:2.5 C5:.5 D5 F5", 0.5)

    chords = plan(32, verse)
    flute.play(32, tune, 0.62)
    comp(chords)
    low(chords)
    groove(32, 16)

    chords = plan(96, bridge)
    vibes.play(96, song, 0.62)
    comp(chords, 0.46)
    for at, _, name in chords[::2]:
        keys.strum(at, SHAPES[name], 3.5, 0.45, 0.02)
    low(chords)
    cushion(air, chords)
    groove(96, 16)

    chords = plan(160, verse)
    flute.play(160, tune, 0.6)
    wood.play(160, "r:4 | r:1 E5:.5 G5 A5:.5 G5 E5:1 | r:4 | r:1 C5:.5 E5 F5:.5 E5 C5:1 | r:4 | r:4 | r:1 A4:.5 D5 E5:1 D5 | r:.5 E5 G5 A5 D6:1 A5 | r:4 | r:4 | r:4 | r:1 A4:.5 C5 E5:1 C5 | r:4 | r:4 | r:.5 C5 E5 G5 A5:.5 G5 E5:1 | G5:1 F5 D5:2", 0.5)
    comp(chords)
    low(chords)
    cushion(air, chords, 0.4)
    groove(160, 16)

    chords = plan(224, "Bbmaj9 | Bbmaj9 | Am7 | Dm9 | Gm9 | C9sus")
    vibes.play(224, "D5:1.5 F5:1 A5:1.5 | C6:2.5 r:1.5 | G5:1.5 E5:1 C5:1.5 | F5:1.5 E5:1 D5:1.5 | Bb4:1.5 D5:1 F5:1.5 | G5:2.5 D5:.5 C5:1", 0.56)
    comp(chords, 0.46)
    low(chords, 0.5)
    cushion(air, chords)
    groove(224, 6)
    bass.hit(248, "F2", 6, 0.5)
    guitar.strum(248, "F3 C4 E4 G4 C5", 7, 0.5, 0.05)
    vibes.hit(249, "G5", 5, 0.4)
    vibes.hit(249.5, "A5", 5, 0.42)
    return p


def green_run():
    """A long green run: slow drums with a swing, an electric piano and a guitar with a hand on its strings."""
    p = Piece(77, swing=0.585, grid=0.5, seed=55, space="club")
    keys = p.part("epiano", -21.0, -0.08, room=-14, sway=0.2, wide=0.45, tone=dull(3600))
    lead = p.part("muted", -23.0, 0.2, room=-13, echo=-14, tune=True)
    vibes = p.part("vibes", -23.0, -0.25, room=-11, echo=-17, tune=True)
    bass = p.part("bass", -18.5, room=None)
    kick = p.part("drums", -22.0, room=-20, loose=0.004, tone=dull(4000))
    snare = p.part("drums", -24.5, 0.05, room=-13, loose=0.004, tone=lambda x: lowpass(highpass(x, 170, 1), 3800, 1))
    hats = p.part("drums", -31.0, 0.22, room=-20, loose=0.005, tone=dull(6500))
    bells = p.part("bells", -31.0, 0.4, room=-7, echo=-13, tune=True)
    air = p.part("pad", -31.0, room=-10)
    p.part("dust", -48.0, room=None).hit(0, 60, 213, 1.0)

    def comp(chords, strength=0.52, plain=False):
        for i, (at, beats, name) in enumerate(chords):
            shape = SHAPES[name]
            if plain:
                keys.strum(at, shape, beats * 0.96, strength, 0.03)
                continue
            keys.strum(at, shape, 1.6, strength, 0.02)
            keys.strum(at + 2.5, shape, 0.9 if i % 2 else 1.3, strength * 0.8, 0.014)
            if i % 2:
                keys.strum(at + 3.75, chord(shape)[1:], 0.25, strength * 0.5, 0.01)
            else:
                keys.strum(at + 1.75, chord(shape)[1:], 0.6, strength * 0.62, 0.01)

    def low(chords, strength=0.6):
        for at, _, name in chords:
            one, other = root(name)
            bass.hit(at, one, 1.5, strength)
            bass.hit(at + 1.75, one, 0.22, strength * 0.6)
            bass.hit(at + 2.5, one, 0.9, strength * 0.85)
            bass.hit(at + 3.5, other, 0.42, strength * 0.65)

    def held(chords, strength=0.46):
        for at, beats, name in chords:
            bass.hit(at, root(name)[0], beats * 0.86, strength)

    def beat(start, bars):
        for bar in range(bars):
            at = start + bar * 4
            kick.beats(at, "K......k..K....." if bar % 2 == 0 else "K......k..K..k..", 0.25, 0.62)
            snare.beats(at + 0.03, "....S.......S..." if bar % 4 != 3 else "....S.......S..s", 0.25, 0.6)  # a hair late, as a lazy drummer
            hats.beats(at, "H.h.H.hhH.h.H.h." if bar % 2 == 0 else "H.h.H.h.H.hhH.h.", 0.25, 0.5)

    loop = "Bbmaj9 | Am11 | Gm9 | Dm9 | Bbmaj9 | Am11 | Gm9 | Dm9"
    middle = "Gm9 | C13 | Fmaj9 | Bbmaj9 | Gm9 | Am7 | Dm9 | Dm9"
    lick = "r:.5 F5:.25 D5 C5:.5 D5 A4:1 r | r:1 C5:.5 D5:.25 C5 A4:1 G4 | r:.5 G4:.25 A4 Bb4:.5 D5 F5:1 D5 | C5:.5 A4:1.5 r:2 | r:.5 F5:.25 G5 A5:.5 F5 D5:1 C5 | r:1 E5:.5 D5:.25 C5 D5:1 A4 | r:.5 D5:.25 F5 G5:.5 F5 D5:1 C5 | D5:2 r"
    song = "A5:1.5 F5:.5 D5:2 | G5:1 E5:.5 D5 E5:2 | C5:.5 E5 G5:1.5 E5:.5 C5:1 | D5:2.5 r:1.5 | Bb4:.5 D5 F5:1.5 D5:.5 F5:1 | G5:1 E5:.5 C5 D5:2 | F5:1 E5:.5 D5 C5:1 A4 | D5:3 r:1"
    ticks = "H.h.H.h.H.h.H.h.H.h.H.hhH.h.H.h."

    chords = plan(0, "Bbmaj9 | Am11 | Gm9 | Dm9")
    comp(chords, 0.46, plain=True)
    cushion(air, chords)
    hats.beats(8, ticks, 0.25, 0.4)
    bells.play(8, "r:2 D6:.5 A5 F5:1", 0.4)

    chords = plan(16, loop)
    lead.play(16, lick, 0.66)
    comp(chords)
    low(chords)
    beat(16, 8)

    chords = plan(48, loop)
    lead.play(48, lick, 0.62)
    vibes.play(48, "r:3 A4:.5 C5 | D5:2 r | r:3 F5:.5 D5 | A4:2 r | r:3 A5:.5 F5 | E5:2 r | r:3 G5:.5 F5 | A5:2 r", 0.42)
    comp(chords)
    low(chords)
    cushion(air, chords)
    beat(48, 8)

    chords = plan(80, middle)
    vibes.play(80, song, 0.62)
    comp(chords, 0.48)
    low(chords, 0.56)
    cushion(air, chords, 0.6)
    beat(80, 8)

    # The drums stop to look at the view.
    chords = plan(112, "Bbmaj9 | Am11 | Gm9 | Dm9")
    bells.play(112, "r:1 F5:.5 A5 C6:2 | r:1 E5:.5 G5 A5:2 | r:1 D5:.5 F5 A5:1 D6 | C6:1 A5:3", 0.44)
    comp(chords, 0.46, plain=True)
    held(chords)
    cushion(air, chords, 0.7)
    hats.beats(120, ticks, 0.25, 0.4)

    chords = plan(128, loop)
    lead.play(128, lick, 0.66)
    comp(chords)
    low(chords)
    cushion(air, chords, 0.4)
    beat(128, 8)

    chords = plan(160, middle)
    vibes.play(160, song, 0.6)
    lead.play(160, "r:3 D5:.5 F5 | r:4 | r:3 G4:.5 A4 | r:2.5 F5:.5 D5 C5 | r:4 | r:3 E5:.5 D5 | r:4 | r:1 A4:.5 C5 D5:.5 F5 D5:1", 0.46)
    comp(chords, 0.5)
    low(chords, 0.58)
    cushion(air, chords, 0.6)
    beat(160, 8)

    chords = plan(192, "Bbmaj9 | Am11 | Gm9 | Dm9")
    lead.play(192, "r:.5 F5:.25 D5 C5:.5 D5 A4:1 r | r:1 C5:.5 D5:.25 C5 A4:1 G4 | r:.5 G4:.25 A4 Bb4:.5 D5 A4:2", 0.52)
    comp(chords, 0.44, plain=True)
    held(chords)
    cushion(air, chords, 0.6)
    keys.strum(208, "D3 A3 C4 E4 A4", 6, 0.42, 0.06)
    bass.hit(208, "D2", 5, 0.42)
    bells.hit(209.5, "A5", 3, 0.38)
    bells.hit(210, "E6", 3, 0.34)
    return p


def gondola():
    """In the gondola: a ukulele, somebody whistles, fingers snap."""
    p = Piece(104, swing=0.555, seed=66, space="lodge")
    lips = p.part("whistle", -23.5, 0.08, room=-9, echo=-18, tune=True)
    uke = p.part("ukulele", -21.5, -0.28, room=-14, loose=0.006)
    thumb = p.part("kalimba", -27.0, 0.34, room=-11, echo=-18)
    wood = p.part("marimba", -23.0, 0.22, room=-12, tune=True)
    bass = p.part("bass", -20.0, room=None)
    drums = p.part("drums", -25.5, 0.06, room=-13, tone=dull(8000))
    keys = p.part("epiano", -27.0, 0.2, room=-12, wide=0.3)
    shapes = {"C": "C4 E4 G4 C5", "Am7": "C4 E4 G4 A4", "F": "C4 F4 A4 C5", "G": "D4 G4 B4 D5", "Em7": "D4 E4 G4 B4", "Fmaj7": "C4 E4 A4 C5", "G7sus": "C4 D4 F4 G4", "C7sus": "Bb3 D4 F4 C5"}
    # The hand goes down and up all the time and does not always touch the strings. (beat, down, strength)
    full = ((0, True, 1.0), (1, True, 0.8), (1.5, False, 0.6), (2.5, False, 0.7), (3, True, 0.85), (3.5, False, 0.55))
    sparse = ((0, True, 1.0), (1.5, False, 0.65), (2.5, False, 0.7))

    def strum(chords, strength=0.46, hand=full):
        for at, beats, name in chords:
            for beat, down, level in hand:
                if beat < beats:
                    uke.strum(at + beat, shapes[name], 0.62 if beat else 0.9, strength * level, 0.010, down)

    def low(chords, strength=0.55):
        for i, (at, beats, name) in enumerate(chords):
            one, other = root(name)
            bass.hit(at, one, 1.35, strength)
            if beats > 3:
                bass.hit(at + 1.5, one, 0.4, strength * 0.55)
                bass.hit(at + 2, other, 0.95, strength * 0.85)
                if i % 2:
                    bass.hit(at + 3, one, 0.45, strength * 0.7)
                    bass.hit(at + 3.5, other, 0.42, strength * 0.6)

    def groove(start, bars, snaps=True):
        for bar in range(bars):
            at = start + bar * 4
            drums.beats(at, "aaAaaaAa", 0.5, 0.5)
            drums.beats(at, "K..kK...", 0.5, 0.52)
            if snaps:
                drums.beats(at, "..N...N.", 0.5, 0.5)

    def soft(chords, strength=0.42):
        for at, beats, name in chords:
            keys.strum(at, SHAPES[name], beats * 0.95, strength, 0.02)

    verse = "C | Am7 | F | G7sus | C | Am7 | F | G"
    close = "C | Am7 | F | G7sus | C | Am7 | F G | C"
    bridge = "Fmaj7 | G | Em7 | Am7 | Fmaj7 | G | C | C7sus"
    head = "E5:1.5 G5:.5 E5:1 C5 | D5:1.5 C5:.5 A4:2 | A4:1 C5 F5:1.5 E5:.5 | D5:3 r:1 | E5:1.5 G5:.5 C6:1 G5 | A5:1.5 G5:.5 E5:2"
    tune, finish = head + "| F5:1 E5:.5 D5 C5:1 A4 | D5:3 r:1", head + "| F5:1 A4 D5:1.5 B4:.5 | C5:3 r:1"
    song = "A5:1.5 G5:.5 F5:1 E5 | D5:1.5 E5:.5 G5:2 | G5:1.5 E5:.5 D5:1 B4 | C5:3 r:1 | A5:1.5 G5:.5 F5:1 A5 | G5:1.5 D5:.5 E5:1 D5 | C5:3 r:1"
    twinkle = ["G4:.5 C5 E5 C5 G4 C5 D5 C5", "G4:.5 C5 E5 C5 A4 C5 E5 C5", "A4:.5 C5 F5 C5 A4 C5 F5 C5", "G4:.5 C5 D5 C5 G4 C5 D5 F5"]
    glitter = "|".join(twinkle)
    ending = "|".join(twinkle[:2] + ["A4:.5 C5 F5 C5 G4 B4 D5 G5", "E5:1 C5:3"])

    strum(plan(0, "C | Am7 | F | G7sus"))
    thumb.play(8, "|".join(twinkle[2:]), 0.4)
    drums.beats(8, "aaAaaaAa aaAaaaAa", 0.5, 0.45)

    chords = plan(16, verse)
    lips.play(16, tune, 0.6)
    strum(chords)
    low(chords)
    groove(16, 8, snaps=False)

    chords = plan(48, close)
    lips.play(48, finish, 0.6)
    thumb.play(48, glitter + "|" + ending, 0.42)
    strum(chords)
    soft(chords)
    low(chords)
    groove(48, 8)

    chords = plan(80, bridge)
    wood.play(80, song + "| r:.5 C5 D5 F5 G5:.5 A5 C6:1", 0.64)
    strum(chords, 0.42, sparse)
    soft(chords, 0.5)
    low(chords, 0.52)
    groove(80, 8)

    chords = plan(112, close)
    lips.play(112, finish, 0.6)
    wood.play(112, "r:2 G4:.5 C5 E5:1 | r:4 | r:2 F4:.5 A4 C5:1 | r:1 F5:.5 D5 C5:1 G4 | r:2 G4:.5 C5 E5:1 | r:4 | r:4 | r:1 G5:.5 E5 D5:1 C5", 0.42)
    strum(chords)
    soft(chords)
    low(chords)
    groove(112, 8)

    chords = plan(144, bridge)
    lips.play(144, song, 0.56)
    thumb.play(144, "A4:.5 C5 E5 C5 F5 C5 E5 C5 | G4:.5 B4 D5 B4 G5 D5 B4 D5 | G4:.5 B4 E5 B4 G5 E5 B4 E5 | A4:.5 C5 E5 C5 G5 E5 C5 E5 | A4:.5 C5 E5 C5 F5 C5 E5 C5 | G4:.5 B4 D5 B4 G5 D5 B4 D5 | G4:.5 C5 E5 C5 G5 E5 C5 E5 | F4:.5 Bb4 D5 Bb4 F5 D5 Bb4 D5", 0.38)
    strum(chords, 0.42)
    soft(chords, 0.5)
    low(chords, 0.54)
    groove(144, 8)

    chords = plan(176, close)
    lips.play(176, finish, 0.6)
    thumb.play(176, glitter + "|" + ending, 0.42)
    strum(chords)
    soft(chords)
    low(chords)
    groove(176, 8)

    chords = plan(208, "F | G7sus")
    thumb.play(208, twinkle[2] + "|" + twinkle[3] + "| E5:1 G5 C6:2", 0.46)
    strum(chords, 0.42)
    low(chords, 0.48)
    groove(208, 2, snaps=False)
    bass.hit(216, "C2", 5, 0.5)
    uke.strum(216, "C4 E4 G4 C5", 4, 0.46, 0.05)
    keys.strum(216, "G3 C4 E4 G4", 6, 0.42, 0.04)
    return p


def hot_chocolate():
    """In the lodge with something hot: a waltz for a vibraphone and a clarinet."""
    p = Piece(124, bar=3.0, swing=0.62, seed=77, space="lodge")
    vibes = p.part("vibes", -22.5, 0.16, room=-12, echo=-22, tune=True, sway=0.1)
    reed = p.part("clarinet", -22.5, -0.12, room=-10, tune=True, tone=mellow(-4.0))
    guitar = p.part("guitar", -23.5, -0.34, room=-14)
    keys = p.part("epiano", -24.0, 0.28, room=-13, sway=0.16, wide=0.3)
    bass = p.part("bass", -19.5, room=-24)
    drums = p.part("drums", -26.5, 0.08, room=-13, tone=dull(8000))
    bells = p.part("bells", -31.0, 0.4, room=-8, echo=-15, tune=True)
    air = p.part("pad", -31.0, room=-9)

    def comp(chords, strength=0.46, full=False):
        for i, (at, _, name) in enumerate(chords):
            tones = chord(SHAPES[name])
            guitar.strum(at + 1, tones[1:], 0.8, strength * 0.9, 0.008)
            guitar.strum(at + 2, tones[1:], 0.7, strength * 0.75, 0.008)
            if full and i % 2 == 0:
                keys.strum(at, tones, 2.6, strength * 0.9, 0.02)
            elif full:
                keys.strum(at + 1.5, tones, 1.4, strength * 0.7, 0.012)

    def low(chords, strength=0.58):
        for i, (at, _, name) in enumerate(chords):
            one, other = root(name)
            bass.hit(at, one, 2.2, strength)
            if i % 2:
                bass.hit(at + 2, other, 0.8, strength * 0.7)

    def brushes(start, bars, ride=False):
        for bar in range(bars):
            at = start + bar * 3
            drums.beats(at, "k.....", 0.5, 0.5)
            drums.beats(at, "w.T.t." if bar % 2 == 0 else "w.T.Tt", 0.5, 0.5)
            if ride:
                drums.beats(at, "D.DdD.", 0.5, 0.45)

    turn = "Bbmaj9 | Gm9 | Cm9 | F9sus | Bbmaj9 | Gm9 | Cm9 | F9sus | Dm7 | Gm9 | Ebmaj9 | Cm9 | Dm7 | Gm9 |"
    middle = "Ebmaj9 | Ebmaj9 | Dm7 | Gm9 | Cm9 | F9sus | Bbmaj9 | Bbmaj9 | Ebmaj9 | Ebmaj9 | Dm7 | Gm9 | Cm9 | Cm9 | F9sus | F9sus"
    head = "D5:1 F5 A5 | G5:2 F5:1 | Eb5:1 G5 Bb5 | C6:2 Bb5:1 | A5:1.5 F5:.5 D5:1 | F5:2 D5:1 | Eb5:1 D5 C5 | F5:3 | A5:2 F5:1 | Bb5:1.5 A5:.5 F5:1 | G5:2 D5:1 | Eb5:1 F5 G5 | F5:2 C5:1 | D5:1.5 C5:.5 Bb4:1 |"
    tune, close = head + "C5:1 D5 Eb5 | D5:2 r:1", head + "C5:1 G4 A4 | Bb4:2 r:1"
    song = "Bb4:2 D5:1 | F5:2 G5:1 | F5:1.5 D5:.5 A4:1 | Bb4:3 | G4:1 Bb4 D5 | C5:2 Bb4:1 | A4:3 | r:1 F4 A4 | Bb4:2 D5:1 | G5:2 F5:1 | D5:1.5 C5:.5 A4:1 | Bb4:2 D5:1 | Eb5:1.5 D5:.5 C5:1 | G4:2 Bb4:1 | C5:3 | r:3"

    chords = plan(0, "Bbmaj9 | Gm9 | Cm9 | F9sus | Bbmaj9 | Gm9 | Cm9 | F9sus", 3)
    comp(chords)
    low(chords[4:], 0.5)
    brushes(12, 4)

    chords = plan(24, turn + "Cm9 | F13", 3)
    vibes.play(24, tune, 0.62)
    comp(chords)
    low(chords)
    brushes(24, 16)

    chords = plan(72, middle, 3)
    reed.play(72, song, 0.62)
    vibes.play(72, "r:3 | r:3 | r:3 | r:1 F5:.5 D5 F5:1 | r:3 | r:3 | r:1 F5:.5 A5 C6:1 | A5:3 | r:3 | r:3 | r:3 | r:1 A5:.5 F5 D5:1 | r:3 | r:3 | r:1 G5:.5 Bb5 C6:1 | G5:1.5 Eb5:.5 C5:1", 0.4)
    comp(chords, 0.42, full=True)
    low(chords, 0.54)
    cushion(air, chords)
    brushes(72, 16)

    chords = plan(120, turn + "F9sus | Bb6", 3)
    vibes.play(120, close, 0.62)
    bells.play(120, "r:3 | r:3 | r:3 | r:1 G5:.5 Bb5 C6:1 | r:3 | r:3 | r:3 | r:1 C6:.5 A5 F5:1 | r:3 | r:3 | r:3 | r:3 | r:1 A5:.5 C6 D6:1 | r:3 | r:3 | r:1 F5:.5 Bb5 D6:1", 0.42)
    comp(chords, 0.46, full=True)
    low(chords)
    cushion(air, chords, 0.4)
    brushes(120, 16, ride=True)

    chords = plan(168, middle, 3)
    vibes.play(168, song, 0.56, up=12)
    reed.play(168, "G4:3 | Bb4:3 | A4:3 | D4:3 | Eb4:3 | G4:3 | F4:3 | F4:3 | G4:3 | Bb4:3 | A4:3 | F4:3 | G4:3 | Eb4:3 | F4:3 | A4:2 r:1", 0.36)
    comp(chords, 0.42, full=True)
    low(chords, 0.54)
    cushion(air, chords)
    brushes(168, 16, ride=True)

    chords = plan(216, turn + "F9sus | Bb6", 3)
    reed.play(216, close, 0.58, up=-12)
    vibes.play(216, "r:3 | r:1 D5:.5 F5 G5:1 | r:3 | r:1 G5:.5 F5 Eb5:1 | r:3 | r:1 A5:.5 G5 F5:1 | r:3 | r:1 Bb4:.5 C5 Eb5:1 | r:3 | r:3 | r:1 Bb5:.5 G5 F5:1 | r:3 | r:1 A5:.5 F5 C5:1 | r:3 | r:3 | r:1 F5:.5 D5 G5:1", 0.42)
    comp(chords, 0.46, full=True)
    low(chords)
    cushion(air, chords, 0.4)
    brushes(216, 16, ride=True)

    chords = plan(264, "Ebmaj9 | Dm7 | Cm9 | F9sus", 3)
    vibes.play(264, "G5:2 F5:1 | F5:2 D5:1 | Eb5:1 D5 C5 | C5:2 Bb4:1", 0.52)
    comp(chords, 0.42, full=True)
    low(chords, 0.5)
    cushion(air, chords)
    brushes(264, 4)
    bass.hit(276, "Bb1", 6, 0.5)
    keys.strum(276, "A3 C4 D4 F4", 6, 0.42, 0.05)
    vibes.strum(276.5, "F5 A5 C6", 6, 0.42, 0.16)
    return p


def last_groomer():
    """The lights of the last groomer, far up on the slope."""
    p = Piece(58, seed=88, space="valley")
    air = p.part("pad", -24.0, room=-9, tone=dull(2600))
    vibes = p.part("vibes", -23.5, 0.22, room=-9, echo=-12, tune=True)
    keys = p.part("epiano", -25.0, -0.15, room=-11, echo=-20, sway=0.18, wide=0.5, tone=dull(3000))
    flute = p.part("flute", -26.5, room=-6, echo=-15, tune=True, tone=lambda x: shelf(x, 2600, -6.0))
    thumb = p.part("kalimba", -30.0, -0.35, room=-8, echo=-10)
    bells = p.part("bells", -32.0, 0.45, room=-6, echo=-10, tune=True)
    bass = p.part("bass", -23.0, room=-20)
    p.part("wind", -37.0, room=None).hit(0, 60, 140, 1.0)

    def bed(chords, strength=0.62, struck=0.42):
        """Each chord lasts two bars."""
        for at, beats, name in chords:
            tones = chord(SHAPES[name])
            air.hold(at, [tones[0] - 12] + tones[1:], beats, strength, attack=2.0, release=2.6, bright=700.0)
            bass.hit(at, root(name)[0], beats * 0.8, 0.44)
            if struck:
                keys.strum(at, tones, beats * 0.9, struck, 0.10)

    loop = "Dm9 | Bbmaj9 | Fmaj9 | C9sus"

    bed(plan(0, loop, 8), 0.6, 0.0)
    vibes.play(0, "r:4 | r:2 A4:1 E5 | F5:3 r:1 | r:2 C5:1 D5 | A4:3 r:1 | r:1 G4 C5 E5 | D5:3 r:1", 0.46)

    bed(plan(32, loop, 8))
    vibes.play(32, "r:1 A4 E5:2 | D5:1 A4:3 | r:1 D5 F5:2 | A5:1.5 F5:.5 D5:2 | r:1 C5 G5:2 | E5:1.5 C5:.5 A4:2 | r:1 D5 G5:2 | F5:1 D5 C5:2", 0.5)
    thumb.play(32, "r:4 | r:2 F5:.5 A5 E5:1 | r:4 | r:3 C5:.5 F5 | r:4 | r:2 G5:.5 C6 G5:1 | r:4 | r:3 G5:.5 D5", 0.42)

    bed(plan(64, "Bbmaj9 | Am11 | Gm9", 8) + plan(88, "C9sus | Am7"), 0.66, 0.4)
    flute.play(64, "r:2 F4:1 A4 | D5:3 C5:1 | E5:4 | r:2 C5:1 A4 | Bb4:3 D5:1 | F5:3 D5:1 | C5:4", 0.5)
    bells.play(64, "r:3 F6:1 | r:4 | r:2 G5:.5 A5 E6:1 | r:4 | r:3 D6:1 | r:4 | r:2 G5:.5 C6 D6:1 | r:2 C6:1 G5", 0.42)

    bed(plan(96, loop, 8), 0.66, 0.44)
    vibes.play(96, "r:1 A4 E5:2 | F5:1 E5 A4:2 | r:1 D5 F5:2 | C6:1.5 A5:.5 F5:2 | r:1 C5 G5:2 | A5:1 G5 E5:2 | r:1 D5 G5:2 | D5:1 C5 G4:2", 0.5)
    thumb.play(96, "D4:1 A4 E5 A4 | D4:1 A4 F5 A4 | D4:1 A4 F5 C5 | D4:1 A4 D5 A4 | C4:1 G4 E5 G4 | C4:1 A4 E5 C5 | D4:1 G4 F5 G4 | D4:1 G4 C5 G4", 0.36)
    bells.play(96, "r:4 | r:3 A5:1 | r:4 | r:3 F6:1 | r:4 | r:3 C6:1 | r:4 | r:2 D6:1 G5", 0.36)

    bed(plan(128, "Bbmaj9", 8), 0.6, 0.4)
    vibes.play(128, "r:1 D5 F5:2 | A5:1 F5 C5:2 | r:1 A4 E5:2", 0.44)
    air.hold(136, "D3 A3 C4 E4", 7, 0.6, attack=2.0, release=4.0, bright=700.0)
    keys.strum(136, "D3 A3 C4 E4 A4", 8, 0.38, 0.14)
    bass.hit(136, "D2", 7, 0.4)
    bells.hit(141, "A5", 3, 0.32)
    bells.hit(142, "E6", 3, 0.3)
    return p


def moonlit_run():
    """One more run by moonlight: an electric piano that is in no hurry."""
    p = Piece(66, swing=0.56, seed=99, space="valley")
    keys = p.part("epiano", -21.5, -0.1, room=-13, echo=-24, sway=0.2, wide=0.45, tone=dull(3200))
    vibes = p.part("vibes", -23.0, 0.2, room=-11, echo=-15, tune=True)
    flute = p.part("flute", -24.0, 0.05, room=-8, echo=-17, tune=True, tone=mellow(-6.0))
    air = p.part("pad", -28.5, room=-9, tone=dull(2600))
    bass = p.part("bass", -20.5, room=None)
    drums = p.part("drums", -28.0, room=-13, tone=dull(4500))
    bells = p.part("bells", -32.0, 0.4, room=-7, echo=-12, tune=True)

    def comp(chords, strength=0.46):
        """The chord opens like a hand, and two of its notes ring on."""
        for at, _, name in chords:
            tones = chord(SHAPES[name])
            keys.strum(at, tones, 2.4, strength, 0.045)
            keys.hit(at + 2.5, tones[-1], 0.9, strength * 0.66)
            keys.hit(at + 3.0, tones[-2], 0.9, strength * 0.6)
            keys.hit(at + 3.5, tones[1], 0.5, strength * 0.55)

    def low(chords, strength=0.52):
        for at, _, name in chords:
            one, other = root(name)
            bass.hit(at, one, 2.6, strength)
            bass.hit(at + 3, other, 0.9, strength * 0.66)

    verse = "Ebmaj9 | Dm7 | Gm9 | F9sus | Ebmaj9 | F9sus | Gm9 | Dm7"
    middle = "Cm9 | F13 | Bbmaj9 | Gm9 | Cm9 | F9sus | Bbmaj9 | Bbmaj9"
    tune = "r:1 G4:.5 Bb4 D5:1.5 F5:.5 | F5:1 D5:.5 C5 A4:2 | r:1 Bb4:.5 D5 F5:1.5 A5:.5 | G5:1 F5:.5 Eb5 C5:2 | r:1 G4:.5 Bb4 D5:1 G5 | G5:1.5 F5:.5 Eb5:1 C5 | D5:1.5 C5:.5 Bb4:1 D5 | C5:1 A4:3"
    song = "Eb5:1.5 D5:.5 C5:1 G4 | A4:1 C5 D5:2 | D5:1.5 F5:.5 A5:2 | G5:1 F5 D5:2 | Eb5:1.5 G5:.5 Bb5:1 G5 | F5:1.5 G5:.5 C5:2 | D5:3 C5:1 | Bb4:3 r:1"

    chords = plan(0, "Ebmaj9 | F9sus")
    comp(chords, 0.4)
    cushion(air, chords, 0.5, attack=1.6)

    for at, extra in ((8, None), (40, "D4:3 Eb4:1 | F4:4 | D4:3 F4:1 | G4:2 F4 | G4:4 | F4:2 Eb4 | D4:4 | C4:3 r:1")):
        chords = plan(at, verse)
        vibes.play(at, tune, 0.54)
        comp(chords)
        low(chords)
        cushion(air, chords, 0.5, attack=1.2)
        if extra:
            flute.play(at, extra, 0.34)

    chords = plan(72, middle)
    flute.play(72, song, 0.56)
    bells.play(72, "r:3 G5:1 | r:4 | r:2 C6:1 F6 | r:4 | r:4 | r:2 G5:.5 C6 Eb6:1 | r:1 F5:.5 A5 C6:2 | r:4", 0.4)
    comp(chords, 0.44)
    low(chords)
    cushion(air, chords, 0.6, attack=1.2)

    chords = plan(104, verse)
    vibes.play(104, tune, 0.54)
    bells.play(104, "r:4 | r:3 A5:1 | r:4 | r:3 C6:1 | r:4 | r:3 G5:1 | r:4 | r:2 F5:.5 A5 C6:1", 0.36)
    comp(chords)
    low(chords)
    cushion(air, chords, 0.5, attack=1.2)

    chords = plan(136, "Cm9 | F9sus")
    vibes.play(136, "Eb5:1.5 D5:.5 C5:1 G4 | A4:1 C5 G4:2", 0.46)
    comp(chords, 0.4)
    low(chords, 0.46)
    cushion(air, chords, 0.5, attack=1.2)
    keys.strum(144, "Bb3 D4 F4 C5", 8, 0.42, 0.12)
    bass.hit(144, "Bb1", 7, 0.46)
    air.hold(144, "F3 Bb3 D4", 5, 0.5, attack=1.6, release=3.5)
    bells.hit(147, "F5", 3, 0.34)
    bells.hit(147.5, "C6", 3, 0.32)

    for bar in range(10, 34):  # a heartbeat and a brush from the second verse on
        drums.beats(bar * 4, "K...k...", 0.5, 0.5)
        drums.beats(bar * 4, "w.t.w.t.", 0.5, 0.55)
    return p


# File name: the piece, where it plays, how loud it is (LUFS).
ALL = {
    "FirstChair": (first_chair, "Title", -18.0),
    "Corduroy": (corduroy, "Planning", -18.0),
    "TrailMap": (trail_map, "Planning", -18.0),
    "Bluebird": (bluebird, "Day", -18.0),
    "LongGreenRun": (green_run, "Day", -18.0),
    "Gondola": (gondola, "Day", -18.0),
    "HotChocolate": (hot_chocolate, "Day", -18.0),
    "LastGroomer": (last_groomer, "Night", -20.0),
    "MoonlitRun": (moonlit_run, "Night", -19.0),
}
