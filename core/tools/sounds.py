"""Makes the engine's sounds from physics: struck bars ring in their own tones, bubbles sing when they pinch off, blasts are pressure and rumble.
Nothing is recorded or downloaded, so every game may ship them. Usage: python3 core/tools/sounds.py [names]   Needs numpy and ffmpeg."""
import subprocess as sp
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
import numpy as np

RATE = 48000
out = Path(__file__).resolve().parents[1]/"sounds"
made = {}


def sound(*names, loud=.9, loop=False):
    """Register a function that makes one or several versions; each gets its own random stream."""
    def add(f):
        for i, n in enumerate(names):
            made[n] = (f, i, loud, loop)
        return f
    return add


def names(base, count):
    return [f"{base}_{i}" for i in range(count)]


# ---- building blocks
def t(seconds):
    return np.arange(int(seconds*RATE))/RATE


def noise(r, seconds):
    return r.standard_normal(int(seconds*RATE))


def band(x, low, high, slope=1.):
    """Keep a range of tones. The edges are soft, over the given number of octaves."""
    f = np.fft.rfftfreq(len(x), 1/RATE)
    f[0] = .1
    g = np.ones(len(f))
    if low:
        g /= 1+(low/f)**(4/slope)
    if high:
        g /= 1+(f/high)**(4/slope)
    return np.fft.irfft(np.fft.rfft(x)*g, len(x))


def tint(x, power):
    """Tilt the spectrum: -1 pink, -2 brown."""
    f = np.fft.rfftfreq(len(x), 1/RATE)
    f[0] = f[1]
    return unit(np.fft.irfft(np.fft.rfft(x)*(f/1000)**(power/2), len(x)))


def unit(x):
    return x/max(1e-9, np.sqrt(np.mean(x*x)))


def fade(x, attack, decay):
    s = t(len(x)/RATE)[:len(x)]
    return x*(1-np.exp(-s/max(1e-5, attack)))*np.exp(-s/decay)


def put(x, at, y, gain=1.):
    i = int(at*RATE)
    n = min(len(y), len(x)-i)
    if n > 0 and i >= 0:
        x[i:i+n] += y[:n]*gain


def ring(r, tones, seconds, spread=.02):
    """Something struck: its tones as (Hz, seconds to fade, loudness), each a little off so no two strikes are the same."""
    s, x = t(seconds), 0
    for hz, decay, gain in tones:
        x = x+np.sin(2*np.pi*hz*(1+r.normal(0, spread))*s+r.uniform(0, .6))*np.exp(-s/(decay*r.uniform(.8, 1.2)))*gain*r.uniform(.6, 1.2)
    return x*(1-np.exp(-s/.0004))


def grains(r, seconds, count, make, shape=lambda u: 1):
    """Many tiny sounds: a footfall on gravel, a fire, a stream."""
    x = np.zeros(int(seconds*RATE))
    for u in r.random(count):
        put(x, u*seconds*.96, make(), shape(u))
    return x


def tick(r, low, high, decay):
    """The smallest crunch: a few cycles of one tone and some noise."""
    hz = np.exp(r.uniform(np.log(low), np.log(high)))
    s = t(decay*7)
    return (np.sin(2*np.pi*hz*s)*.6+r.standard_normal(len(s))*.4)*np.exp(-s/decay)


def bubble(r, low, high):
    """A bubble that closes under water rings, and its tone climbs as it rises."""
    hz = np.exp(r.uniform(np.log(low), np.log(high)))
    decay = r.uniform(10, 26)/hz
    s = t(decay*6)
    return np.sin(2*np.pi*(hz*s+hz*r.uniform(.5, 3)*s*s/2/(decay*6)*.4))*np.exp(-s/decay)*(1-np.exp(-s/.0006))


def thud(hz, seconds, drop=.5):
    s = t(seconds*5)
    f = hz*(drop+(1-drop)*np.exp(-s/(seconds*.6)))
    return np.sin(2*np.pi*np.cumsum(f)/RATE)*np.exp(-s/seconds)*(1-np.exp(-s/.0015))


def space(r, x, seconds, wet, low=120, high=5000, gap=.012):
    """Echo of an open place, or of a room when short."""
    n = int(seconds*RATE*1.6)
    tail = band(noise(r, n/RATE), low, high)*np.exp(-t(n/RATE)[:n]/(seconds/3.4))
    tail = np.concatenate([np.zeros(int(gap*RATE)), tail])
    size = len(x)+len(tail)
    k = 1 << int(np.ceil(np.log2(size)))
    y = np.fft.irfft(np.fft.rfft(x, k)*np.fft.rfft(tail/np.sqrt(np.sum(tail**2)), k), k)[:size]
    y *= wet
    y[:len(x)] += x
    return y


def bend(x, hard=1.):
    return np.tanh(x*hard)/np.tanh(hard)


def around(x, seconds=.6):
    """Close a loop: the end fades into the start."""
    n = int(seconds*RATE)
    u = np.linspace(0, np.pi/2, n)
    y = x[:-n].copy()
    y[:n] = x[:n]*np.sin(u)+x[-n:]*np.cos(u)
    return y


# ---- steps: heel, then toe
def step(r, heel, toe, gap=.075, seconds=.42):
    x = np.zeros(int(seconds*RATE))
    put(x, .004, heel())
    put(x, gap*r.uniform(.8, 1.25), toe(), r.uniform(.45, .75))
    return x


def body(r, hz=95, gain=.8):
    return thud(hz*r.uniform(.9, 1.12), .022)*gain


@sound(*names("step_grass", 5), loud=.5)
def step_grass(r, i):
    def foot():
        n = int(r.integers(26, 44))
        x = grains(r, .16, n, lambda: tick(r, 1800, 7800, .0018), lambda u: (1-u)*r.uniform(.2, 1))
        x = x*.22+fade(band(noise(r, .16), 900, 5200), .012, .036)*.2
        put(x, 0, body(r, 95, .2))
        return x
    return step(r, foot, foot, .085)


@sound(*names("step_dirt", 5), loud=.55)
def step_dirt(r, i):
    def foot():
        x = grains(r, .12, int(r.integers(18, 30)), lambda: tick(r, 500, 3600, .0024), lambda u: (1-u)*r.uniform(.2, 1))*.22
        x += fade(band(noise(r, .12), 180, 1800), .003, .022)*.3
        put(x, 0, body(r, 100, .42))
        return x
    return step(r, foot, foot)


@sound(*names("step_gravel", 5), loud=.6)
def step_gravel(r, i):
    def foot():
        x = grains(r, .19, int(r.integers(70, 110)), lambda: tick(r, 1100, 6500, .0022), lambda u: (1-u)**.7*r.uniform(.1, 1)**2)
        put(x, 0, body(r, 100, .5))
        return x
    return step(r, foot, foot, .1, .5)


@sound(*names("step_stone", 5), loud=.5)
def step_stone(r, i):
    def foot():
        x = ring(r, [(1250, .006, .5), (2350, .0045, .45), (3900, .003, .35), (620, .009, .35)], .1, .07)
        put(x, 0, fade(band(noise(r, .06), 700, 5200), .0006, .0065), .5)
        put(x, 0, body(r, 130, .55))
        put(x, .012, fade(band(noise(r, .08), 1500, 7000), .01, .022), .07)
        return x
    return space(r, step(r, foot, foot, .07, .3), .16, .16)


@sound(*names("step_wood", 5), loud=.55)
def step_wood(r, i):
    def foot():
        x = ring(r, [(172, .05, .8), (318, .036, .55), (505, .024, .35), (845, .014, .28), (1430, .008, .2)], .28, .05)
        put(x, 0, fade(band(noise(r, .05), 500, 3600), .0006, .006), .4)
        return x
    return space(r, step(r, foot, foot, .08, .42), .12, .14)


@sound(*names("step_metal", 4), loud=.5)
def step_metal(r, i):
    def foot():
        x = ring(r, [(248, .09, .5), (590, .11, .4), (1012, .09, .34), (1670, .07, .28), (2590, .05, .22), (4100, .03, .15)], .5, .03)
        put(x, 0, fade(band(noise(r, .04), 900, 6500), .0004, .005), .5)
        return x
    return space(r, step(r, foot, foot, .08, .6), .3, .22)


@sound(*names("step_snow", 5), loud=.5)
def step_snow(r, i):
    def foot():
        s = .26
        squeak = band(noise(r, s), 900, 2900)*(.5+.5*np.sin(2*np.pi*np.cumsum(np.linspace(75, 130, int(s*RATE)))/RATE)**2)
        x = grains(r, s, 170, lambda: tick(r, 700, 4200, .0026), lambda u: np.sin(np.pi*min(1, u*1.4+.08))*r.uniform(.1, 1))*.15
        x += squeak*np.sin(np.pi*np.linspace(.04, 1, len(squeak)))**1.4*.3
        return x
    return step(r, foot, foot, .15, .62)


@sound(*names("step_sand", 4), loud=.42)
def step_sand(r, i):
    def foot():
        x = band(noise(r, .2), 400, 4200)
        return x*np.sin(np.pi*np.linspace(.03, 1, len(x))**.6)**2*.4+np.pad(body(r, 90, .15), (0, len(x)))[:len(x)]
    return step(r, foot, foot, .11, .5)


@sound(*names("step_water", 5), loud=.6)
def step_water(r, i):
    s = .62
    x = fade(band(noise(r, s), 500, 6500), .006, .07)*.42
    x += grains(r, s, 46, lambda: bubble(r, 420, 2300), lambda u: (1-u)**1.2*r.uniform(.1, 1))*.45
    put(x, .05, fade(band(noise(r, .4), 1500, 9000), .03, .09), .14)
    put(x, 0, thud(120, .03), .3)
    return x


# ---- things that hit and break
@sound(*names("hit_wood", 4), loud=.8)
def hit_wood(r, i):
    x = ring(r, [(142, .07, .8), (274, .06, .75), (468, .042, .6), (790, .026, .45), (1280, .014, .35), (2150, .008, .25)], .5, .08)
    put(x, 0, fade(band(noise(r, .1), 400, 5200), .0004, .008), .8)
    return space(r, x, .25, .16)


@sound(*names("hit_stone", 4), loud=.8)
def hit_stone(r, i):
    x = ring(r, [(410, .016, .5), (980, .012, .55), (1890, .009, .5), (3240, .006, .4), (5150, .004, .3)], .5, .09)
    put(x, 0, fade(band(noise(r, .1), 300, 7000), .0003, .012), .9)
    put(x, 0, thud(105, .035), .9)
    put(x, .02, grains(r, .3, 26, lambda: tick(r, 1200, 5200, .003), lambda u: (1-u)**2*r.uniform(.1, 1)), .3)
    return space(r, x, .3, .16)


@sound(*names("hit_metal", 4), loud=.8)
def hit_metal(r, i):
    base = r.uniform(240, 420)
    x = ring(r, [(base*k, d, g) for k, d, g in ((1, .28, .5), (1.72, .32, .5), (2.58, .26, .45), (3.93, .2, .4), (5.4, .15, .33), (7.9, .09, .25), (11.2, .05, .18))], 2., .015)
    put(x, 0, fade(band(noise(r, .1), 700, 9000), .0003, .007), 1.1)
    put(x, 0, thud(110, .03), .8)
    return space(r, x, .4, .18)


@sound(*names("hit_soft", 4), loud=.75)
def hit_soft(r, i):
    x = np.zeros(int(.3*RATE))
    put(x, 0, thud(r.uniform(85, 110), .045), 1)
    put(x, 0, fade(band(noise(r, .2), 90, 1100), .001, .024), .55)
    put(x, .002, fade(band(noise(r, .1), 1200, 4500), .001, .007), .22)
    return x


@sound(*names("splash", 3), loud=.85)
def splash(r, i):
    s = 1.7
    x = fade(band(noise(r, s), 250, 6000), .008, .16)*.6
    put(x, .1, fade(band(noise(r, 1.2), 1800, 9000), .09, .24), .2)
    x += grains(r, s, 150, lambda: bubble(r, 180, 1900), lambda u: (1-u)**2*r.uniform(.1, 1))*.42
    put(x, 0, thud(75, .07), .9)
    return x


@sound(*names("break_wood", 3), loud=.9)
def break_wood(r, i):
    x = np.zeros(int(1.3*RATE))
    for k in range(int(r.integers(5, 9))):
        at = 0 if k == 0 else r.uniform(.01, .28)
        put(x, at, fade(band(noise(r, .12), 500, 7500), .0002, r.uniform(.004, .014)), r.uniform(.5, 1.3))
        put(x, at, ring(r, [(r.uniform(180, 420), .05, .7), (r.uniform(500, 900), .03, .6), (r.uniform(1000, 2200), .015, .4)], .3, .1), .6)
    for k in range(9):
        put(x, r.uniform(.2, .85), ring(r, [(r.uniform(320, 900), .03, .5), (r.uniform(900, 2400), .015, .4)], .2, .1), r.uniform(.05, .3))
    return space(r, x, .35, .16)


@sound(*names("break_glass", 3), loud=.8)
def break_glass(r, i):
    x = np.zeros(int(1.6*RATE))
    put(x, 0, fade(band(noise(r, .3), 1800, 14000), .0003, .03), .9)
    for k in range(70):
        u = r.random()**1.6
        hz = np.exp(r.uniform(np.log(2300), np.log(9500)))
        put(x, u*1.1, ring(r, [(hz, r.uniform(.015, .09), .5), (hz*1.63, .02, .3), (hz*2.4, .012, .2)], .5, .05), (1-u)**1.4*r.uniform(.05, .4))
    return space(r, x, .4, .14)


@sound(*names("break_stone", 3), loud=.95)
def break_stone(r, i):
    s = 2.1
    x = fade(tint(noise(r, s), -1.4), .002, .16)*.9
    put(x, 0, thud(62, .13), 1.4)
    for k in range(60):
        u = r.random()**1.5
        put(x, u*1.6, ring(r, [(r.uniform(140, 700), .02, .7), (r.uniform(800, 2600), .008, .5)], .12, .1)+0, (1-u)**1.5*r.uniform(.1, .7))
    x += grains(r, s, 260, lambda: tick(r, 500, 4200, .003), lambda u: (1-u)**2*r.uniform(0, 1)**2)*.35
    return space(r, x, .6, .16)


# ---- weapons and blasts
def shot(r, crack, bang, low, decay, tail, wet):
    x = np.zeros(int(.5*RATE))
    put(x, 0, fade(band(noise(r, .3), 900, 12000), .0001, crack), 1.5)
    put(x, .0008, fade(band(noise(r, .4), 180, 3800), .0004, bang), 1.3)
    put(x, 0, thud(low, decay, .35), 1.6)
    return space(r, bend(x, 2.4), tail, wet, 90, 3200, .03)


@sound(*names("shot_rifle", 4), loud=.95)
def shot_rifle(r, i):
    x = shot(r, .011, .045, 150, .055, 1.5, .5)
    put(x, .07, ring(r, [(2150, .01, .3), (3400, .008, .3), (5200, .005, .2)], .1, .05), .22) # the bolt
    return x


@sound(*names("shot_pistol", 3), loud=.9)
def shot_pistol(r, i):
    return shot(r, .009, .03, 190, .04, 1.1, .4)


@sound(*names("shot_shotgun", 3), loud=1)
def shot_shotgun(r, i):
    return shot(r, .02, .09, 98, .1, 1.8, .6)


@sound("reload", loud=.55)
def reload(r, i):
    x = np.zeros(int(1.25*RATE))
    def click(at, hz, gain, slide=0):
        if slide:
            put(x, at-slide, band(noise(r, slide), 1800, 7000)*np.linspace(.1, 1, int(slide*RATE))**2, .07*gain)
        put(x, at, fade(band(noise(r, .05), 1200, 9000), .0002, .004), gain)
        put(x, at, ring(r, [(hz, .018, .5), (hz*1.9, .012, .4), (hz*3.1, .007, .3)], .15, .04), gain)
    click(.03, 900, .5)
    click(.42, 620, .75, .12)
    click(.49, 1100, .5)
    click(.86, 760, .7, .08)
    click(.97, 980, 1, .05)
    return space(r, x, .2, .12)


@sound(*names("ricochet", 3), loud=.6)
def ricochet(r, i):
    s = t(.8)
    hz = r.uniform(2300, 3600)*np.exp(-s*r.uniform(.8, 1.7))
    x = np.sin(2*np.pi*np.cumsum(hz)/RATE+3*np.sin(2*np.pi*31*s))*np.exp(-s/.2)*.5
    put(x, 0, fade(band(noise(r, .1), 1500, 11000), .0002, .006), 1.2)
    return space(r, x, .7, .25)


def blast(r, seconds, low, dark):
    s = t(seconds)
    x = np.zeros(len(s))
    white = noise(r, seconds)
    # The hiss dies first and the rumble last.
    for top, decay, gain in ((9000/dark, .05, .8), (3500/dark, .16, 1), (1200, .42, 1.1), (380, .9, 1.3), (130, 1.5, 1.3)):
        x += fade(unit(band(white, top*.35, top)), .0015, decay)*gain
    put(x, 0, thud(low, .32, .3), 3)
    x *= 1+.35*unit(band(noise(r, seconds), 0, 14))
    x += grains(r, seconds, 130, lambda: tick(r, 350, 3200, .005), lambda u: (1-u)**2*u**.4*r.uniform(0, 1)**2)*1.1
    return bend(x*.55, 1.6)


@sound(*names("boom", 3), loud=1)
def boom(r, i):
    return space(r, blast(r, 3.2, 74, 1), 2.4, .35, 50, 1600, .05)


@sound(*names("boom_far", 2), loud=.8)
def boom_far(r, i):
    return space(r, band(blast(r, 3.6, 58, 3), 25, 420), 3.4, .7, 35, 500, .12)


@sound(*names("boom_small", 3), loud=.95)
def boom_small(r, i):
    return space(r, blast(r, 1.6, 105, .8)*np.exp(-t(1.6)/.6), 1.2, .3, 70, 2600, .03)


@sound(*names("whoosh", 4), loud=.5)
def whoosh(r, i):
    s = r.uniform(.28, .42)
    n = noise(r, s)
    u = np.linspace(0, 1, len(n))
    a = band(n, 350, 1300)*np.exp(-((u-.42)/.2)**2)
    b = band(n, 1100, 4200)*np.exp(-((u-.5)/.13)**2)
    return a+b*.8


# ---- fire, water, air and life
@sound("fire", loud=.5, loop=True)
def fire(r, i):
    s = 9.
    x = tint(noise(r, s), -1.9)*(1+.35*unit(band(noise(r, s), 0, 5)))*.32
    x = band(x, 40, 900)+band(noise(r, s), 900, 5200)*(1+.6*unit(band(noise(r, s), 0, 9)))*.018
    x += grains(r, s, 190, lambda: tick(r, 900, 5200, r.uniform(.0008, .0035)), lambda u: r.random()**4*1.7)
    x += grains(r, s, 26, lambda: tick(r, 400, 1500, r.uniform(.004, .009)), lambda u: r.random()**2*1.1)
    return around(x)


@sound("stream", loud=.42, loop=True)
def stream(r, i):
    s = 11.
    x = grains(r, s, 6200, lambda: bubble(r, 380, 3400), lambda u: r.random()**3)*.5
    x += grains(r, s, 700, lambda: bubble(r, 170, 520), lambda u: r.random()**2*.8)*.5
    return around(x+tint(band(noise(r, s), 200, 7000), -1)*.09)


@sound("rapids", loud=.6, loop=True)
def rapids(r, i):
    s = 11.
    x = tint(noise(r, s), -1.25)*(1+.16*unit(band(noise(r, s), 0, 3)))
    x = band(x, 60, 6500)*.6+grains(r, s, 2600, lambda: bubble(r, 160, 1500), lambda u: r.random()**2)*.35
    return around(x)


@sound("leaves", loud=.4, loop=True)
def leaves(r, i):
    s = 13.
    x = band(noise(r, s), 1300, 8000, 1.6)*(1+.55*unit(band(noise(r, s), 0, .8)))*.25
    x += grains(r, s, 5200, lambda: tick(r, 2300, 8500, .0011), lambda u: r.random()**3)*.35
    return around(np.maximum(-1, x))


@sound(*names("bird", 7), loud=.4)
def bird(r, i):
    """A phrase of whistled notes. Every bird has its own habits."""
    x = np.zeros(int(2.6*RATE))
    at, base = .02, r.uniform(2500, 4700)
    habit = [(r.uniform(.05, .17), r.uniform(-.25, .3), r.uniform(0, 34), r.uniform(0, .05), r.uniform(.8, 1.28), r.uniform(.03, .11)) for _ in range(int(r.integers(2, 5)))]
    for k in range(int(r.integers(4, 11))):
        length, slide, trill, depth, pitch, rest = habit[k % len(habit)]
        if at+length > 2.4:
            break
        s = t(length)
        u = s/length
        hz = base*pitch*(1+slide*(u-.5)+depth*np.sin(2*np.pi*trill*s))
        phase = 2*np.pi*np.cumsum(hz)/RATE
        put(x, at, (np.sin(phase)+.12*np.sin(2*phase))*np.sin(np.pi*np.clip(u, 0, 1))**.8, r.uniform(.6, 1))
        at += length+rest
    return space(r, x[:int(min(2.6, at+.05)*RATE)], .8, .22, 700, 7000, .04)


@sound(*names("owl", 2), loud=.4)
def owl(r, i):
    x = np.zeros(int(2.4*RATE))
    base = r.uniform(330, 400)
    for at, length in ((.02, .24), (.5, .12), (.7, .12), (.92, .55)):
        s = t(length)
        hz = base*(1+.03*np.sin(np.pi*s/length)-.05*(s/length)**2)
        put(x, at, np.sin(2*np.pi*np.cumsum(hz)/RATE)*np.sin(np.pi*s/length)**.6+band(noise(r, length), 300, 900)*.05*np.sin(np.pi*s/length))
    return space(r, x, 1.4, .35, 200, 1800, .06)


def voice(r, hz, buzz, formants):
    """A throat: a buzz of many overtones through a mouth."""
    p = 2*np.pi*np.cumsum(hz)/RATE
    x = sum(np.sin(p*k+r.uniform(0, 6))/k**buzz for k in range(1, 24) if hz.max()*k < 15000)
    y = np.zeros(len(x))
    for low, high, gain in formants:
        y += band(x, low, high, .5)*gain
    return y


@sound(*names("gull", 4), loud=.5)
def gull(r, i):
    x = np.zeros(int(2.6*RATE))
    at, base = .02, r.uniform(620, 760)
    for k in range(int(r.integers(2, 6))):
        length = r.uniform(.2, .34) if k else r.uniform(.4, .6)
        u = np.linspace(0, 1, int(length*RATE))
        hz = base*(1+.55*np.sin(np.pi*np.minimum(1, u*1.7+.12))**1.5-.2*u)
        put(x, at, voice(r, hz, .75, ((900, 2300, 1), (2600, 4200, .7)))*np.sin(np.pi*u)**.5, .9 if k else 1)
        at += length+r.uniform(.05, .13)
    return space(r, x, 1.1, .25, 400, 5000, .05)


@sound(*names("bleat", 3), loud=.5)
def bleat(r, i):
    s = r.uniform(.55, .95)
    u = np.linspace(0, 1, int(s*RATE))
    shake = np.sin(2*np.pi*r.uniform(7, 9)*u*s)
    hz = r.uniform(290, 420)*(1+.10*np.sin(np.pi*u)+.03*shake)
    return space(r, voice(r, hz, .8, ((550, 1000, 1), (1400, 2100, .8), (2600, 3400, .4)))*(1+.45*shake)*np.minimum(1, u*14)*np.minimum(1, (1-u)*6), .5, .15)


@sound("crickets", loud=.3, loop=True)
def crickets(r, i):
    s = 12.
    x = np.zeros(int(s*RATE))
    for k in range(9):
        hz, rate, near = r.uniform(3900, 5100), r.uniform(1.4, 2.6), r.uniform(.15, 1)
        at = r.uniform(0, .6)
        while at < s-.2:
            for p in range(int(r.integers(3, 5))):
                g = t(.014)
                put(x, at+p*.021, np.sin(2*np.pi*hz*g)*np.sin(np.pi*g/.014)**2, near*r.uniform(.8, 1))
            at += 1/rate*r.uniform(.92, 1.1)
            if r.random() < .06:
                at += r.uniform(.6, 2.5)
    return around(x+band(noise(r, s), 2500, 7000)*.01)


@sound(*names("hoof", 5), loud=.6)
def hoof(r, i):
    x = np.zeros(int(.26*RATE))
    put(x, 0, thud(r.uniform(80, 105), .03, .6), .75)
    put(x, 0, fade(band(noise(r, .2), 160, 1500), .0015, .02), .55)
    put(x, .001, ring(r, [(410, .013, .4), (760, .009, .3)], .1, .08), .5)
    put(x, .012, grains(r, .15, 22, lambda: tick(r, 800, 4200, .002), lambda u: (1-u)*r.random()), .22)
    return x


@sound("wings", loud=.45, loop=True)
def wings(r, i):
    """Air over a glider's cloth."""
    s = 8.
    x = band(tint(noise(r, s), -1), 140, 2600)*(1+.2*unit(band(noise(r, s), 0, 2)))
    flap = np.clip(unit(band(noise(r, s), 9, 24)), 0, None)**1.5
    return around(x*.6+band(noise(r, s), 300, 1800)*flap*.35)


# ---- interface
def chime(tones, step=.07, decay=.22, bright=.25):
    x = np.zeros(int((step*len(tones)+decay*5)*RATE))
    for k, hz in enumerate(tones):
        s = t(decay*5)
        put(x, k*step, (np.sin(2*np.pi*hz*s)+bright*np.sin(4*np.pi*hz*s)*np.exp(-s/(decay*.4))+bright*.5*np.sin(2*np.pi*hz*3.01*s)*np.exp(-s/(decay*.2)))*np.exp(-s/decay)*(1-np.exp(-s/.002)))
    return x


def note(n):
    return 440*2**((n-69)/12)


@sound("ui_move", loud=.22)
def ui_move(r, i):
    return ring(r, [(1900, .008, 1), (3100, .005, .4)], .06, 0)


@sound("ui_click", loud=.35)
def ui_click(r, i):
    x = ring(r, [(1250, .014, 1), (2100, .008, .5), (420, .012, .6)], .12, 0)
    return x


@sound("ui_back", loud=.35)
def ui_back(r, i):
    return chime([note(76), note(71)], .055, .05, .15)


@sound("ui_ok", loud=.4)
def ui_ok(r, i):
    return chime([note(74), note(81)], .06, .1, .2)


@sound("ui_error", loud=.4)
def ui_error(r, i):
    return bend(chime([note(58), note(57.5)], .11, .08, .8), 1.4)


@sound("pickup", loud=.45)
def pickup(r, i):
    return chime([note(79), note(83), note(86), note(91)], .045, .13)


@sound("coin", loud=.45)
def coin(r, i):
    return chime([note(83), note(88)], .075, .3, .5)


@sound("success", loud=.6)
def success(r, i):
    x = np.zeros(int(3.2*RATE))
    for at, chord in ((0, (62, 66, 69)), (.16, (66, 69, 74)), (.34, (69, 74, 78, 81))):
        for n in chord:
            put(x, at, chime([note(n)], 0, .55 if at > .3 else .25, .3), .4)
    return space(r, x, 1.6, .3, 200, 6000)


@sound("fail", loud=.55)
def fail(r, i):
    x = np.zeros(int(2.4*RATE))
    for at, chord in ((0, (62, 65)), (.24, (60, 63)), (.52, (55, 58, 62))):
        for n in chord:
            put(x, at, chime([note(n)], 0, .45, .3), .4)
    return space(r, x, 1.4, .3, 150, 4000)


# ---- machines and energy
@sound(*names("laser", 3), loud=.7)
def laser(r, i):
    s = t(.42)
    hz = r.uniform(1700, 2300)*np.exp(-s*11)+170
    p = 2*np.pi*np.cumsum(hz)/RATE
    x = bend(np.sin(p+1.8*np.sin(p*.5)), 1.8)*np.exp(-s/.085)
    put(x, 0, fade(band(noise(r, .1), 1500, 9000), .0003, .012), .7)
    return space(r, x, .5, .2)


@sound(*names("zap", 3), loud=.65)
def zap(r, i):
    s = .5
    hum = np.sign(np.sin(2*np.pi*100*t(s)+r.uniform(0, 6)))*.2
    x = (band(noise(r, s), 1200, 9500)*(unit(band(noise(r, s), 20, 90)) > .5)+hum)*np.exp(-t(s)/.13)
    return x+grains(r, s, 30, lambda: tick(r, 2000, 9000, .0015), lambda u: (1-u)*r.random())*.8


@sound("shield", loud=.6)
def shield(r, i):
    s = t(1.)
    x = sum(np.sin(2*np.pi*hz*s+2.5*np.exp(-s*7)*np.sin(2*np.pi*hz*1.51*s))*np.exp(-s/d)*g for hz, d, g in ((210, .3, .7), (437, .22, .5), (890, .13, .35)))
    put(x, 0, fade(band(noise(r, .3), 900, 6000), .002, .04), .4)
    return space(r, x, .9, .25)


@sound("teleport", loud=.6)
def teleport(r, i):
    s = t(1.3)
    u = s/1.3
    x = sum(np.sin(2*np.pi*np.cumsum(k*(180+2100*u**2.4))/RATE+r.uniform(0, 6))/k**.8 for k in (1, 1.5, 2.02, 3.01))*np.sin(np.pi*u**1.6)**1.5*.35
    x += band(noise(r, 1.3), 1500, 9000)*u**3*np.exp(-((u-.82)/.12)**2)*.6
    return space(r, x, 1.3, .35, 300, 8000)


@sound("thruster", loud=.6, loop=True)
def thruster(r, i):
    s = 7.
    x = tint(noise(r, s), -1.6)*(1+.12*unit(band(noise(r, s), 5, 40)))
    x = band(x, 35, 2400)*.8+band(noise(r, s), 2500, 9000)*.05
    return around(bend(x+np.sin(2*np.pi*56*t(s))*.25, 1.3))


@sound("hum", loud=.35, loop=True)
def hum(r, i):
    s = t(6.6)
    x = sum(np.sin(2*np.pi*hz*s+r.uniform(0, 6))*g*(1+.2*np.sin(2*np.pi*round(r.uniform(1, 4))/6*s)) for hz, g in ((50, 1), (100, .7), (150, .35), (200, .3), (300, .12), (350, .1)))
    return around(x+band(noise(r, 6.6), 200, 1500)*.03)


@sound("alarm", loud=.6, loop=True)
def alarm(r, i):
    s = t(2.)
    hz = np.where((s % 1) < .5, 660., 880.)
    return bend(np.sin(2*np.pi*np.cumsum(hz)/RATE), 2)*(1-np.exp(-(s % .5)/.004))*np.where((s % .5) > .46, .2, 1)


@sound("door", loud=.6)
def door(r, i):
    s = .75
    u = np.linspace(0, 1, int(s*RATE))
    x = band(noise(r, s), 250, 2600)*np.sin(np.pi*u)**.5*.18+np.sin(2*np.pi*np.cumsum(90+120*u)/RATE)*np.sin(np.pi*u)**.5*.16
    y = np.zeros(int(1.2*RATE))
    put(y, 0, x)
    put(y, s*.97, hit_metal(r, 0), .16)
    return y


# ---- music: slow chords for places, a pulse for danger
def pad(r, chord, seconds, bright):
    s = t(seconds)
    x = np.zeros((2, len(s)))
    for n in chord:
        for k in range(5):
            hz = note(n)*2**(r.normal(0, 5)/1200)
            for side in (0, 1):
                g = r.uniform(.4, 1)
                for h in range(1, 7):
                    if hz*h < bright*2:
                        x[side] += g*np.sin(2*np.pi*hz*h*s+r.uniform(0, 6))/h**1.5*np.exp(-hz*h/bright)*(1+.3*np.sin(2*np.pi*r.uniform(.05, .3)*s+r.uniform(0, 6)))
    return x/len(chord)


def song(r, chords, seconds, bright, pluck=None, pulse=0, bass=.5):
    """Chords overlap, so the end can flow into the start again."""
    total = int(len(chords)*seconds*RATE)
    x = np.zeros((2, total))
    def add(at, y, gain=1.):
        i = (int(at*RATE)+np.arange(y.shape[-1])) % total
        for side in (0, 1):
            np.add.at(x[side], i, (y if y.ndim == 1 else y[side])*gain)
    for k, chord in enumerate(chords):
        length = seconds+2.4
        y = pad(r, chord, length, bright)
        u = t(length)
        y *= np.clip(u/2.2, 0, 1)**1.3*np.clip((length-u)/2.4, 0, 1)**1.3
        add(k*seconds, y, .3)
        low = t(length)
        add(k*seconds, np.sin(2*np.pi*note(chord[0]-12)*low)*np.clip(low/1.2, 0, 1)*np.clip((length-low)/2.4, 0, 1), bass*.35)
        if pluck:
            beat = seconds/pluck
            for b in range(pluck):
                if r.random() < .68:
                    n = chord[int(r.integers(0, len(chord)))]+12*int(r.integers(1, 3))
                    y = chime([note(n)], 0, .7, .3)
                    stereo = np.stack([y*r.uniform(.4, 1), y*r.uniform(.4, 1)])
                    add(k*seconds+b*beat, stereo, r.uniform(.05, .13))
                    add(k*seconds+b*beat+beat*1.5, stereo[::-1], .04)
        if pulse:
            beat = seconds/pulse
            for b in range(pulse):
                add(k*seconds+b*beat, thud(62, .1, .5), .75 if b % 4 == 0 else .4)
                s = t(.16)
                hz = note(chord[0]-12 if b % 8 < 6 else chord[1]-12)
                add(k*seconds+b*beat, bend(np.sin(2*np.pi*hz*s)+.5*np.sin(4*np.pi*hz*s), 2)*np.exp(-s/.07), .3)
                if b % 2:
                    add(k*seconds+b*beat, fade(band(noise(r, .08), 5000, 12000), .0004, .014), .16)
                if b % 8 == 4:
                    add(k*seconds+b*beat, fade(band(noise(r, .3), 900, 6000), .0006, .06), .3)
    # A large hall, folded around the loop
    n = int(3.2*RATE)
    for side in (0, 1):
        tail = band(noise(r, 3.2), 180, 4200)*np.exp(-t(3.2)[:n]/.75)
        wrapped = np.zeros(total)
        np.add.at(wrapped, np.arange(n) % total, tail/np.sqrt(np.sum(tail**2)))
        x[side] += np.fft.irfft(np.fft.rfft(x[side])*np.fft.rfft(wrapped), total)*.4
    return x


@sound("music_calm", loud=.5)
def music_calm(r, i):
    return song(r, [(50, 57, 62, 66, 69), (47, 54, 62, 66, 73), (43, 55, 59, 62, 69), (45, 52, 61, 64, 71), (50, 57, 62, 69, 76), (47, 54, 62, 66, 74), (43, 50, 59, 66, 69), (45, 57, 59, 64, 69)], 7.2, 1700, 12)


@sound("music_tense", loud=.5)
def music_tense(r, i):
    return song(r, [(38, 45, 53, 57), (38, 46, 53, 58), (36, 43, 51, 58), (37, 44, 52, 56)], 8, 900, 8, 0, 1.1)


@sound("music_action", loud=.6)
def music_action(r, i):
    return song(r, [(38, 45, 50, 57, 62), (34, 41, 50, 53, 62), (36, 43, 52, 55, 60), (33, 45, 49, 52, 57)], 3.6923, 2300, 16, 16, .9)


# ---- one piece in layers that fit together: 100 beats a minute, 16 bars, two for each chord. Any of them can play with any other.
BEAT = .6
QUEST = [(50, 57, 62, 65), (46, 53, 58, 62), (41, 53, 57, 60), (48, 52, 55, 60), (43, 55, 58, 62), (50, 53, 57, 62), (46, 50, 58, 65), (45, 52, 57, 61)]


def fold(r, parts, wet, seconds=2.4, low=180, high=5200):
    """Notes at their beats into a loop whose end rings over into its beginning, with a hall around it."""
    total = int(64*BEAT*RATE)
    x = np.zeros((2, total))
    for beat, y, gain, side in parts:
        i = (int(round(beat*BEAT*RATE))+np.arange(len(y))) % total
        np.add.at(x[0], i, y*gain*np.cos((side+1)*np.pi/4))
        np.add.at(x[1], i, y*gain*np.sin((side+1)*np.pi/4))
    n = int(seconds*RATE)
    for side in (0, 1):
        tail = band(noise(r, seconds), low, high)*np.exp(-t(seconds)[:n]/(seconds/4.5))
        wrapped = np.zeros(total)
        wrapped[:n] = tail/np.sqrt(np.sum(tail**2))
        x[side] += np.fft.irfft(np.fft.rfft(x[side])*np.fft.rfft(wrapped), total)*wet
    return x


def saw(hz, seconds, bright, vibrato=0., r=None):
    """All overtones of a bow or a reed, up to where it stays gentle."""
    s = t(seconds)
    p = 2*np.pi*hz*s+(vibrato*np.sin(2*np.pi*5.2*s)*np.clip(s/.5, 0, 1) if vibrato else 0)
    return sum(np.sin(p*k+(r.uniform(0, 6) if r else 0))/k*np.exp(-hz*k/bright) for k in range(1, 40) if hz*k < 14000)


def pluck(r, hz, seconds, soft=.5):
    """A string that is plucked: noise that runs around a loop and loses its edge."""
    n = int(RATE/hz)
    line = band(np.concatenate([noise(r, n/RATE+.001)[:n]]*3), 0, 5200)[n:2*n]
    out = np.zeros(int(seconds*RATE))
    rounds = len(out)//n+1
    spectrum = np.fft.rfft(line)
    k = np.arange(len(spectrum))
    loss = (1-soft*.5*(1-np.cos(np.pi*k/len(k))))*.996
    y = np.concatenate([np.fft.irfft(spectrum*loss**i, n) for i in range(rounds)])[:len(out)]
    return fade(y/np.abs(y).max(), .001, seconds/3)


def swell(seconds, attack, release):
    s = t(seconds)
    return np.clip(s/attack, 0, 1)**1.4*np.clip((seconds-s)/release, 0, 1)**1.2


@sound("quest_pads", loud=.34)
def quest_pads(r, i):
    parts = []
    for k, chord in enumerate(QUEST):
        length = 8*BEAT+1.8
        y = pad(r, chord, length, 1300)
        for side in (0, 1):
            parts.append((k*8, y[side]*swell(length, 1.6, 1.8), 1, side*2-1.))
    return fold(r, parts, .5, 3.4)


@sound("quest_harp", loud=.3)
def quest_harp(r, i):
    parts = []
    shape = [0, 1, 2, 3, 4, 3, 2, 1]
    for k, chord in enumerate(QUEST):
        tones = [chord[0], chord[1], chord[2], chord[3], chord[1]+12, chord[2]+12]
        for step in range(16):
            n = tones[(shape[step % 8]+(1 if step >= 8 else 0)) % 6]+(12 if step % 8 else 0)
            if step in (7, 15) and k % 2 == 0:
                continue
            parts.append((k*8+step*.5+r.normal(0, .006), pluck(r, note(n), 1.9), (.95 if step % 4 == 0 else .62)*r.uniform(.85, 1.1), -.55+.16*(step % 8)))
    return fold(r, parts, .42, 2.8)


@sound("quest_bass", loud=.42)
def quest_bass(r, i):
    parts = []
    for k, chord in enumerate(QUEST):
        root = chord[0]-12 if chord[0] > 44 else chord[0]
        for step in range(16):
            n = root+(12 if step % 8 == 6 else 0)
            y = bend(saw(note(n), .3, 420), 1.4)*np.exp(-t(.3)/.13)*np.clip(t(.3)/.006, 0, 1)
            parts.append((k*8+step*.5, y, 1 if step % 4 == 0 else .66, 0))
    return fold(r, parts, .1, 1.2, 60, 900)


@sound("quest_drums", loud=.62)
def quest_drums(r, i):
    parts = []
    for bar in range(16):
        for beat, gain in ((0, 1), (1.5, .55), (2, .8), (3.5, .5)) if bar % 4 != 3 else ((0, 1), (1, .7), (2, .85), (2.5, .5), (3, .7), (3.25, .5), (3.5, .75), (3.75, .6)):
            drum = thud(r.uniform(66, 72) if beat % 2 == 0 else r.uniform(92, 100), .55, .45)
            drum[:len(tick(r, 500, 2600, .006))] += tick(r, 500, 2600, .006)*.4
            parts.append((bar*4+beat, bend(drum, 1.5), gain*r.uniform(.9, 1.05), r.uniform(-.35, .35)))
        for step in range(8):
            parts.append((bar*4+step*.5, fade(band(noise(r, .09), 5200, 12000), .002, .016), .05 if step % 2 == 0 else .10, .5))
    return fold(r, parts, .28, 1.8, 90, 3800)


@sound("quest_strings", loud=.36)
def quest_strings(r, i):
    parts = []
    figure = [0, 0, 2, 0, 1, 0, 2, 1]
    for k, chord in enumerate(QUEST):
        for step in range(16):
            n = chord[1:][figure[step % 8] % 3]+12
            y = sum(saw(note(n)*2**(r.normal(0, 7)/1200), .27, 2100, r=r) for _ in range(4))*np.clip(t(.27)/.016, 0, 1)*np.exp(-t(.27)/.11)
            parts.append((k*8+step*.5, y, 1 if step % 8 in (0, 3, 6) else .6, -.4))
            low = sum(saw(note(n-12)*2**(r.normal(0, 7)/1200), .27, 1500, r=r) for _ in range(3))*np.clip(t(.27)/.016, 0, 1)*np.exp(-t(.27)/.11)
            parts.append((k*8+step*.5, low, .7, .4))
    return fold(r, parts, .32, 2.2)


@sound("quest_brass", loud=.46)
def quest_brass(r, i):
    """The tune: long notes that open up as they get louder, as horns do."""
    parts = []
    tune = [(0, 3, 69), (3, 1, 67), (4, 3, 65), (7, 1, 64), (8, 4, 62), (12, 2, 65), (14, 2, 70), (16, 3, 69), (19, 1, 72), (20, 4, 69), (24, 3, 67), (27, 1, 64), (28, 4, 60),
            (32, 3, 70), (35, 1, 69), (36, 3, 67), (39, 1, 65), (40, 4, 69), (44, 4, 62), (48, 3, 65), (51, 1, 67), (52, 4, 70), (56, 4, 69), (60, 3.6, 73)]
    for beat, length, n in tune:
        seconds = length*BEAT*.96
        s = t(seconds)
        open_ = swell(seconds, .12, .16)*(.72+.28*np.clip(s/.6, 0, 1))
        for part, gain, side in ((n, 1, -.15), (n-12, .8, .2)):
            y = np.zeros(len(s))
            for one in range(3):
                hz = note(part)*2**(r.normal(0, 4)/1200)
                p = 2*np.pi*hz*s+.05*np.sin(2*np.pi*4.8*s+r.uniform(0, 6))*np.clip(s/.6, 0, 1)
                for h in range(1, 22):
                    if hz*h < 9000:
                        y += np.sin(p*h)*open_**(1+h*.16)*np.exp(-hz*h/1700)/h**.35
            parts.append((beat+r.normal(0, .006), y, gain, side))
    return fold(r, parts, .4, 2.6)


# ---- places and bodies
@sound("underwater", loud=.4, loop=True)
def underwater(r, i):
    """Deep murmur, and bubbles that pass the ear."""
    s = 13.
    x = band(tint(noise(r, s), -2.2), 30, 260)*(1+.4*unit(band(noise(r, s), 0, .5)))*.3
    x += grains(r, s, 90, lambda: bubble(r, 160, 700), lambda u: r.random()**2)*.34
    for at in r.uniform(.5, s-1.5, 5):
        for k in range(int(r.integers(6, 16))):
            put(x, at+k*r.uniform(.03, .07), bubble(r, 260, 1100), r.uniform(.1, .5))
    return around(x)


@sound("cave", loud=.32, loop=True)
def cave(r, i):
    """Air that moves through large rooms of stone. The hollow tones are those of the rooms."""
    s = 17.
    x = band(tint(noise(r, s), -2), 26, 420)*.26
    for hz, gain in ((58, .34), (87, .24), (131, .15), (209, .07), (318, .035)):
        x += unit(band(noise(r, s), hz*.985, hz*1.015, .3))*(.6+.4*np.sin(2*np.pi*t(s)*r.uniform(.04, .1)+r.uniform(0, 6)))*gain
    return around(x)


@sound(*names("drip", 5), loud=.4)
def drip(r, i):
    """A drop into a pool: the click of the hit, then the bubble it leaves sings."""
    x = np.zeros(int(1.6*RATE))
    put(x, .01, tick(r, 2500, 8000, .0012), .25)
    base = r.uniform(620, 1500)
    s = t(.11)
    put(x, .024+r.uniform(0, .02), np.sin(2*np.pi*np.cumsum(base*(1+1.1*(s/.11)**1.5))/RATE)*np.exp(-s/.026)*np.clip(s/.002, 0, 1))
    if r.random() < .5:
        put(x, .15+r.uniform(0, .1), np.sin(2*np.pi*np.cumsum(base*1.6*(1+.8*(s/.11)))/RATE)*np.exp(-s/.016)*np.clip(s/.002, 0, 1), .3)
    return space(r, x, 1.5, .3, 300, 5200, .03)


@sound(*names("speech", 8), loud=.5)
def speech(r, i):
    """One syllable of somebody talking behind a door: a consonant, then a vowel with its three tones. Texts that appear letter by letter speak with these."""
    a, e, ee, o, u, er = (730, 1090, 2440), (530, 1840, 2480), (290, 2250, 2950), (560, 850, 2410), (320, 880, 2240), (490, 1380, 1700)
    first, last, start = ((a, a, "k"), (e, ee, "s"), (o, u, "m"), (er, a, "n"), (ee, e, "t"), (u, o, "b"), (a, e, "r"), (o, er, "d"))[i]
    s = r.uniform(.13, .17)
    u01 = np.linspace(0, 1, int(s*RATE))
    hz = r.uniform(118, 130)*(1+.05*np.sin(np.pi*u01)-.08*u01)
    p = 2*np.pi*np.cumsum(hz)/RATE
    x = np.zeros(len(u01))
    for k in range(1, 34): # each overtone is as loud as the mouth lets it be, while the mouth moves
        f = hz*k
        mouth = sum(gain/(1+((f-(f0+(f1-f0)*u01))/(wide*.5))**2) for f0, f1, wide, gain in zip(first, last, (110, 140, 220), (1, .55, .25)))
        x += np.sin(p*k+.3*k)/k**.6*mouth
    x = unit(x)*np.clip(u01*s/.022, 0, 1)*np.clip((1-u01)*s/.05, 0, 1)
    y = np.zeros(int(.26*RATE))
    lead = .012
    if start in "mnrb":
        hum = np.sin(p[:int(.045*RATE)])+.4*np.sin(2*p[:int(.045*RATE)])
        put(y, lead, hum*np.hanning(len(hum)), .35)
        lead += .024
    if start in "ktbd":
        low, high = {"k": (1400, 3200), "t": (3000, 7000), "b": (150, 900), "d": (1800, 4200)}[start]
        put(y, lead, unit(band(noise(r, .02), low, high))*np.exp(-t(.02)/.005), .16)
        lead += .012
    if start == "s":
        hiss = unit(band(noise(r, .06), 4200, 9000))
        put(y, lead, hiss*np.hanning(len(hiss)), .07)
        lead += .035
    put(y, lead, x, .3)
    return y


@sound("heart", loud=.7, loop=True)
def heart(r, i):
    """The two beats of a heart as one hears one's own."""
    step = .82
    x = np.zeros(int(8*step*RATE))
    for k in range(8):
        for at, hz, gain in ((.03, 52, 1), (.03+.29, 66, .62)):
            s = t(.24)
            y = np.sin(2*np.pi*hz*s*(1-.5*s))*np.exp(-s/.055)*np.clip(s/.012, 0, 1)
            put(x, k*step+at, y+band(noise(r, .24), 40, 160)*np.exp(-s/.04)*.12, gain*r.uniform(.94, 1.04))
    return x


# ---- fields and castles
@sound("bell", loud=.7)
def bell(r, i):
    """A church bell: hum, prime, tierce, quint, nominal and those above, each beating a little and dying at its own pace."""
    s = t(8.)
    sides = []
    for _ in range(2):
        x = np.zeros(len(s))
        for ratio, gain, lasts in ((.5, .8, 7.5), (1, .7, 5.2), (1.19, .75, 4.4), (1.5, .3, 3.), (2, 1, 3.4), (2.52, .32, 2.), (3.01, .38, 1.6), (4.1, .3, 1.), (5.4, .2, .7), (6.8, .16, .45), (8.4, .1, .3)):
            for spread in (.0011, .0022):
                x += gain*.5*np.sin(2*np.pi*165*ratio*(1+r.uniform(-spread, spread))*s+r.uniform(0, 6.28))*np.exp(-s*3/lasts)
        sides.append((x+fade(noise(r, 8.), .0006, .011)*.25)*np.clip((8-s)*1.5, 0, 1))
    return space_wide(r, sides, .5, .12)


def space_wide(r, sides, seconds, wet):
    both = [space(r, x, seconds, wet) for x in sides]
    return np.stack([b[:min(map(len, both))] for b in both])


@sound(*names("horn", 2), loud=.7)
def horn(r, i):
    """A war horn from far across a field: one long call, or two notes a fifth apart. It opens up as the breath gets stronger."""
    calls = (((0, 2.9, 98),), ((0, .75, 98), (.72, 2.4, 147)))[i]
    x = np.zeros(int(3.6*RATE))
    for at, seconds, hz in calls:
        s = t(seconds)
        breath = swell(seconds, .22, .5)*(.8+.2*np.clip(s/1.2, 0, 1))
        p = 2*np.pi*np.cumsum(hz*(1-.05*np.exp(-s/.07)+.004*np.sin(2*np.pi*4.6*s)*np.clip(s/.9, 0, 1)))/RATE
        y = sum(np.sin(p*h+r.uniform(0, .4))*breath**(1+h*.13)*np.exp(-hz*h/1300)/h**.25 for h in range(1, 30))
        put(x, at, bend(y*.5, 1.4)+band(noise(r, seconds), 300, 2200)[:len(s)]*breath*.02)
    return space(r, x, 1.8, .4, 90, 2600, .04)


@sound(*names("bow", 3), loud=.6)
def bow(r, i):
    """An arrow leaves: the string slaps, the wood answers, and air closes behind it."""
    x = np.zeros(int(.5*RATE))
    put(x, 0, pluck(r, r.uniform(92, 118), .3, .9)*np.linspace(1, 0, int(.3*RATE)), .7)
    put(x, 0, fade(band(noise(r, .1), 500, 4200), .0006, .009), .7)
    put(x, .004, ring(r, [(310, .03, .5), (720, .018, .35)], .2, .06), .5)
    put(x, .012, band(noise(r, .3), 1400, 6500)*np.exp(-t(.3)/.06)*(1-np.exp(-t(.3)/.01)), .22)
    return space(r, x, .2, .08)


@sound(*names("arrow", 3), loud=.65)
def arrow(r, i):
    """An arrow stops in wood: a hard knock, and the shaft trembles."""
    x = ring(r, [(190, .04, .8), (430, .03, .6), (1150, .012, .4)], .5, .08)
    put(x, 0, fade(band(noise(r, .1), 700, 6000), .0003, .006), .9)
    s = t(.4)
    put(x, .004, np.sin(2*np.pi*r.uniform(62, 80)*s)*np.exp(-s/.09)*(1+.6*np.sin(2*np.pi*31*s)), .4)
    return space(r, x, .2, .1)


@sound(*names("sword", 5), loud=.7)
def sword(r, i):
    """Blade on blade: thin steel rings high and long, and the edges scrape along each other."""
    base = r.uniform(620, 900)
    x = ring(r, [(base*k, d, g) for k, d, g in ((1, .16, .35), (1.63, .3, .5), (2.41, .34, .55), (3.37, .26, .5), (4.74, .2, .42), (6.6, .13, .33), (9.1, .07, .22))], 2.4, .02)
    put(x, 0, fade(band(noise(r, .1), 1500, 12000), .0002, .006), 1.2)
    length = r.uniform(.05, .16)
    put(x, .008, band(noise(r, length), 3200, 11000)*np.sin(np.pi*np.linspace(0, 1, int(length*RATE)))*r.uniform(.05, .3))
    put(x, 0, thud(150, .018), .5)
    return space(r, x, .4, .14)


@sound(*names("chop", 3), loud=.75)
def chop(r, i):
    """An axe in a trunk: deeper than a knock on a board, with chips that fly."""
    x = ring(r, [(96, .06, 1), (205, .045, .8), (390, .03, .55), (860, .014, .35)], .5, .07)
    put(x, 0, fade(band(noise(r, .1), 500, 6500), .0004, .011), 1)
    put(x, .02, grains(r, .3, 16, lambda: tick(r, 900, 3800, .004), lambda u: (1-u)**2*r.uniform(.1, 1)), .3)
    return space(r, x, .5, .2)


@sound(*names("anvil", 3), loud=.65)
def anvil(r, i):
    """A hammer on an anvil: a clear high tone over a heavy block."""
    base = r.uniform(1150, 1210)
    x = ring(r, [(base, .42, .7), (base*1.49, .3, .4), (base*2.34, .34, .5), (base*3.61, .2, .35), (base*5.2, .1, .25)], 3., .006)
    put(x, 0, fade(band(noise(r, .1), 900, 9000), .0002, .006), 1.1)
    put(x, 0, thud(120, .035), 1)
    return space(r, x, .4, .14)


def make(name):
    f, i, loud, loop = made[name]
    seed = sum(ord(c)*131**k for k, c in enumerate(name)) % (1 << 32)
    x = np.atleast_2d(f(np.random.default_rng(seed), i))
    whole = loop or name.startswith(("music", "quest"))
    if not whole:
        x = np.pad(x, ((0, 0), (0, RATE//4)))
    x = np.stack([band(side, 24, 0) for side in x]) # nothing below hearing, which would only push the speaker out
    if not whole:
        x = x[:, :-RATE//8] # the filter wraps around
    x = x/np.abs(x).max()*loud*.97
    if not whole: # no click at the end, and no silence kept
        live = np.nonzero(np.abs(x).max(axis=0) > 4e-4)[0][-1]+1
        x = x[:, :live]
        n = min(480, live)
        x[:, -n:] *= np.linspace(1, 0, n)
    target = out/f"{name}.ogg"
    sp.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "f32le", "-ar", str(RATE), "-ac", str(x.shape[0]), "-i", "-", "-c:a", "libvorbis", "-q:a", "3" if name.startswith(("music", "quest")) else "4",
            "-map_metadata", "-1", "-fflags", "+bitexact", "-flags:a", "+bitexact", str(target)], input=x.T.astype("<f4").tobytes(), check=True)
    return target.stat().st_size


def main():
    out.mkdir(exist_ok=True)
    wanted = [n for n in made if not sys.argv[1:] or n.startswith(tuple(sys.argv[1:]))]
    with ProcessPoolExecutor(6) as pool:
        print(f"{len(wanted)} sounds, {sum(pool.map(make, wanted))/1e6:.1f} MB in {out}")


if __name__ == "__main__":
    main()
