#!/usr/bin/env python3
"""Composes the twig pictures in core/leaves from photographed leaves (Poly Haven, CC0). Run once when they should change; needs Pillow and numpy.

  core/tools/leaves.py FOLDER     FOLDER holds <asset>_diff.jpg, _alpha.png and _nor.jpg at 2k
"""
import math
from pathlib import Path
import random
import sys
import numpy as np
from PIL import Image

source = Path(sys.argv[1])
target = Path(__file__).resolve().parents[1]/"leaves"
S = 2048
loaded = {}


def photo(asset):
    if asset not in loaded:
        color = np.asarray(Image.open(source/f"{asset}_diff.jpg").convert("RGB"), np.float32)/255
        alpha = np.asarray(Image.open(source/f"{asset}_alpha.png").convert("L"), np.float32)/255
        normal = np.asarray(Image.open(source/f"{asset}_nor.jpg").convert("RGB"), np.float32)/127.5-1
        loaded[asset] = color**2.2, alpha, normal
    return loaded[asset]


class Stamp:
    """One leaf: the box around it (0..1), where its stem starts and where its tip is."""
    def __init__(self, asset, box, root, tip):
        color, alpha, normal = photo(asset)
        h, w = alpha.shape
        x0, y0, x1, y1 = (int(v*k) for v, k in zip(box, (w, h, w, h)))
        self.color, self.alpha, self.normal = color[y0:y1, x0:x1], alpha[y0:y1, x0:x1], normal[y0:y1, x0:x1]
        self.root, self.tip = np.array(root)*(w, h)-(x0, y0), np.array(tip)*(w, h)-(x0, y0)
        # Only the piece that belongs to the leaf, not its neighbours in the picture
        from collections import deque
        mask = self.alpha > .5
        middle = ((self.root*.45+self.tip*.55)).astype(int)
        seen = np.zeros_like(mask)
        todo = deque([(middle[1], middle[0])]); seen[middle[1], middle[0]] = True
        while todo:
            y, x = todo.popleft()
            for b, a in ((y+1, x), (y-1, x), (y, x+1), (y, x-1)):
                if 0 <= b < mask.shape[0] and 0 <= a < mask.shape[1] and mask[b, a] and not seen[b, a]:
                    seen[b, a] = True; todo.append((b, a))
        self.alpha = self.alpha*seen
        c = self.color[seen]; self.mean = c.mean(0)


class Card:
    def __init__(self, seed):
        self.color = np.zeros((S, S, 3), np.float32); self.alpha = np.zeros((S, S), np.float32)
        self.normal = np.zeros((S, S, 3), np.float32); self.normal[..., 2] = 1
        self.rng = random.Random(seed)

    def put(self, stamp, at, angle, length, thin=1, shade=1, tint=(1, 1, 1), flip=False, tilt=(0, 0)):
        """Root at `at` (pixels), growing along angle (0 up, clockwise), thin squeezes its width."""
        way = stamp.tip-stamp.root; long = np.linalg.norm(way); k = length/long
        way /= long; across = np.array([-way[1], way[0]])
        s, c = math.sin(angle), math.cos(angle)
        up, side = np.array([s, -c]), np.array([c, s])
        h, w = stamp.alpha.shape
        # Where the corners of the photo land
        corners = [np.array(p, float)-stamp.root for p in ((0, 0), (w, 0), (0, h), (w, h))]
        sign = -1 if flip else 1
        land = [at+up*(p@way)*k+side*(p@across)*k*thin*sign for p in corners]
        lo = np.maximum(np.floor(np.min(land, 0)), 0).astype(int); hi = np.minimum(np.ceil(np.max(land, 0)), S).astype(int)
        if (hi <= lo).any():
            return
        gx, gy = np.meshgrid(np.arange(lo[0], hi[0])+.5, np.arange(lo[1], hi[1])+.5)
        dx, dy = gx-at[0], gy-at[1]
        u, v = (dx*up[0]+dy*up[1])/k, (dx*side[0]+dy*side[1])/(k*thin*sign)
        px = stamp.root[0]+way[0]*u+across[0]*v; py = stamp.root[1]+way[1]*u+across[1]*v
        ok = (px >= 0) & (py >= 0) & (px < w-1) & (py < h-1)
        ix, iy = np.clip(px, 0, w-1).astype(int), np.clip(py, 0, h-1).astype(int)
        a = np.where(ok, stamp.alpha[iy, ix], 0); a = (a > .5).astype(np.float32)[..., None]
        ys, xs = slice(lo[1], hi[1]), slice(lo[0], hi[0])
        # A leaf throws a soft shadow on what lies below it
        self.color[ys, xs] = self.color[ys, xs]*(1-a)+stamp.color[iy, ix]*np.array(tint)*shade*a
        self.alpha[ys, xs] = np.maximum(self.alpha[ys, xs], a[..., 0])
        n = stamp.normal[iy, ix]; nu, nv = -(n[..., 1]*way[1])+n[..., 0]*way[0], n[..., 0]*across[0]-n[..., 1]*across[1]
        nv = nv*sign/max(thin, .4)
        out = np.stack([side[0]*nv+up[0]*nu+tilt[0], -(side[1]*nv+up[1]*nu)+tilt[1], np.maximum(n[..., 2], .3)], -1)
        out /= np.linalg.norm(out, axis=-1, keepdims=True)
        self.normal[ys, xs] = self.normal[ys, xs]*(1-a)+out*a

    def stroke(self, a, b, wide0, wide1, color):
        a, b = np.array(a, float), np.array(b, float); r = max(wide0, wide1)+2
        lo = np.maximum(np.minimum(a, b)-r, 0).astype(int); hi = np.minimum(np.maximum(a, b)+r, S).astype(int)
        if (hi <= lo).any():
            return
        gx, gy = np.meshgrid(np.arange(lo[0], hi[0])+.5, np.arange(lo[1], hi[1])+.5)
        d = b-a; t = np.clip(((gx-a[0])*d[0]+(gy-a[1])*d[1])/max(d@d, 1e-6), 0, 1)
        ox, oy = gx-a[0]-d[0]*t, gy-a[1]-d[1]*t; dist = np.hypot(ox, oy); wide = wide0+(wide1-wide0)*t
        k = (dist < wide).astype(np.float32)[..., None]
        ys, xs = slice(lo[1], hi[1]), slice(lo[0], hi[0]); round_ = np.sqrt(np.clip(1-(dist/wide)**2, 0, 1))[..., None]
        self.color[ys, xs] = self.color[ys, xs]*(1-k)+np.array(color)*(.5+.5*round_)*k
        self.alpha[ys, xs] = np.maximum(self.alpha[ys, xs], k[..., 0])
        n = np.stack([ox/wide, -oy/wide, round_[..., 0]+.2], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
        self.normal[ys, xs] = self.normal[ys, xs]*(1-k)+n*k

    def save(self, name, size=1024):
        # Spread the colour past the edges, or distant leaves get dark rims
        color, alpha = self.color.copy(), self.alpha
        known = alpha > .5; fill = color*known[..., None]; weight = known.astype(np.float32)
        levels = []
        while fill.shape[0] > 1:
            levels.append((fill, weight))
            fill = fill.reshape(fill.shape[0]//2, 2, fill.shape[1]//2, 2, 3).sum((1, 3)); weight = weight.reshape(weight.shape[0]//2, 2, weight.shape[1]//2, 2).sum((1, 3))
        up = fill/np.maximum(weight, 1e-6)[..., None]
        for f, w in reversed(levels):
            up = up.repeat(2, 0).repeat(2, 1); up = np.where(w[..., None] > 0, f/np.maximum(w, 1e-6)[..., None], up)
        normal = np.where(known[..., None], self.normal, (0, 0, 1))
        small = lambda x: x.reshape(size, S//size, size, S//size, -1).mean((1, 3))
        c, a, n = small(up), small(alpha[..., None])[..., 0], small(normal)
        n /= np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-6)
        Image.fromarray((np.clip(c, 0, 1)**(1/2.2)*255+.5).astype(np.uint8)).save(target/f"{name}_color.jpg", quality=92, subsampling=0)
        Image.fromarray((a*255+.5).astype(np.uint8)).save(target/f"{name}_alpha.png", optimize=True)
        Image.fromarray(((n*.5+.5)*255+.5).astype(np.uint8)).save(target/f"{name}_normal.jpg", quality=90, subsampling=0)
        print(f"{name}: {a.mean():.0%} covered")


def leafy(name, stamps, seed, leaf, twigs, open_, per, bark, tint, warm=.25, droop=0.):
    """A spray of twigs from the bottom middle, leaves left and right of each."""
    card = Card(seed); rng = card.rng; root = np.array([S*.5, S*.985])
    spots = []
    for i in range(twigs):
        a = -open_+2*open_*(i+.5)/twigs+rng.uniform(-.1, .1); reach = S*(.93-.36*abs(a/open_)**1.6)*rng.uniform(.72, 1.02)
        points = [root.copy()]; d = a*.45; n = 9
        for k in range(n):
            d += (a-d)*.35+rng.uniform(-.09, .09)+droop*math.copysign(k/n, a); points.append(points[-1]+np.array([math.sin(d), -math.cos(d)])*reach/n)
        for k in range(n):
            card.stroke(points[k], points[k+1], 7-5.4*k/n, 7-5.4*(k+1)/n, bark)
        for k in range(per):
            t = (k+1.6)/(per+.6)*n; j = min(n-1, int(t)); at = points[j]+(points[j+1]-points[j])*(t-j); way = points[j+1]-points[j]
            side = 1 if k % 2 else -1; turn = math.atan2(way[0], -way[1])+side*rng.uniform(.55, 1.15)*(1-.55*t/n)
            if k == per-1:
                turn = math.atan2(way[0], -way[1])+rng.uniform(-.2, .2)
            spots.append((at, turn))
    rng.shuffle(spots)
    for i, (at, turn) in enumerate(spots):
        t = i/len(spots); s = rng.choice(stamps); old = rng.random() < warm
        look = np.array(tint)/s.mean if not old else np.array(tint)*np.array([1.5, 1.08, .8])/s.mean
        look = look*(1-.35)+look.mean()*.35*np.array([1., 1, 1])
        card.put(s, at, turn, leaf*S*rng.uniform(.72, 1.12)*rng.choice([1, 1, .8]), rng.uniform(.5, 1), .38+.72*t**.8, look, rng.random() < .5, (rng.uniform(-.45, .45), rng.uniform(-.45, .45)))
    card.save(name)


def boxes(asset, rows):
    return [Stamp(asset, box, root, tip) for box, root, tip in rows]


broad = boxes("island_tree_02", [((.0, .0, .16, .41), (.095, .39), (.085, .02)), ((.16, .0, .35, .41), (.27, .39), (.27, .02)), ((.50, .03, .67, .38), (.60, .355), (.60, .05)),
    ((.69, .0, .84, .43), (.755, .41), (.71, .02)), ((.0, .6, .19, 1), (.09, .98), (.075, .625)), ((.2, .57, .38, 1), (.315, .99), (.28, .58)), ((.4, .59, .58, 1), (.495, .985), (.5, .60))])
heart = boxes("shrub_03", [((.31, .11, .52, .37), (.42, .345), (.385, .125)), ((.03, .29, .32, .65), (.185, .62), (.17, .31)), ((.45, .37, .6, .58), (.53, .54), (.525, .385)), ((.47, .59, .76, .95), (.625, .92), (.595, .61)),
    ((.05, .04, .27, .31), (.165, .285), (.14, .045))])
small = boxes("periwinkle_plant", [((.585, .06, .755, .15), (.597, .1), (.745, .115)), ((.2, .11, .375, .205), (.215, .148), (.364, .17)), ((.145, .22, .255, .415), (.162, .4), (.224, .235)),
    ((.565, .26, .76, .365), (.745, .296), (.58, .325)), ((.545, .655, .75, .765), (.56, .712), (.736, .70)), ((.315, .795, .615, .97), (.33, .957), (.597, .812)), ((.605, .795, .885, .97), (.62, .955), (.867, .812))])
fir = boxes("fir_tree_01", [((.18, .03, .43, .33), (.305, .31), (.285, .05)), ((.64, .03, .95, .38), (.81, .365), (.83, .05)), ((.30, .39, .65, .79), (.475, .77), (.49, .405)), ((.62, .44, .96, .84), (.785, .825), (.83, .455))])
fronds = boxes("fern_02", [((.08, .1, .24, .97), (.165, .945), (.17, .11)), ((.30, .02, .47, .77), (.41, .755), (.365, .03)), ((.7, .1, .86, .9), (.788, .87), (.775, .12))])

leafy("oak", broad, 5, .11, 16, 1.35, 19, (.09, .065, .045), (.085, .13, .028), .16)
leafy("birch", heart, 8, .066, 17, 1.4, 21, (.05, .035, .03), (.10, .165, .036), .14, .05)
leafy("bush", small, 3, .085, 21, 1.45, 17, (.10, .075, .05), (.075, .125, .03), .12)

# A flat fir bough: twigs left and right of a stem, shorter towards the tip
card = Card(11); rng = card.rng; stem = np.array([S*.5, S*.99])
for layer in range(2):
    for i in range(26):
        t = .03+i/26*.9; side = i % 2*2-1; at = np.array([S*.5+rng.uniform(-6, 6), S*(.99-.93*t)])
        card.put(rng.choice(fir), at, side*(rng.uniform(.72, .98)-layer*.22), S*(.50*(1-t)**.8+.09)*rng.uniform(.88, 1.1)*(1-.12*layer), 1, (.5 if layer == 0 else .95)*rng.uniform(.85, 1.1), np.array((.045, .085, .035))/fir[0].mean, rng.random() < .5, (side*.15, rng.uniform(-.2, .2)))
card.stroke(stem, (S*.5, S*.1), 11, 3, (.07, .045, .03))
card.put(fir[2], np.array([S*.5, S*.30]), 0, S*.27, 1, 1, np.array((.05, .095, .038))/fir[0].mean)
card.save("pine")

# Fern: fronds side by side, each uses a third of the picture
card = Card(2)
for i, f in enumerate(fronds):
    card.put(f, np.array([S*(i+.5)/3, S*.99]), 0, S*.97, 1.15, 1, np.array((.07, .15, .03))/f.mean)
card.save("fern")
