"""Sound track for the preview clip: a small original music-box tune plus sound effects timed to what the cats do.
Every sound is synthesised here (numpy) except the meow and purr, which come from the engine's own SoundSynth.
build(segments, reel_dir, out_wav, frame_of) is called by make_reel.py; segments = [(name, start_s, length_s), ...]."""
import json, math, os, wave
import numpy as np

SR = 44100
RNG = np.random.default_rng(11)


def t_axis(sec):
    return np.arange(int(sec * SR)) / SR


def env(n, attack=.004, decay=.12):
    t = np.arange(n) / SR
    a = np.clip(t / max(attack, 1e-4), 0, 1)
    return a * np.exp(-t / decay)


def noise(sec):
    return RNG.standard_normal(int(sec * SR))


def lowpass(x, k):
    """Moving average over k samples (a gentle low-pass)."""
    if k <= 1:
        return x
    c = np.cumsum(np.insert(x, 0, 0.0))
    y = (c[k:] - c[:-k]) / k
    return np.concatenate([y, np.zeros(len(x) - len(y))])


def highpass(x, k):
    return x - lowpass(x, k)


# ------------------------------------------------------------------ sound effects
def pop(freq=660, sec=.09):
    t = t_axis(sec)
    f = freq * (1 + .6 * np.exp(-t / .015))
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * env(len(t), .002, .03)


def blip(freq, sec=.16):
    t = t_axis(sec)
    w = np.sin(2 * np.pi * freq * t) + .25 * np.sin(2 * np.pi * 2 * freq * t) + .1 * np.sin(2 * np.pi * 3 * freq * t)
    return w * env(len(t), .003, .05) * .8


def whoosh(sec=.42, up=True):
    n = noise(sec)
    x = highpass(lowpass(n, 6), 60)
    t = t_axis(sec)
    shape = np.sin(np.pi * np.clip(t / sec, 0, 1)) ** 2
    return x * shape * .35


def crunch(soft=False):
    out = np.zeros(int(.16 * SR))
    for _ in range(3 if soft else 5):
        at = int(RNG.uniform(0, .11) * SR)
        b = highpass(noise(.018), 3 if soft else 2) * env(int(.018 * SR), .0005, .006)
        out[at:at + len(b)] += b * RNG.uniform(.5, 1)
    return out * (.35 if soft else .6)


def boing(sec=.22):
    t = t_axis(sec)
    f = 280 + 420 * (t / sec) + 25 * np.sin(2 * np.pi * 18 * t)
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * env(len(t), .005, .09) * .5


def thump():
    t = t_axis(.09)
    f = 140 * np.exp(-t / .05)
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * env(len(t), .001, .03) * .7


def swipe():
    x = highpass(noise(.13), 2)
    t = t_axis(.13)
    return x * np.sin(np.pi * t / .13) ** 3 * .3


def bonk(freq=520):
    t = t_axis(.16)
    f = freq * (1 + .15 * np.exp(-t / .02))
    ph = 2 * np.pi * np.cumsum(f) / SR
    return (np.sin(ph) + .35 * np.sin(2 * ph)) * env(len(t), .001, .05) * .55


def squeak():
    t = t_axis(.1)
    f = 2100 + 700 * np.sin(np.pi * t / .1) + 60 * np.sin(2 * np.pi * 40 * t)
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.sin(np.pi * t / .1) * .18


def flutter():
    t = t_axis(.22)
    x = highpass(noise(.22), 4) * (.5 + .5 * np.sin(2 * np.pi * 34 * t)) * np.exp(-t / .09) * .3
    bell = np.sin(2 * np.pi * 1760 * t) * env(len(t), .001, .08) * .2
    return x + bell


def scratch():
    x = lowpass(highpass(noise(.16), 3), 2)
    t = t_axis(.16)
    return x * np.sin(np.pi * t / .16) ** 2 * .22


def tick():
    t = t_axis(.03)
    return np.sin(2 * np.pi * 900 * t) * env(len(t), .001, .008) * .25


def step():
    x = lowpass(noise(.04), 12)
    return x * env(len(x), .001, .012) * .5


def chime(base=1046.5):
    out = np.zeros(int(1.4 * SR))
    for n, m in enumerate([1, 1.26, 1.5, 2]):
        t = t_axis(1.0)
        w = (np.sin(2 * np.pi * base * m * t) + .3 * np.sin(2 * np.pi * base * m * 2.01 * t)) * env(len(t), .002, .35) * .3
        at = int(n * .09 * SR)
        out[at:at + len(w)] += w
    return out


def read_wav(path):
    with wave.open(path) as w:
        d = np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float64) / 32768
        if w.getnchannels() == 2:
            d = d.reshape(-1, 2).mean(axis=1)
        if w.getframerate() != SR:
            idx = np.arange(0, len(d), w.getframerate() / SR)
            d = np.interp(idx, np.arange(len(d)), d)
        return d


# ------------------------------------------------------------------ music (original, made here)
def music(total, bpm=100):
    beat = 60 / bpm
    out = np.zeros(int(total * SR) + SR)
    # C - Am - F - G, a common progression; notes as MIDI numbers.
    chords = [[60, 64, 67], [57, 60, 64], [53, 57, 60], [55, 59, 62]]
    bass = [48, 45, 41, 43]
    # A short tune over the progression (two bars a chord, 8 eighth notes per bar; 0 = rest).
    tune = [72, 0, 76, 79, 76, 0, 74, 72,   74, 0, 72, 69, 67, 0, 0, 0,
            69, 0, 72, 76, 74, 0, 72, 69,   72, 0, 69, 67, 64, 0, 0, 0,
            65, 0, 69, 72, 74, 0, 72, 69,   72, 0, 74, 76, 77, 0, 76, 0,
            74, 0, 71, 74, 79, 0, 77, 74,   76, 0, 74, 72, 74, 0, 0, 0]

    def hz(m):
        return 440 * 2 ** ((m - 69) / 12)

    def pluck(m, sec, vol, decay):
        t = t_axis(sec)
        f = hz(m)
        w = np.sin(2 * np.pi * f * t) + .3 * np.sin(2 * np.pi * 2 * f * t) + .08 * np.sin(2 * np.pi * 3 * f * t)
        return w * env(len(t), .004, decay) * vol

    eighth = beat / 2
    bars = int(total / (beat * 4)) + 2
    for bar in range(bars):
        ci = (bar // 2) % 4
        t0 = bar * beat * 4
        # music-box arpeggio in eighths
        arp = chords[ci] + [chords[ci][1] + 12, chords[ci][2] + 12, chords[ci][1] + 12, chords[ci][0] + 12, chords[ci][1]]
        for k in range(8):
            put(out, pluck(arp[k] + 12, .5, .07, .18), t0 + k * eighth)
        # soft bass on beats 1 and 3
        for k in (0, 2):
            put(out, pluck(bass[ci], .9, .16, .35), t0 + k * beat)
        # shaker on off-beats
        for k in range(4):
            sh = highpass(noise(.05), 2) * env(int(.05 * SR), .002, .015) * .05
            put(out, sh, t0 + k * beat + eighth)
        # the tune, from the second bar on
        if bar >= 1:
            for k in range(8):
                m = tune[((bar - 1) % 8) * 8 + k]
                if m:
                    put(out, pluck(m, .45, .11, .16), t0 + k * eighth)
    out = out[:int(total * SR)]
    fade = np.ones(len(out))
    fi, fo = int(.6 * SR), int(1.8 * SR)
    fade[:fi] = np.linspace(0, 1, fi)
    fade[-fo:] = np.linspace(1, 0, fo)
    return out * fade


# ------------------------------------------------------------------ mixing
def put(buf, snd, at, gain=1.0):
    i = int(at * SR)
    if i >= len(buf) or i + len(snd) <= 0:
        return
    j = min(len(buf), i + len(snd))
    buf[max(0, i):j] += snd[max(0, -i):j - i] * gain


def events_sfx(sfx, path, start, length, width, offset=0.0):
    """Sounds for what the cats did in a simulation, from its events log (one JSON line per 30 fps frame).
    The log is read from <offset> seconds on, for <length> seconds, and placed at <start> in the clip.
    sfx(sound, at, gain, pan) mixes one sound in; width is the scene's width in DIP (for left/right panning)."""
    ev = [json.loads(x) for x in open(path)]
    prev = {}
    hits = 0
    toys = {}
    squeak_at = -9
    for e in ev:
        t = e['f'] / 30 - offset
        if t >= length:
            break
        at = start + t
        quiet = t < 0                       # before the shown part: only remember the state
        if e['hits'] > hits and not quiet:
            sfx(flutter(), at, .9)
        hits = e['hits']
        for c in e['cats']:
            pan = (c['x'] / width - .5) * .8
            p = prev.get(c['id'])
            if p and not quiet:
                if c['air'] and not p['air']: sfx(boing(), at, .55, pan)
                if p['air'] and not c['air']: sfx(thump(), at, .6, pan)
                if (c['anim'], c['i']) != (p['anim'], p['i']):
                    if c['anim'] == 'eat' and c['st'] == 'Eat' and c['i'] in (0, 2, 4): sfx(crunch(), at, .7, pan)
                    elif c['anim'] == 'eat' and c['st'] == 'Eat' and c['i'] in (1, 3, 5, 7): sfx(crunch(True), at, .5, pan)
                    elif c['anim'] == 'eat' and c['st'] == 'Nibble' and c['i'] in (0, 2, 4): sfx(crunch(True), at, .6, pan)
                    elif c['anim'] == 'bat' and c['i'] == 0: sfx(swipe(), at, .7, pan)
                    elif c['st'] == 'Scratch': sfx(scratch(), at, .8, pan)
                    elif c['anim'] in ('walk', 'run') and c['i'] in (0, 4) and c['st'] != 'Play': sfx(step(), at, .35, pan)
            prev[c['id']] = c
        for y in e['toys']:
            q = toys.get(y['id'])
            pan = (y['x'] / width - .5) * .8
            if quiet:
                pass
            elif q is None:
                sfx(pop(880), at, .5, pan)
            elif y['kind'] == 'Ball':
                if q['vy'] > 40 and y['vy'] <= 0: sfx(bonk(560), at, .8, pan)
                elif abs(y['vx'] - q['vx']) > 90: sfx(bonk(380), at, .55, pan)
            elif y['kind'] == 'Mouse':
                if abs(y['vx']) > 15 and at - squeak_at > .55:
                    sfx(squeak(), at, .8, pan); squeak_at = at
            toys[y['id']] = y


def build(segments, reel_dir, out_wav, frame_of):
    total = segments[-1][1] + segments[-1][2]
    L = np.zeros(int(total * SR) + SR)
    R = np.zeros_like(L)

    def sfx(snd, at, gain=1.0, pan=0.0):
        put(L, snd, at, gain * math.cos((pan + 1) * math.pi / 4) * 1.41)
        put(R, snd, at, gain * math.sin((pan + 1) * math.pi / 4) * 1.41)

    meow = read_wav(os.path.join(reel_dir, 'meow.wav'))
    meow_s = read_wav(os.path.join(reel_dir, 'meow-small.wav'))
    purr = read_wav(os.path.join(reel_dir, 'purr.wav'))

    def purr_bed(start, length, gain):
        reps = int(length / (len(purr) / SR)) + 1
        p = np.tile(purr, reps)[:int(length * SR)]
        f = np.ones(len(p)); k = min(len(p) // 3, int(.5 * SR))
        f[:k] = np.linspace(0, 1, k); f[-k:] = np.linspace(1, 0, k)
        sfx(p * f, start, gain)

    seg = {name: (start, length) for name, start, length in segments}
    pent = [523.3, 587.3, 659.3, 784.0, 880.0, 1046.5, 1174.7, 1318.5]

    for name, start, _ in segments[1:]:
        sfx(whoosh(), start - .12, .9)

    # intro: a meow and soft steps for the big walking cat
    s0, l0 = seg['intro']
    sfx(meow, s0 + .45, .55)
    last = None
    for k in range(int(l0 * 30)):
        i = frame_of('walk', k / 30)
        if i != last and i in (0, 4): sfx(step(), s0 + k / 30, .5)
        last = i

    # colours: a rising blip on every colour change
    s, l = seg['colors']
    n = 17
    for i in range(n):
        sfx(blip(pent[i % len(pent)] * (1 if i < 8 else 1.122)), s + i * l / n + .02, .4)

    # poses: a pop for each card, crunches for the eating card, a swipe for the batting card
    s, l = seg['poses']
    for k in range(9):
        sfx(pop(520 + 60 * k), s + .25 + k * .08, .5)
    last = {}
    for k in range(int(l * 30)):
        tt = k / 30
        for anim, n0 in (('eat', 7), ('bat', 6)):
            i = frame_of(anim, max(0, tt - n0 * .08))
            if last.get(anim) != i:
                if anim == 'eat' and i in (0, 2, 4): sfx(crunch(), s + tt, .45, .1)
                if anim == 'bat' and i == 0 and tt > .3: sfx(swipe(), s + tt, .6, -.4)
            last[anim] = i

    def from_events(path, start, length, width):
        events_sfx(sfx, path, start, length, width)

    s, l = seg['eat']
    from_events(os.path.join(reel_dir, 'eat-events.jsonl'), s, l, 360)
    purr_bed(s + 2.2, l - 2.4, .22)
    sfx(meow_s, s + l - 1.3, .35, .4)

    s, l = seg['room']
    from_events(os.path.join(reel_dir, 'events.jsonl'), s, l, 540)
    purr_bed(s + 4.5, 3.5, .12)
    sfx(chime(1318.5), s + 8.0, .35)          # the feather wand comes out

    s, l = seg['outro']
    for k in range(0, 18, 2):
        sfx(tick(), s + .1 + k * .03, .8)
    sfx(chime(), s + .45, .8)
    sfx(meow_s, s + 2.1, .5)

    m = music(total)
    L[:len(m)] += m * .55
    R[:len(m)] += m * .55
    mix = np.stack([L, R], axis=1)[:int(total * SR)]
    mix = np.tanh(mix * 1.1)
    mix *= .89 / max(1e-6, np.abs(mix).max())
    pcm = (mix * 32767).astype(np.int16)
    with wave.open(out_wav, 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes(pcm.tobytes())
