"""Cuts the clip of the snowy night in the harbour town and makes its sound: a slow tune of our own (every cut falls on a beat), the wind and the
water, and what the cats do, from the films' logs. All of it is made here; only the purr comes from the engine's own SoundSynth.
Usage: python3 make_night.py <folder with <shot>.mp4 and <shot>.jsonl from CatPet.Snapshots --night> <purr.wav> <outDir> [name]
Writes <name>.mp4 (with music) and <name>-sounds.mp4 (only what one would hear there, for putting a song under it in the app)."""
import json, os, subprocess, sys, wave
import numpy as np
from scipy.signal import butter, fftconvolve, sosfilt

SR, FPS, BEAT = 44100, 30, 60 / 90
CUT = [('dusk', 8), ('close', 6), ('wide', 10), ('turn', 10), ('late', 12)]        # the shots and how many beats they last
RNG = np.random.default_rng(25)
STARTS = dict(zip([n for n, _ in CUT], np.cumsum([0] + [b for _, b in CUT]) * BEAT))
TOTAL = sum(b for _, b in CUT) * BEAT


def axis(sec): return np.arange(int(sec * SR)) / SR
def hz(m): return 440 * 2 ** ((m - 69) / 12)
def hiss(sec): return RNG.standard_normal(int(sec * SR))
def band(x, low, high, order=2):
    if low and high: return sosfilt(butter(order, [low, high], 'band', fs=SR, output='sos'), x)
    return sosfilt(butter(order, low or high, 'high' if low else 'low', fs=SR, output='sos'), x)


class Mix:
    """A stereo track; sounds are put in at a time (s), with a loudness and a side (-1..1)."""
    def __init__(self): self.b = np.zeros((2, int((TOTAL + 4) * SR)))

    def put(self, x, at, gain=1.0, pan=0.0):
        x = np.atleast_2d(x); i = int(at * SR); n = min(x.shape[1], self.b.shape[1] - i)
        if n <= 0 or i < 0: return
        a = (min(1, max(-1, pan)) + 1) * np.pi / 4
        for ch, g in ((0, np.cos(a) * 1.414), (1, np.sin(a) * 1.414)): self.b[ch, i:i + n] += x[min(ch, len(x) - 1), :n] * g * gain


def room(track, wet, sec=1.3, high=4200):
    """The air around it: what is played comes back softly from all sides."""
    t = axis(sec); out = track.b.copy()
    for ch in (0, 1):
        ir = band(hiss(sec), 180, high) * np.exp(-t / (sec / 4.6)); ir[:int(.012 * SR)] = 0; ir /= np.sqrt((ir ** 2).sum())
        out[ch] += fftconvolve(track.b[ch], ir)[:out.shape[1]] * wet
    return out


# ------------------------------------------------------------------ the instruments

def epiano(m, sec, vel=1.0):
    """An electric piano: a tine and a tone bar."""
    t, f = axis(sec + .25), hz(m)
    bell = np.exp(-t / .055) * np.sin(2 * np.pi * f * 7.01 * t) * .10 * vel
    x = np.sin(2 * np.pi * f * t + (1.15 * vel * np.exp(-t / .3) + .16) * np.sin(2 * np.pi * f * 1.0008 * t)) + bell
    x *= (1 - np.exp(-t / .004)) * np.exp(-t / (2.3 * (60 / m) ** 1.5)) * np.clip((sec + .25 - t) / .25, 0, 1)
    side = .22 * np.sin(2 * np.pi * 1.9 * t + m)
    return np.stack([x * (1 + side), x * (1 - side)]) * vel


def felt(m, sec, vel=1.0):
    """A piano with felt between hammers and strings: soft, a little uneven, one hears it being played."""
    t, f = axis(sec + .9), hz(m); x = np.zeros(len(t))
    for k in range(1, 10):
        fk = f * k * np.sqrt(1 + .0005 * k * k)
        if fk > 9000: break
        a = k ** -1.55 * np.exp(-(k - 1) * f / (1500 + 900 * vel)); long = 1.7 * (330 / f) ** .5 / (1 + .55 * (k - 1))
        for d in (-.0005, .0004): x += a * np.sin(2 * np.pi * fk * (1 + d) * t + RNG.uniform(0, 6.3)) * (np.exp(-t / long) * .75 + np.exp(-t / (long * .22)) * .4)
    x *= (1 - np.exp(-t / .0035)) * np.clip((sec + .9 - t) / .8, 0, 1)
    knock = band(hiss(.05), 120, 900) * np.exp(-axis(.05) / .009) * .16; x[:len(knock)] += knock
    return x * vel * .5


def bass(m, sec, vel=1.0):
    t, f = axis(sec + .06), hz(m); x = np.sin(2 * np.pi * f * t) + .35 * np.sin(4 * np.pi * f * t) * np.exp(-t / .2)
    return np.tanh(x * 1.4) * (1 - np.exp(-t / .006)) * np.exp(-t / .75) * np.clip((sec + .06 - t) / .06, 0, 1) * vel


def kick(): t = axis(.24); return np.sin(2 * np.pi * np.cumsum(48 + 85 * np.exp(-t / .022)) / SR) * np.exp(-t / .085)
def brush(): t = axis(.2); return band(hiss(.2), 900, 5200) * np.exp(-t / .045) * .55 + np.sin(2 * np.pi * 186 * t) * np.exp(-t / .03) * .5
def hat(long=False): t = axis(.12); return band(hiss(.12), 6500, None) * np.exp(-t / (.05 if long else .016)) * .5


CHORDS = {  # what the right hand holds, and the bass below it
    'F': ([57, 60, 64, 67], 41), 'Dm': ([53, 57, 60, 64], 38), 'Bb': ([53, 57, 58, 62], 46), 'C': ([55, 58, 62, 65], 36), 'Am': ([55, 57, 60, 64], 45), 'Gm': ([53, 58, 62, 69], 43),
    'C13': ([52, 58, 62, 69], 48), 'Bbm': ([53, 58, 61, 67], 46)}
SONG = [('F', 0, 4), ('Dm', 4, 4), ('Bb', 8, 4), ('C', 12, 4), ('F', 16, 4), ('Dm', 20, 4), ('Bb', 24, 4), ('Am', 28, 4), ('Gm', 32, 2), ('C13', 34, 2), ('F', 36, 4), ('Bb', 40, 1), ('Bbm', 41, 1)]
TUNE = [(0, 72, 1.5), (1.5, 69, .5), (2, 67, 1), (3, 69, 1), (4, 65, 1.5), (5.5, 67, .5), (6, 69, 1.5), (7.5, 72, .5),
        (8, 74, 1), (9, 72, .5), (9.5, 69, .5), (10, 77, 1.5), (11.5, 76, .5), (12, 74, 1), (13, 72, .5), (13.5, 67, .5),
        (14, 70, 1), (15, 72, 1), (16, 69, .75), (16.75, 72, .75), (17.5, 76, .5), (18, 74, 1), (19, 72, 1), (20, 77, 1), (21, 76, .5), (21.5, 74, .5), (22, 69, 1), (23, 72, .5), (23.5, 74, .5),
        (24, 74, 2), (26, 77, 1), (27, 76, .5), (27.5, 74, .5), (28, 72, 2), (30, 67, 1), (31, 69, 1), (32, 70, 1), (33, 69, .5), (33.5, 67, .5),
        (34, 64, 1), (35, 67, 1), (36, 69, 2), (38, 72, 1.5), (39.5, 69, .5), (40, 65, 1), (41, 67, 1)]


def music():
    keys, low, drums = Mix(), Mix(), Mix()
    late = lambda spread=.007: abs(RNG.normal(0, spread))                                   # nobody plays exactly on the beat
    swing = lambda b: b + (.075 if abs(b % 1 - .5) < .01 else 0)
    for name, at, beats in SONG:
        notes, root = CHORDS[name]; busy = 8 <= at < 34
        for hit, vel in [(0, .8 if busy else .62)] + ([(2.5, .5)] if busy and beats == 4 else []):
            for i, m in enumerate(notes): keys.put(epiano(m, (beats - hit if hit or not busy or beats < 4 else 2.3) * BEAT, vel * RNG.uniform(.86, 1.06)), swing(at + hit) * BEAT + i * (.011 if busy else .03) + late(), .115)
        if busy or at >= 34:
            for hit, long, up, vel in ([(0, 1.3, 0, 1), (1.5, .8, 0, .7), (2.5, 1.1, 7 if root < 43 else -5, .75)] if busy and beats == 4 else [(0, beats * .95, 0, .75)]): low.put(bass(root + up, long * BEAT, vel), swing(at + hit) * BEAT + late(.004), .21)
    for at, m, long in TUNE: keys.put(felt(m, long * BEAT, RNG.uniform(.62, .9) * (1 if at % 1 == 0 else .82)), swing(at) * BEAT + late(.010), .36, .12)
    # The last chord, one note after the other, and it rings until the end.
    for i, m in enumerate((41, 53, 57, 60, 64, 67, 72, 76)): keys.put(felt(m, 2.3, .72 - .03 * i), 42 * BEAT + i * .055, .32, (i - 3.5) * .06)
    for b in np.arange(8, 34, .5):
        bar, soft = (b - 8) % 4, .6 if b >= 24 else 1
        if bar in (0, 2.5) or (bar == 1.5 and b < 24): drums.put(kick(), swing(b) * BEAT + late(.003), (.42 if bar == 0 else .3) * soft)
        if bar in (1, 3) and b < 33: drums.put(brush(), b * BEAT + .012 + late(.004), .15 * soft, .05)
        drums.put(hat(bar == 3.5), swing(b) * BEAT + late(.005), RNG.uniform(.05, .1) * (1.25 if b % 1 else .8) * soft, .25)
    out = room(keys, .34) + room(low, .05) + room(drums, .16, .5)
    # Worn a little, like a tape that was played often: it wavers, and there is dust on it.
    t = np.arange(out.shape[1]) / SR; bend = (np.sin(2 * np.pi * .55 * t) * .00055 + np.sin(2 * np.pi * 5.3 * t) * .00006) * SR
    out = np.stack([np.interp(np.arange(out.shape[1]) + bend, np.arange(out.shape[1]), ch) for ch in out])
    dust = np.zeros(out.shape[1]); at = RNG.integers(0, len(dust) - 200, int(7 * TOTAL)); dust[at] = RNG.exponential(.05, len(at)) * RNG.choice([-1, 1], len(at))
    out += band(dust, 900, 6000) * .5 + band(RNG.standard_normal(out.shape[1]), 400, 5000) * .0011
    return np.tanh(np.stack([band(ch, None, 9000, 1) for ch in out]) * 1.25) * .86


# ------------------------------------------------------------------ what one hears there

def snow_step(weight=1.0):
    """A paw in fresh snow: it creaks a little and gives way."""
    n = int(.13 * SR); x = np.zeros(n)
    for _ in range(int(16 + 10 * weight)):
        i = int(min(.1, RNG.exponential(.028)) * SR); g = band(hiss(.012), RNG.uniform(500, 1100), RNG.uniform(1800, 4200)) * np.exp(-axis(.012) / .0028); m = min(len(g), n - i); x[i:i + m] += g[:m] * RNG.uniform(.3, 1) * np.exp(-i / SR / .06)
    t = axis(.13); return x * .55 + np.sin(2 * np.pi * np.cumsum(70 + 60 * np.exp(-t / .02)) / SR) * np.exp(-t / .032) * .55 * weight


def push(): t = axis(.12); return band(hiss(.12), 300, 2200) * np.sin(np.pi * t / .12) ** 2 * .35
def swish(sec=.16, low=900, high=4200): t = axis(sec); return band(hiss(sec), low, high) * np.sin(np.pi * t / sec) ** 3 * .4


def trill(pitch=1.0):
    """The small rolled sound a cat makes when it greets somebody it likes."""
    t = axis(.34); f = pitch * (330 + 300 * (t / .34) ** 1.4); ph = 2 * np.pi * np.cumsum(f) / SR
    x = sum(np.sin(k * ph) * k ** -.9 for k in range(1, 9)) * (.55 + .45 * np.sin(2 * np.pi * 27 * t)) * np.sin(np.pi * np.clip(t / .34, 0, 1)) ** .7
    return band(x, 480, 2300) * .3


def bell(m=77):
    """The small bell of the pagoda strikes midnight, far away."""
    t = axis(3.4); f = hz(m); return sum(a * np.sin(2 * np.pi * f * r * t) * np.exp(-t / d) for r, a, d in ((.5, .35, 1.6), (1, 1, 1.2), (1.19, .45, .9), (1.5, .3, .7), (2.0, .4, .6), (2.74, .22, .35), (3.76, .1, .2))) * .3


def scene(folder, purr):
    near, far = Mix(), Mix()
    n = far.b.shape[1]; t = np.arange(n) / SR
    # Wind in the wires and water at the pier, never twice the same.
    slow = lambda every, seed: np.interp(t, np.arange(0, t[-1] + every * 2, every), np.random.default_rng(seed).uniform(0, 1, int(t[-1] / every) + 3))
    for ch in (0, 1):
        x = RNG.standard_normal(n); far.b[ch] += band(x, 160, 620) * (.25 + .75 * slow(1.7, 3 + ch)) * .075 + band(x, 900, 1500, 1) * slow(2.3, 9) ** 2 * .012
        far.b[ch] += band(RNG.standard_normal(n), 220, 1500) * slow(.9, 21 + ch) ** 3 * .07
    for name, _ in CUT:
        rows = [json.loads(r) for r in open(os.path.join(folder, name + '.jsonl'))]; start = STARTS[name]; frames = int(round(dict(CUT)[name] * BEAT * FPS)); before = {}
        for r in rows[:frames]:
            at = start + r['f'] / FPS
            for c in r['cats']:
                p = before.get(c['id']); before[c['id']] = c; pan = (c['x'] / 1080 - .5) * 1.1; seen = -80 < c['x'] < 1160 and -260 < c['y'] < 1960; big = 1 if c['id'] == 1 else .8
                if not p or not seen: continue
                if c['air'] and not p['air']: near.put(push(), at, .5 * big, pan)
                elif p['air'] and not c['air']: near.put(snow_step(big), at, .78, pan)
                elif (c['anim'], c['i']) != (p['anim'], p['i']):
                    if c['anim'] == 'bat' and c['i'] in (0, 2): near.put(swish(), at, .42, pan)
                    elif c['anim'] in ('walk', 'run') and c['i'] % (4 if c['anim'] == 'walk' else 3) == 0: near.put(snow_step(.35), at, .34, pan)
                    elif c['anim'] == 'stretch' and c['i'] == 1: near.put(snow_step(.5), at, .4, pan)
    s = STARTS['turn']
    near.put(swish(.5, 500, 2600), s + .42, .5, .1)                                          # the page goes by
    near.put(trill(1.02), s + 4.0, .5, -.1); near.put(trill(1.25), STARTS['dusk'] + 4.55, .34, -.5)
    with wave.open(purr) as w: loop = np.frombuffer(w.readframes(w.getnframes()), np.int16) / 32768
    p = np.tile(loop, 3)[:int(2.55 * SR)] * np.clip(np.minimum(axis(2.55) / .35, (2.55 - axis(2.55)) / .5), 0, 1); near.put(p, s + 4.1, .75, -.1)
    p = np.tile(loop, 4)[:int(6.4 * SR)] * np.clip(np.minimum(axis(6.4) / 1.4, (6.4 - axis(6.4)) / 2.4), 0, 1); near.put(p, STARTS['late'] + 1.6, .26, .15)
    for i in (0, 1): far.put(bell(), STARTS['late'] + 5.2 + i * 1.7, .5 - .16 * i, .35)
    return room(near, .22, .7) + room(far, .5, 2.2, 3000)


def save(path, x):
    x = x[:, :int(TOTAL * SR)] * np.clip(np.minimum(np.arange(int(TOTAL * SR)) / SR / .05, (TOTAL - np.arange(int(TOTAL * SR)) / SR) / .7), 0, 1)
    x = np.clip(x / max(1, np.abs(x).max() / .97), -1, 1)
    with wave.open(path, 'wb') as w: w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes((x.T * 32767).astype('<i2').tobytes())


def main():
    folder, purr, out = sys.argv[1:4]; name = sys.argv[4] if len(sys.argv) > 4 else 'mewander-snow'; os.makedirs(out, exist_ok=True)
    around = scene(folder, purr); song = music()
    save(f'{out}/{name}.wav', song * .8 + around * .62); save(f'{out}/{name}-sounds.wav', around * 1.7)
    inputs = sum((['-i', f'{folder}/{n}.mp4'] for n, _ in CUT), [])
    parts = ''.join(f'[{i}:v]trim=end_frame={int(round(b * BEAT * FPS))},setpts=PTS-STARTPTS[v{i}];' for i, (_, b) in enumerate(CUT)) + ''.join(f'[v{i}]' for i in range(len(CUT))) + f'concat=n={len(CUT)}:v=1:a=0[v]'
    subprocess.run(['ffmpeg', '-v', 'error', '-y', *inputs, '-filter_complex', parts, '-map', '[v]', '-c:v', 'libx264', '-preset', 'slow', '-crf', '15', '-pix_fmt', 'yuv420p', '-r', str(FPS), f'{out}/{name}-silent.mp4'], check=True)
    for kind, loud in (('', -15), ('-sounds', -19)):
        # Only louder or quieter as a whole: what is soft stays soft.
        heard = subprocess.run(['ffmpeg', '-hide_banner', '-i', f'{out}/{name}{kind}.wav', '-af', 'loudnorm=print_format=json', '-f', 'null', '-'], capture_output=True, text=True).stderr
        gain = loud - float(json.loads(heard[heard.rindex('{'):heard.rindex('}') + 1])['input_i'])
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', f'{out}/{name}-silent.mp4', '-i', f'{out}/{name}{kind}.wav', '-af', f'volume={gain:.2f}dB,alimiter=limit=.82:attack=3:release=80:level=0', '-ar', '48000', '-c:v', 'copy', '-c:a', 'aac', '-b:a', '224k', '-movflags', '+faststart', '-shortest', f'{out}/{name}{kind}.mp4'], check=True)
    print(f'{TOTAL:.2f} s')


main()
