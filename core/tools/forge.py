"""Makes figures the library does not have out of ones it has: knights, raiders and monsters. Used by cast.py.

A bare body is the anvil. Armour and clothes are smooth surfaces wrapped around a part of it, so they fit any body, also one
whose bones and flesh were first made longer, thicker or crooked. Everything keeps the skeleton and so all movements.
Space as in moves.py: Y up, the figure faces +Z with its left side at +X.
"""
import io

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

from moves import Pose, inv, rotate


# ---- images that repeat without a seam

def noise(side, slope, seed, stretch=(1, 1)):
    """Clouds from 0 to 1. A steeper slope is softer, stretch draws them out along x or y."""
    f = np.fft.fft2(np.random.default_rng(seed).standard_normal((side, side)))
    y, x = np.meshgrid(np.fft.fftfreq(side)*side*stretch[1], np.fft.fftfreq(side)*side*stretch[0], indexing="ij")
    far = np.hypot(x, y)
    far[0, 0] = 1e9
    n = np.real(np.fft.ifft2(f/far**slope))
    return np.clip((n-n.mean())/n.std()/5+.5, 0, 1)


def bumps(height, strength):
    dx, dy = (np.roll(height, 1, 1)-np.roll(height, -1, 1))*strength, (np.roll(height, 1, 0)-np.roll(height, -1, 0))*strength
    n = np.stack([dx, -dy, np.ones_like(height)], 2)
    return n/np.linalg.norm(n, axis=2, keepdims=True)*.5+.5


def scratches(side, count, seed):
    im, rng = Image.new("L", (side*3, side*3)), np.random.default_rng(seed)
    d = ImageDraw.Draw(im)
    for _ in range(count):
        x, y, a, l = *rng.uniform(0, side, 2), rng.normal(.4, .7), rng.exponential(side*.12)
        for ox in range(3):
            for oy in range(3):
                d.line([x+ox*side, y+oy*side, x+ox*side+np.cos(a)*l, y+oy*side+np.sin(a)*l], fill=int(rng.uniform(60, 255)), width=1)
    return np.asarray(im.crop((side, side, side*2, side*2)), float)/255


def colored(tone, *rgb):
    return np.clip(tone[..., None]*np.array(rgb), 0, 1)


def steel(tint=(.56, .57, .6), worn=1, seed=1):
    """(color, normal, roughness, metal)"""
    s = 512
    cloud, fine, lines, dent = noise(s, 1.4, seed), noise(s, .7, seed+1), scratches(s, 160, seed), noise(s, 2.2, seed+2)
    dirt = np.clip((cloud-.70+.09*worn)*4, 0, 1)*min(1, worn)
    tone = .92+.16*(fine-.5)+lines*.25
    color = colored(tone, *tint)*(1-dirt[..., None]*.72)+colored(.5+fine*.5, .16, .11, .07)*dirt[..., None]*.6
    rough = np.clip(.3+.22*(cloud-.3)+.12*fine-lines*.1+dirt*.4, .16, 1)
    return color, bumps(dent*.9+fine*.05-lines*.02, 9), rough, 1-dirt*.55


def rings(tint=(.5, .5, .53)):
    s, n = 512, 10
    y, x = np.mgrid[0:s, 0:s]/s*n
    height = np.zeros((s, s))
    for row in range(2):
        # Rows overlap, each leaning over the next.
        u, v = (x+row*.5) % 1-.5, (y*2+row) % 2-1
        for shift in (-1, 0, 1):
            d = np.hypot(u+shift, v*.62)
            ring = np.sqrt(np.clip(1-((d-.4)/.115)**2, 0, 1))
            height = np.maximum(height, ring*(.62+.38*np.clip(-v*(1 if row else 1)+.3, 0, 1)))
    dark = np.clip(height*1.7, 0, 1)
    color = colored(.25+.85*dark, *tint)*dark[..., None]+.015
    return color, bumps(height, 2.6), np.clip(.85-.5*dark, .3, 1), np.clip(dark*1.4, 0, 1)


def weave(tint=(1, 1, 1), threads=64, seed=5, rough=.92):
    s = 512
    y, x = np.mgrid[0:s, 0:s]/s*2*np.pi*threads/2
    warp = np.where(np.sin(x)*np.sin(y) > 0, np.abs(np.sin(x)), np.abs(np.sin(y)))
    cloud, fine = noise(s, 1.5, seed), noise(s, .5, seed+1)
    tone = (.72+.22*warp+.12*(fine-.5))*(.93+.14*cloud)
    return colored(tone, *tint), bumps(warp*.6+fine*.6, 1.3), np.full((s, s), rough), np.zeros((s, s))


def hide(tint=(.27, .175, .105), seed=9):
    s = 512
    cloud, grain, crease = noise(s, 1.6, seed), noise(s, .85, seed+1), np.abs(noise(s, 1.25, seed+2)-.5)*2
    line = np.clip(crease*9, 0, 1)
    tone = (.6+.8*cloud)*(.86+.28*grain)*(.62+.38*line)
    return colored(tone, *tint), bumps(line*.5+grain*.8, 2.2), np.clip(.5+.3*cloud+.15*(1-line), 0, 1), np.zeros((s, s))


def pelt(tint=(.33, .24, .16), seed=14):
    s = 512
    hair, tuft = noise(s, .55, seed, (1, .09)), noise(s, 1.3, seed+1, (1, .3))
    tone = (.35+1.0*hair)*(.45+1.1*tuft)
    return colored(tone, *tint), bumps(hair*.9+tuft*2, 3.2), np.full((s, s), .95), np.zeros((s, s))


CLOTHS = {
    "plate": lambda: steel(worn=.5), "dark_plate": lambda: steel((.17, .17, .19), 1.4, 21), "brass": lambda: steel((.78, .56, .25), .6, 31), "iron": lambda: steel((.32, .31, .31), 1.7, 41),
    "mail": lambda: rings(), "cloth": lambda: weave((.95, .95, .95)), "linen": lambda: weave((.52, .45, .34), 48, 51), "wool": lambda: weave((.26, .24, .22), 40, 61),
    "leather": lambda: hide(), "dark_leather": lambda: hide((.13, .09, .065), 71), "fur": lambda: pelt(), "dark": lambda: (np.zeros((8, 8, 3))+.004, np.zeros((8, 8, 3))+[.5, .5, 1], np.ones((8, 8)), np.zeros((8, 8))),
    "bone": lambda: hide((.86, .78, .62), 81), "eye": lambda: eye(),
}


def eye(iris=(.95, .62, .08)):
    s = 128
    y, x = np.mgrid[0:s, 0:s]/s*2-1
    far, veins = np.hypot(x, y), noise(s, 1.2, 5)
    color = colored(.75+.3*veins, .80, .70, .50)
    ring = colored(.55+.9*noise(s, .9, 6)*np.clip(1.4-far*1.5, 0, 1), *iris)
    color = np.where((far < .52)[..., None], ring*np.clip((.54-far)*14, 0, 1)[..., None], color)
    color = np.where((np.hypot(x*2.6, y) < .40)[..., None], .004, color)
    return color, np.zeros((s, s, 3))+[.5, .5, 1], np.full((s, s), .12), np.zeros((s, s))


class Figure:
    """A skinned body taken apart into arrays, in the space of the figure."""
    def __init__(self, glb):
        self.glb, self.pose = glb, Pose(glb)
        j = glb.json
        node = next(n for n in j["nodes"] if "mesh" in n)
        self.joints = j["skins"][node["skin"]]["joints"]
        prims = j["meshes"][node["mesh"]]["primitives"]
        a = prims[0]["attributes"]
        self.p, self.uv = self._raw(a["POSITION"]), self._raw(a["TEXCOORD_0"])
        turn = np.array(node["rotation"])
        self.p, self.n = rotate(turn, self.p), rotate(turn, self._raw(a["NORMAL"]))
        joints, weights = self._raw(a["JOINTS_0"]).astype(int), self._raw(a["WEIGHTS_0"])
        self.w = np.zeros((len(self.p), len(glb.names)))
        for k in range(4):
            np.add.at(self.w, (np.arange(len(self.p)), np.array(self.joints)[joints[:, k]]), weights[:, k])
        self.w /= self.w.sum(1, keepdims=True)
        self.even, self.parts = None, [] # (material, corners, normals, uv, weights, triangles)
        self.ring = None # the strands of the first skirt: (places of their bones, height, length)
        self.body = {j["materials"][x["material"]]["name"].split("_")[-1]: self._raw(x["indices"]).astype(int).reshape(-1, 3) for x in prims}
        self.material = {m["name"].split("_")[-1]: i for i, m in enumerate(j["materials"])}
        self.r, self.o = self.pose.world()

    def _raw(self, index):
        g = self.glb
        a = g.json["accessors"][index]
        v = g.json["bufferViews"][a["bufferView"]]
        kind = {5120: "i1", 5121: "u1", 5122: "<i2", 5123: "<u2", 5125: "<u4", 5126: "<f4"}[a["componentType"]]
        wide = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[a["type"]]
        x = np.frombuffer(g.bin, kind, a["count"]*wide, v["byteOffset"]+a.get("byteOffset", 0)).reshape(-1, wide).astype(float)
        return x/np.iinfo(np.dtype(kind)).max if a.get("normalized") else x

    def at(self, bone):
        return self.pose.at(bone)

    def below(self, *bones):
        """These bones and everything that hangs on them."""
        roots, found = {self.at(b) for b in bones}, set()
        for i in range(len(self.glb.names)):
            k = i
            while k >= 0 and k not in roots:
                k = self.glb.parent[k]
            if k >= 0:
                found.add(i)
        return sorted(found)

    # ---- what hangs on it

    def strand(self, name, points, above):
        """Bones in a row through these points, but for the last, which is only their end. Springs swings them. above: the bone they hang on. Returns their places."""
        g, up, made = self.glb, self.at(above), []
        for i, p in enumerate(points[:-1]):
            k = len(g.names)
            turn, at = inv(self.r[up]), rotate(inv(self.r[up]), np.asarray(p, float)-self.o[up])
            g.names.append(f"{name} {i+1}")
            g.parent.append(up)
            g.rest_r, g.rest_t = np.vstack([g.rest_r, turn]), np.vstack([g.rest_t, at])
            g.json["nodes"].append({"name": g.names[k], "rotation": turn.tolist(), "translation": at.tolist()})
            g.json["nodes"][up].setdefault("children", []).append(k)
            self.joints.append(k)
            self.r, self.o = np.vstack([self.r, [0, 0, 0, 1.]]), np.vstack([self.o, p])
            made.append(k)
            up = k
        self.w = np.pad(self.w, ((0, 0), (0, len(made))))
        self.pose = Pose(g)
        return made

    def hung(self, strands, across, along, above, closed=False):
        """Weights of cloth on strands side by side. across: at which strand, along: at which of its bones, both with parts between them. Above the first bone it stays with above."""
        across, along, w = np.asarray(across, float), np.asarray(along, float), np.zeros((len(across), len(self.glb.names)))
        n, m, rows = len(strands), len(strands[0]), np.arange(len(across))
        left = np.floor(across).astype(int)
        for k, share in ((left, 1-(across-left)), (left+1, across-left)):
            k = k % n if closed else np.clip(k, 0, n-1)
            v = np.clip(along-.5, -1, m-1)
            low = np.floor(v).astype(int)
            for b, part in ((low, 1-(v-low)), (low+1, v-low)):
                bone = np.where(b < 0, self.at(above), np.array(strands)[k, np.clip(b, 0, m-1)])
                np.add.at(w, (rows, bone), share*part)
        return w

    # ---- another build

    def reshape(self, scales, tall=1):
        """Bones and the flesh around them grow: scales gives (along, across the figure, front to back) for bones by name; a limb takes along and thick."""
        glb, old = self.glb, (self.r, self.o)
        size = np.ones((len(glb.names), 3))
        size *= tall
        for name, s in scales.items():
            s = np.array(s)*tall
            sides = [f"{x}{name[1:]}" for x in "LR"] if name.startswith("*") else [name]
            for b in sides:
                size[self.at(b)] = s if len(s) == 3 else (s[0], s[1], s[1])
        trunk = [self.at(b) for b in ("Pelvis", "Spine", "Spine1", "Spine2", "Neck", "Head")]
        for i in trunk: # their own axes are up, forwards, across
            size[i] = size[i][[0, 2, 1]]
        given = {self.at(b) for n in scales for b in ([f"{x}{n[1:]}" for x in "LR"] if n.startswith("*") else [n])}
        for i, up in enumerate(glb.parent): # fingers go with their hand, a nose with its head
            if i not in given and up >= 0 and (up in given or np.ptp(size[up]) == 0 and size[up][0] != tall) and "Clavicle" not in glb.names[i] and "Thigh" not in glb.names[i]:
                size[i] = size[up].mean()
        for i, up in enumerate(glb.parent):
            if up >= 0:
                glb.rest_t[i] = glb.rest_t[i]*size[up]
        hips, foot = self.at("Bip01"), self.at("L Foot")
        fresh = Pose(glb)
        _, o = fresh.world()
        before, after = old[1][hips][1]-old[1][foot][1], o[hips][1]-o[foot][1]
        foot_high = old[1][foot][1]*size[foot][0]
        grown = (after+foot_high)/old[1][hips][1]
        clips = [(a["name"], *glb.clip(a["name"])) for a in glb.json["animations"]]
        glb.rest_t[hips] = glb.rest_t[hips]*grown
        for i, n in enumerate(glb.json["nodes"]):
            n["translation"] = glb.rest_t[i].tolist()
        for name, r, t in clips:
            t[:, [i for i in range(len(glb.names)) if i != hips]] = glb.rest_t[[i for i in range(len(glb.names)) if i != hips]]
            t[:, hips] *= grown
            glb.write(name, r, t)
        self.pose = Pose(glb)
        self.r, self.o = self.pose.world()
        out = np.zeros_like(self.p)
        normal = np.zeros_like(self.n)
        for b in np.nonzero(self.w.sum(0))[0]:
            local = rotate(inv(old[0][b]), self.p-old[1][b])*size[b]
            out += self.w[:, b:b+1]*(rotate(self.r[b], local)+self.o[b])
            normal += self.w[:, b:b+1]*rotate(self.r[b], rotate(inv(old[0][b]), self.n)/size[b])
        self.p, self.n = out, normal/np.linalg.norm(normal, axis=1, keepdims=True)

    def push(self, center, radius, by):
        """Move the flesh around a point, for bellies, humps and noses. by is a vector, or a length outwards."""
        d = self.p-np.asarray(center, float)
        k = np.clip(1-np.linalg.norm(d/np.asarray(radius, float), axis=1), 0, 1)
        k = (k*k*(3-2*k))[:, None]
        self.p = self.p+k*(np.asarray(by, float) if np.ndim(by) else by*d/np.maximum(1e-6, np.linalg.norm(d, axis=1, keepdims=True)))

    # ---- what the body keeps

    def flesh(self, *bones):
        """Which corners hang mostly on these bones or what is below them."""
        return self.w[:, self.below(*bones)].sum(1) > .5

    def smooth(self):
        """Normals of the whole body as it is now, without a step where its pictures meet."""
        if self.even is None or self.even[0] is not self.p:
            _, same = np.unique(np.round(self.p, 4), axis=0, return_inverse=True)
            same, f = same.ravel(), np.concatenate(list(self.body.values()))
            a, b, c = (self.p[f[:, i]] for i in range(3))
            flat, n = np.cross(b-a, c-a), np.zeros((same.max()+1, 3))
            for i in range(3):
                np.add.at(n, same[f[:, i]], flat)
            self.even = self.p, (n/np.maximum(1e-12, np.linalg.norm(n, axis=1, keepdims=True)))[same]
        return self.even[1]

    def keep(self, part, material=None, where=None, out=0, tile=None):
        """Triangles of the body itself, perhaps as another material and a little thicker, such as trousers."""
        f = self.body[part]
        if where is not None:
            good = where(self.p)
            f = f[good[f].all(1)]
        used, f = np.unique(f, return_inverse=True)
        f = f.reshape(-1, 3)
        p = self.p[used]
        n = self.smooth()[used]
        swell = out(p) if callable(out) else out
        p = p+n*np.reshape(swell, (-1, 1)) if np.ndim(swell) else p+n*swell
        uv = self.uv[used]
        if tile: # about the size on the body that one turn of the image covers
            a, b = p[f[:, 1]]-p[f[:, 0]], p[f[:, 2]]-p[f[:, 0]]
            c, d = uv[f[:, 1]]-uv[f[:, 0]], uv[f[:, 2]]-uv[f[:, 0]]
            uv = uv*np.sqrt(np.linalg.norm(np.cross(a, b), axis=1).sum()/np.abs(c[:, 0]*d[:, 1]-c[:, 1]*d[:, 0]).sum())/tile
        self.parts.append((material or part, p, n, uv, self.w[used], f))

    # ---- things around it

    def wrap(self, material, start, end, rows, turns, out, bones=None, rigid=None, arc=(-180, 180), low=None, high=None, tile=.3, soft=1.5, limit=None, edge=.012, closed=None, taper=None):
        """A smooth surface around the line from start to end, that lies out metres above the body. bones: whose flesh it covers. rigid: a bone that carries
        all of it, such as a plate; without, it bends with the body. arc in degrees, 0 is the front (or the outside of an arm). low and high cut its ends:
        functions of the angle that give 0..1 along the line. edge: how thick its rims look. taper(s, angle) adds metres. limit: the largest radius of flesh it looks at."""
        start, end = np.asarray(start, float), np.asarray(end, float)
        length = np.linalg.norm(end-start)
        axis = (end-start)/length
        front = np.array([0, 0, 1.]) if abs(axis[1]) > .5 or bones is None else np.array([0, 1., 0])
        front = front-axis*(front@axis)
        front /= np.linalg.norm(front)
        side = np.cross(axis, front)*(1 if axis[1] >= 0 else -1) # positive angles go to the left of the figure
        closed = arc == (-180, 180) if closed is None else closed
        angles = np.radians(np.linspace(arc[0], arc[1], turns+1))
        # How far the body reaches out in every direction
        wide, tall = 48, max(6, rows*2)
        reach = np.zeros((tall, wide))
        if bones is not None:
            chosen = self.w[:, self.below(*bones) if isinstance(bones, tuple) else bones].sum(1) > .5
            f = np.concatenate(list(self.body.values()))
            f = f[chosen[f].all(1)]
            mix = np.random.default_rng(3).dirichlet((1, 1, 1), 24)
            cloud = np.einsum("km,fmc->fkc", mix, self.p[f]).reshape(-1, 3)
            d = cloud-start
            s, x, y = d@axis/length, d@front, d@side
            far, turn = np.hypot(x, y), np.arctan2(y, x)
            good = (s > -.03) & (s < 1.03) & (far < (limit or 9))
            row, col = np.clip((s[good]*tall).astype(int), 0, tall-1), ((turn[good]/(2*np.pi)+.5)*wide).astype(int) % wide
            np.maximum.at(reach, (row, col), far[good])
            for _ in range(60): # fill what nothing was found for from its neighbours
                empty = reach == 0
                if not empty.any():
                    break
                near = [np.roll(reach, k, 1) for k in (1, -1)]+[np.vstack([reach[1:], reach[-1:]]), np.vstack([reach[:1], reach[:-1]])]
                total, count = sum(near), sum(n > 0 for n in near)
                reach = np.where(empty & (count > 0), total/np.maximum(1, count), reach)
            for _ in range(int(soft*2)):
                around = np.maximum(reach, (np.roll(reach, 1, 1)+np.roll(reach, -1, 1))/2)
                reach = around*.5+(np.vstack([around[1:], around[-1:]])+np.vstack([around[:1], around[:-1]]))*.25
        lowest, highest = (low or (lambda a: 0*a))(np.degrees(angles)), (high or (lambda a: 0*a+1))(np.degrees(angles))
        grid, uv = np.zeros((rows+1, turns+1, 3)), np.zeros((rows+1, turns+1, 2))
        for i in range(rows+1):
            s = lowest+(highest-lowest)*i/rows
            u = (angles/(2*np.pi)+.5)*wide-.5
            v = np.clip(s*tall-.5, 0, tall-1)
            c0, r0 = np.floor(u).astype(int), np.floor(v).astype(int)
            cu, rv, r1 = u-c0, v-r0, np.minimum(r0+1, tall-1)
            body = (reach[r0, c0 % wide]*(1-cu)+reach[r0, (c0+1) % wide]*cu)*(1-rv)+(reach[r1, c0 % wide]*(1-cu)+reach[r1, (c0+1) % wide]*cu)*rv
            r = body+(out(s, np.degrees(angles)) if callable(out) else out)+(taper(s, np.degrees(angles)) if taper else 0)
            grid[i] = start+axis*(s*length)[:, None]+(front*np.cos(angles)[:, None]+side*np.sin(angles)[:, None])*r[:, None]
            uv[i] = np.stack([angles*max(.05, float(np.mean(r))), s*length], 1)/tile
        self.sheet(material, grid, uv, self.carried(rigid), closed, edge, outward=(start, axis))
        return grid

    def carried(self, rigid):
        if rigid is None:
            return None
        w = np.zeros(len(self.glb.names))
        for b, k in (rigid.items() if isinstance(rigid, dict) else ((rigid, 1),)):
            w[self.at(b)] = k
        return w

    def sheet(self, material, grid, uv, weights=None, closed=False, edge=.01, outward=None):
        """A grid of points as a surface with rims. weights: one set for all, or None to bend like the body under it."""
        rows, turns = grid.shape[0]-1, grid.shape[1]-1
        def tangents(g):
            du = np.zeros_like(g)
            du[:, 1:-1] = g[:, 2:]-g[:, :-2]
            du[:, 0], du[:, -1] = (g[:, 1]-g[:, -2], g[:, 1]-g[:, -2]) if closed else (g[:, 1]-g[:, 0], g[:, -1]-g[:, -2])
            dv = np.zeros_like(g)
            dv[1:-1] = g[2:]-g[:-2]
            dv[0], dv[-1] = g[1]-g[0], g[-1]-g[-2]
            n = np.cross(du, dv)
            return n/np.maximum(1e-9, np.linalg.norm(n, axis=2, keepdims=True))
        n = tangents(grid)
        k = (turns+1)*np.arange(rows)[:, None]+np.arange(turns)
        a, b, c, d = (x.ravel() for x in (k, k+1, k+turns+2, k+turns+1))
        f = np.concatenate([np.stack([a, b, c], 1), np.stack([a, c, d], 1)])
        if outward is not None:
            start, axis = outward
            v = grid-start
            v = v-axis*(v@axis)[..., None]
            if np.sum(n*v) < 0:
                n, f = -n, f[:, ::-1]
        p, nn, t = [grid.reshape(-1, 3)], [n.reshape(-1, 3)], [uv.reshape(-1, 2)]
        faces, start_at = [f], (rows+1)*(turns+1)
        flip = f[0][1] != a[0]+1
        rims = [(grid[0], n[0], uv[0], grid[1], 1), (grid[-1], n[-1], uv[-1], grid[-2], 0)]
        if not closed:
            rims += [(grid[:, 0], n[:, 0], uv[:, 0], grid[:, 1], 0), (grid[:, -1], n[:, -1], uv[:, -1], grid[:, -2], 1)]
        for line, up, tex, inner, way in rims if edge else []:
            m, away = len(line), line-inner
            away = away/np.maximum(1e-9, np.linalg.norm(away, axis=1, keepdims=True))
            p += [line, line-up*edge]
            nn += [away*.8+up*.6, away]
            t += [tex, tex+edge]
            q = np.arange(m-1)+start_at
            g = np.concatenate([np.stack([q, q+1, q+m+1], 1), np.stack([q, q+m+1, q+m], 1)])
            faces.append(g if bool(way) == flip else g[:, ::-1])
            start_at += 2*m
        p, nn, t = np.concatenate(p), np.concatenate(nn), np.concatenate(t)
        self.add(material, p, nn/np.maximum(1e-9, np.linalg.norm(nn, axis=1, keepdims=True)), t, weights if weights is not None else self.skin(p), np.concatenate(faces))

    def skin(self, p, among=None, reach=6):
        """Weights like those of the body close by."""
        have = np.arange(len(self.p)) if among is None else np.nonzero(self.w[:, self.below(*among)].sum(1) > .5)[0]
        out = np.zeros((len(p), self.w.shape[1]))
        for i in range(0, len(p), 400):
            d = np.linalg.norm(p[i:i+400, None]-self.p[None, have], axis=2)
            near = np.argpartition(d, reach, 1)[:, :reach]
            k = 1/(np.take_along_axis(d, near, 1)+.004)**2
            out[i:i+400] = np.einsum("nk,nkb->nb", k/k.sum(1, keepdims=True), self.w[have][near])
        return out

    def add(self, material, p, n, uv, w, f):
        if np.ndim(w) == 1:
            w = np.repeat(w[None], len(p), 0)
        self.parts.append((material, p, n, uv, w, f))

    def lathe(self, material, center, rings, turns, bone, tile=.2, shape=None, edge=.008, arc=(-180, 180), turn=None):
        """Something round carried by a bone: rings of (height, across, front to back) around center. shape(angle, row) scales the radius."""
        angles = np.radians(np.linspace(arc[0], arc[1], turns+1))
        grid, uv = np.zeros((len(rings), turns+1, 3)), np.zeros((len(rings), turns+1, 2))
        along = 0
        for i, (y, rx, rz) in enumerate(rings):
            k = shape(np.degrees(angles), i) if shape else 1
            grid[i] = np.stack([np.sin(angles)*rx*k, np.full(turns+1, y), np.cos(angles)*rz*k], 1)
            if i:
                along += np.linalg.norm(grid[i, 0]-grid[i-1, 0])
            uv[i] = np.stack([angles*max(.04, (rx+rz)/2), np.full(turns+1, along)], 1)/tile
        if turn is not None:
            grid = rotate(turn, grid)
        self.sheet(material, grid+center, uv, self.carried(bone), arc == (-180, 180), edge, outward=(np.asarray(center, float), rotate(turn, np.array([0, 1., 0])) if turn is not None else np.array([0, 1., 0])))

    def box(self, material, center, size, bone, turn=None, bevel=.2):
        s = np.array([[x, y, z] for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)])*np.asarray(size)/2
        quads = [((0, 1, 3, 2), (-1, 0, 0)), ((4, 6, 7, 5), (1, 0, 0)), ((0, 4, 5, 1), (0, -1, 0)), ((2, 3, 7, 6), (0, 1, 0)), ((0, 2, 6, 4), (0, 0, -1)), ((1, 5, 7, 3), (0, 0, 1))]
        p, n, f = [], [], []
        for q, way in quads:
            k = len(p)
            p += [s[i] for i in q]
            n += [np.array(way, float)]*4
            f += [(k, k+1, k+2), (k, k+2, k+3)]
        p, n = np.array(p), np.array(n)
        if turn is not None:
            p, n = rotate(turn, p), rotate(turn, n)
        self.add(material, p+center, n, np.tile([[0, 0], [1, 0], [1, 1], [0, 1.]], (6, 1))*.2, self.carried(bone), np.array(f))

    def ball(self, material, center, radius, bone, squash=(1, 1, 1), rows=6, turns=10):
        self.lathe(material, center, [(-np.cos(a)*radius*squash[1], np.sin(a)*radius*squash[0], np.sin(a)*radius*squash[2]) for a in np.linspace(.02, np.pi-.02, rows+1)], turns, bone, edge=0)

    def spike(self, material, base, tip, radius, bone, turns=8, bend=None):
        base, tip = np.asarray(base, float), np.asarray(tip, float)
        axis = (tip-base)/np.linalg.norm(tip-base)
        a = np.cross(axis, [0, 0, 1.] if abs(axis[2]) < .8 else [1., 0, 0])
        a /= np.linalg.norm(a)
        b = np.cross(axis, a)
        rows, angles = 5, np.linspace(0, 2*np.pi, turns+1)
        grid, uv = np.zeros((rows+1, turns+1, 3)), np.zeros((rows+1, turns+1, 2))
        for i in range(rows+1):
            k = i/rows
            mid = base+(tip-base)*k+(np.asarray(bend, float)*4*k*(1-k) if bend is not None else 0)
            grid[i] = mid+(a*np.cos(angles)[:, None]+b*np.sin(angles)[:, None])*radius*max(.03, (1-k)**.8)
            uv[i] = np.stack([angles/np.pi*.5, np.full(turns+1, k)], 1)
        self.sheet(material, grid, uv, self.carried(bone), True, 0, outward=(base, axis))

    def eyes(self, radius, out=0):
        """New eyeballs over the painted ones, that stand out metres in front of the face."""
        head = self.p[np.unique(self.body["head"])]
        for side in "LR":
            c, way = self.o[self.at(side+"Eye")], rotate(self.r[self.at(side+"Eye")], np.array([1., 0, 0]))
            d = head-c
            lid = d[np.linalg.norm(d-np.outer(d@way, way), axis=1) < radius*.6]@way
            c = c+way*(lid.max()-radius)
            across = np.cross([0, 1., 0], way)
            up = np.cross(way, across)
            rows, turns = 6, 14
            grid, uv, a = np.zeros((rows+1, turns+1, 3)), np.zeros((rows+1, turns+1, 2)), np.linspace(0, 2*np.pi, turns+1)
            for i in range(rows+1):
                b = i/rows*np.pi*.55+.001
                r = np.sin(b)
                grid[i] = c+way*(np.cos(b)*radius+out)+(across*np.cos(a)[:, None]+up*np.sin(a)[:, None])*r*radius
                uv[i] = .5+.5*np.stack([np.cos(a), np.sin(a)], 1)*min(1, i/rows*1.15)
            self.sheet("eye", grid, uv, self.carried(side+"Eye"), True, 0, outward=(c-way*radius*4, up))

    # ---- back into the file

    def images(self, colors=None):
        """Pictures for all materials that are not of the body. colors: a tint for a material by name."""
        j = self.glb.json
        def picture(a, kind="JPEG"):
            b = io.BytesIO()
            Image.fromarray(np.uint8(np.clip(a, 0, 1)*255+.5)).save(b, kind, quality=84)
            j["images"].append({"bufferView": self.glb.view(b.getvalue()), "mimeType": "image/jpeg"})
            j["textures"].append({"source": len(j["images"])-1})
            return {"index": len(j["textures"])-1}
        for name in dict.fromkeys(p[0] for p in self.parts):
            if name in self.material:
                continue
            color, normal, rough, metal = CLOTHS[name.split(".")[0]]()
            m = {"name": name.split(".")[-1], "pbrMetallicRoughness": {"baseColorTexture": picture(color), "metallicRoughnessTexture": picture(np.stack([np.ones_like(rough), rough, metal], 2)),
                 "metallicFactor": 1 if metal.max() > .5 else 0, "baseColorFactor": [*(colors or {}).get(name, (1, 1, 1)), 1]}, "normalTexture": picture(normal), "doubleSided": name.split(".")[0] in ("cloth", "linen", "wool", "fur", "leather", "dark_leather")}
            j["materials"].append(m)
            self.material[name] = len(j["materials"])-1

    def finish(self, colors=None):
        self.images(colors)
        g, j = self.glb, self.glb.json
        def put(a, kind, shape, dtype, **more):
            j["accessors"].append({"bufferView": g.view(a.astype(dtype).tobytes()), "componentType": kind, "count": len(a), "type": shape, **more})
            return len(j["accessors"])-1
        node = next(n for n in j["nodes"] if "mesh" in n)
        index = np.full(len(g.names), -1)
        index[self.joints] = np.arange(len(self.joints))
        prims = []
        for name in dict.fromkeys(p[0] for p in self.parts):
            mine = [p for p in self.parts if p[0] == name]
            base = np.cumsum([0]+[len(p[1]) for p in mine])
            p, n, uv = (np.concatenate([x[i] for x in mine]) for i in (1, 2, 3))
            w = np.concatenate([np.pad(x[4], ((0, 0), (0, len(g.names)-x[4].shape[1]))) for x in mine]) # some were made before there were strands
            f = np.concatenate([x[5]+b for x, b in zip(mine, base)])
            w = np.where(index[None] >= 0, w, 0)
            best = np.argsort(-w, 1)[:, :4]
            k = np.take_along_axis(w, best, 1)
            k = k/np.maximum(1e-9, k.sum(1, keepdims=True))
            a = {"POSITION": put(p, 5126, "VEC3", "<f4", min=p.min(0).tolist(), max=p.max(0).tolist()), "NORMAL": put(n, 5126, "VEC3", "<f4"), "TEXCOORD_0": put(uv, 5126, "VEC2", "<f4"),
                 "JOINTS_0": put(np.maximum(0, index[best]), 5123, "VEC4", "<u2"), "WEIGHTS_0": put(k, 5126, "VEC4", "<f4")}
            prims.append({"attributes": a, "indices": put(f.ravel(), 5125, "SCALAR", "<u4"), "material": self.material[name]})
        j["meshes"] = [{"primitives": prims}]
        node["mesh"], node["rotation"] = 0, [0, 0, 0, 1]
        node["translation"] = [0, 0, 0]
        i = g.json["nodes"].index(node)
        g.rest_r[i], g.rest_t[i] = [0, 0, 0, 1], [0, 0, 0]
        m = np.zeros((len(self.joints), 4, 4))
        for k, b in enumerate(self.joints):
            turn = rotate(inv(self.r[b]), np.eye(3)).T
            m[k, :3, :3], m[k, :3, 3], m[k, 3, 3] = turn, -turn@self.o[b], 1
        j["skins"][node["skin"]]["inverseBindMatrices"] = put(m.transpose(0, 2, 1).reshape(-1, 16), 5126, "MAT4", "<f4")
        used = sorted({p["material"] for p in prims})
        j["materials"] = [j["materials"][i] for i in used]
        for p in prims:
            p["material"] = used.index(p["material"])
        return g


def repaint(glb, material, change):
    """Change the colour picture of a material of the body: change gets and returns numbers from 0 to 1."""
    j = glb.json
    m = next(m for m in j["materials"] if m["name"].split("_")[-1] == material)
    image = j["images"][j["textures"][m["pbrMetallicRoughness"]["baseColorTexture"]["index"]]["source"]]
    v = j["bufferViews"][image["bufferView"]]
    a = np.asarray(Image.open(io.BytesIO(glb.bin[v["byteOffset"]:v["byteOffset"]+v["byteLength"]])).convert("RGB"), float)/255
    b = io.BytesIO()
    Image.fromarray(np.uint8(np.clip(change(a), 0, 1)*255+.5)).save(b, "JPEG", quality=88, subsampling=0)
    image |= {"bufferView": glb.view(b.getvalue()), "mimeType": "image/jpeg"}


def chart(f, part, side=512):
    """Which place of the body every spot of its picture shows, and which spots show any."""
    where, seen = np.zeros((side, side, 3)), np.zeros((side, side), bool)
    for t in f.body[part]:
        uv = f.uv[t]*side-.5
        lo, hi = np.floor(uv.min(0)).astype(int), np.ceil(uv.max(0)).astype(int)+1
        x, y = np.meshgrid(np.arange(lo[0], hi[0]), np.arange(lo[1], hi[1]))
        (ax, ay), (bx, by), (cx, cy) = uv
        d = (by-cy)*(ax-cx)+(cx-bx)*(ay-cy)
        if abs(d) < 1e-9:
            continue
        a, b = ((by-cy)*(x-cx)+(cx-bx)*(y-cy))/d, ((cy-ay)*(x-cx)+(ax-cx)*(y-cy))/d
        good = (a > -.02) & (b > -.02) & (a+b < 1.02)
        k = np.stack([a[good], b[good], 1-a[good]-b[good]], 1)
        where[y[good] % side, x[good] % side], seen[y[good] % side, x[good] % side] = k@f.p[t], True
    solid = seen.copy()
    for _ in range(12): # a margin, so that nothing foreign bleeds in at the edges
        for shift, axis in ((1, 0), (-1, 0), (1, 1), (-1, 1)):
            near, there = np.roll(solid, shift, axis), np.roll(where, shift, axis)
            take = near & ~solid
            where[take], solid = there[take], solid | take
    return where, solid


def hided(f, part, tone, seed):
    """Human skin into that of a monster: another colour, spots, and neither hair nor beard. Call it before the body changes its shape."""
    where, solid = chart(f, part)
    rng = np.random.default_rng(seed)
    spots = np.zeros(where.shape[:2])
    for k in range(48): # waves in all directions through the body make clouds without a seam
        way, size = rng.standard_normal(3), 16*1.6**(k//8)
        spots += np.sin(where@(way/np.linalg.norm(way))*size+rng.uniform(0, 7))/1.35**(k//8)
    spots = np.clip(spots/14+.5, 0, 1)
    def grow(a, shape):
        return np.asarray(Image.fromarray(np.uint8(np.clip(a, 0, 1)*255)).resize(shape, Image.BICUBIC), float)/255
    def change(a):
        light, shape = a@[.3, .59, .11], (a.shape[1], a.shape[0])
        inside, soft = grow(solid.astype(float), shape), lambda x: np.asarray(Image.fromarray(np.uint8(np.clip(x, 0, 1)*255)).filter(ImageFilter.GaussianBlur(a.shape[1]/70)), float)/255
        around = soft(light*inside)/np.maximum(.02, soft(inside))
        l = np.clip(light/np.maximum(.04, around), .3, 1.6)*(.56+.1*np.clip(around, .45, .75)) # the same everywhere, or head and body would not match
        return l[..., None]**1.25*np.array(tone)*(.62+.76*grow(spots, shape)[..., None])+np.clip(a-light[..., None], -.1, .1)*.3
    repaint(f.glb, part, change)


# ---- the figures

def limbs(f):
    """The joints that armour goes by, for the left and the right side."""
    o = f.o
    return {side: {n: o[f.at(f"{side} {b}")] for n, b in dict(shoulder="UpperArm", elbow="Forearm", wrist="Hand", knuckle="Finger2", hip="Thigh", knee="Calf", ankle="Foot", toe="Toe0").items()} for side in "LR"}


def boots(f, material, top=.45, out=.012, cuff=None):
    for side, j in limbs(f).items():
        up = j["ankle"]+(j["knee"]-j["ankle"])*top
        f.wrap(material, j["ankle"]*[1, 0, 1]+[0, f.o[f.at("L Foot")][1]*.55, 0], up, 6, 16, out, bones=(f"{side} Calf",), tile=.25, taper=lambda s, a: .006*np.sin(s*9))
        f.keep("body", material, where=lambda p, k=np.sign(j["ankle"][0]), h=j["ankle"][1]*1.05: (p[:, 1] < h) & (p[:, 0]*k > 0), out=lambda p: .008+.004*(p[:, 1] < .03), tile=.25)
        if cuff:
            f.wrap(cuff, up-(j["knee"]-j["ankle"])*.12, up+(j["knee"]-j["ankle"])*.05, 3, 16, out+.018, bones=(f"{side} Calf",), tile=.18, taper=lambda s, a: .014*np.sin(np.pi*np.clip(s, 0, 1)))


def skirt(f, material, top, length, out=.02, flare=.1, split=0, tile=.3, rows=9, turns=36, ragged=0, arc=(-180, 180)):
    """Cloth that hangs from the hips. Its strands follow the legs by themselves, and swing with Springs. A second one lies on the strands of the first."""
    rng = np.random.default_rng(int(length*1000))
    tear = np.convolve(np.concatenate([[0]*2, rng.uniform(0, 1, turns+1), [0]*2]), [.25, .5, .25], "same")[2:-2]*ragged
    tear[-1] = tear[0]
    hips = f.w[:, [f.at(b) for b in ("Pelvis", "Spine", "L Thigh", "R Thigh")]].sum(1) > .6
    ring = f.p[hips & (np.abs(f.p[:, 1]-top) < .06)]
    wide, deep = np.percentile(np.abs(ring[:, 0]), 98)+out, (np.percentile(ring[:, 2], 99)-np.percentile(ring[:, 2], 1))/2+out
    middle = (np.percentile(ring[:, 2], 99)+np.percentile(ring[:, 2], 1))/2
    angles = np.radians(np.linspace(arc[0], arc[1], turns+1))
    grid, uv = np.zeros((rows+1, turns+1, 3)), np.zeros((rows+1, turns+1, 2))
    def out_at(a, s, fold=1):
        belly = np.maximum(0, .022*np.sin(min(1, s*2.2)*np.pi))
        return np.sin(a)*(wide+flare*s+belly)*fold, np.cos(a)*(deep+flare*s*.95+belly)*fold+middle
    for i in range(rows+1):
        s = i/rows
        x, z = out_at(angles, s, 1+.05*s*np.sin(angles*9+1)+.03*s*np.sin(angles*5))
        grid[i] = np.stack([x, top-length*s*(1-tear*s), z], 1)
        uv[i] = np.stack([angles*wide, np.full(turns+1, s*length)], 1)/tile
    if f.ring is None:
        strands = []
        for k in range(8):
            a = k*np.pi/4
            points = [np.array([x, top-length*s, z]) for s in (.10, .40, .70, 1) for x, z in [out_at(a, s)]]
            strands.append(f.strand(f"Skirt {'ABCDEFGH'[k]}", points, "Pelvis" if k % 4 == 0 else "L Thigh" if k < 4 else "R Thigh"))
        f.ring = strands, top-length*.1, length*.9
    strands, start, long = f.ring
    p = grid.reshape(-1, 3)
    weights = f.hung(strands, np.tile(angles, rows+1)/(np.pi/4), (start-p[:, 1])/long*3, "Pelvis", True)
    k = len(f.parts)
    f.sheet(material, grid, uv, np.zeros(len(f.glb.names)), arc == (-180, 180), 0, outward=(np.array([0, top, middle]), np.array([0, 1., 0])))
    f.parts[k] = (*f.parts[k][:4], weights, f.parts[k][5])


def cape(f, material, top, hem, shoulders=.19, wide=.36, out=.03, tile=.4, rows=14, turns=20, ragged=0):
    """Cloth from shoulder to shoulder that falls down the back. top and hem are heights."""
    rng = np.random.default_rng(8)
    tear = np.convolve(rng.uniform(0, 1, turns+3), [.25, .5, .25], "valid")*ragged
    solid = np.concatenate([p[1] for p in f.parts])
    a, grid, uv, back = np.linspace(-1, 1, turns+1), np.zeros((rows+1, turns+1, 3)), np.zeros((rows+1, turns+1, 2)), 9
    line = []
    for i in range(rows+1):
        s = i/rows
        y, half = top+(hem-top)*s, shoulders+(wide-shoulders)*s**.8
        near = solid[(np.abs(solid[:, 1]-y) < .05) & (np.abs(solid[:, 0]) < half)]
        back = min(back, (np.percentile(near[:, 2], 1) if len(near) else 9)-out)
        line.append(back)
    line = np.convolve(np.pad(line, 2, "edge"), [.1, .2, .4, .2, .1], "valid")
    for i in range(rows+1):
        s = i/rows
        half = shoulders+(wide-shoulders)*s**.8
        fold = min(1, s*3)*(.020*np.cos(a*11)+.010*np.cos(a*19+1))*(.5+s)
        grid[i] = np.stack([a*half, top+(hem-top)*s*(1-tear*s)-.05*np.abs(a)**2.2*(1-s)**3, line[i]+fold+np.abs(a)**2.4*(.17*(1-s)**2+.05)], 1)
        uv[i] = np.stack([a*wide, np.full(turns+1, s*(top-hem))], 1)/tile
    strands, count, bones = [], 5, 4
    for k in range(count):
        c = -1+2*k/(count-1)
        points = []
        for b in range(bones+1):
            v = (.06+.94*b/bones)*rows
            r0 = min(rows-1, int(v))
            row = grid[r0]*(1-(v-r0))+grid[r0+1]*(v-r0)
            points.append(np.array([np.interp(c, a, row[:, x]) for x in range(3)]))
        strands.append(f.strand(f"Cape {'ABCDE'[k]}", points, "Spine2"))
    weights = f.hung(strands, np.tile((a+1)/2*(count-1), rows+1), (np.repeat(np.arange(rows+1), turns+1)/rows-.06)/.94*bones, "Spine2")
    k = len(f.parts)
    f.sheet(material, grid, uv, np.zeros(len(f.glb.names)), False, 0, outward=(np.array([0, top, .3]), np.array([0, 1., 0])))
    f.parts[k] = (*f.parts[k][:4], weights, f.parts[k][5])
    return grid


def belt(f, material, height, wide=.045, out=.03, buckle="brass"):
    g = f.wrap(material, [0, height-wide/2, f.o[f.at("Pelvis")][2]], [0, height+wide/2, f.o[f.at("Pelvis")][2]], 2, 36, out, bones=[f.at("Pelvis"), f.at("Spine"), f.at("Spine1"), f.at("L Thigh"), f.at("R Thigh")], tile=.2, soft=4)
    if buckle:
        front = g[1, len(g[1])//2]
        f.box(buckle, front+[0, 0, .003], [.055, wide*1.25, .014], "Pelvis")


TRUNK = ("Spine", "Spine1", "Spine2", "Neck")


def trunk(f):
    return [f.at(b) for b in ("Pelvis", "Spine", "Spine1", "Spine2", "Neck", "L Clavicle", "R Clavicle")]


def knight(glb):
    f = Figure(glb)
    o, hip = f.o, f.o[f.at("Pelvis")][1]
    neck, head, chest = o[f.at("Neck")], o[f.at("Head")], o[f.at("Spine2")]
    # Mail under everything, but not on the hands and feet
    hands = f.flesh("L Hand", "R Hand")
    f.keep("body", "mail", out=.007, tile=.16, where=lambda p: (p[:, 1] > .14) & ~hands)
    f.keep("body", "leather", out=.005, tile=.2, where=lambda p: hands)
    f.wrap("mail", [0, neck[1]-.045, neck[2]-.012], [0, head[1]+.05, head[2]+.004], 7, 30, .016, bones=[f.at("Neck"), f.at("Head")], limit=.10, tile=.16, rigid={"Spine2": .55, "Neck": .45},
           taper=lambda s, a: (.088+.030*np.abs(np.sin(np.radians(a))))*np.clip(1-s*1.5, 0, 1)**1.3)
    # The surcoat: open at the arms, long to the knees
    f.wrap("cloth", [0, hip+.0, -.01], [0, chest[1]+.17, -.02], 12, 36, .026, bones=trunk(f), tile=.3, soft=5, limit=.24, high=lambda a: 1-.30*np.exp(-((np.abs(np.abs(a)-90))/34)**4), edge=.006)
    skirt(f, "cloth", hip+.05, .54, out=.026, flare=.085, tile=.3)
    # A cross on the chest
    for low, high, wide in ((.44, .80, 11), (.60, .69, 27)):
        f.wrap("linen.emblem", [0, hip, -.01], [0, chest[1]+.17, -.02], 14, 12, .033, bones=trunk(f), tile=.3, soft=5, limit=.24, arc=(-wide, wide), low=lambda a, k=low: k+0*a, high=lambda a, k=high: k+0*a, edge=.003)
    belt(f, "leather", hip+.045, .05, out=.04)
    for side, j in limbs(f).items():
        k = 1 if side == "L" else -1
        arm, fore, thigh, shin = j["elbow"]-j["shoulder"], j["wrist"]-j["elbow"], j["knee"]-j["hip"], j["ankle"]-j["knee"]
        out = arm/np.linalg.norm(arm)
        # Shoulder: three plates that overlap
        for i, (a, b, r) in enumerate(((-.26, .20, .036), (.10, .40, .030), (.31, .58, .024))):
            f.wrap("plate", j["shoulder"]+arm*a, j["shoulder"]+arm*b, 5, 18, r, bones=(f"{side} UpperArm",) if i else [f.at(f"{side} UpperArm"), f.at(f"{side} Clavicle")], rigid=f"{side} UpperArm" if i else {f"{side} UpperArm": .55, f"{side} Clavicle": .45},
                   arc=(-118, 118), soft=4, limit=.13, taper=lambda s, a, i=i: (.020*np.sin(np.clip(s, 0, 1)*np.pi*.62)-.034*(1-np.clip(s, 0, 1))**2 if not i else .008*np.clip(s, 0, 1)), tile=.35)
        f.wrap("plate", j["elbow"]+fore*.10, j["elbow"]+fore*.86, 7, 18, .013, bones=(f"{side} Forearm",), rigid=f"{side} Forearm", soft=4, limit=.09, taper=lambda s, a: .012*np.clip(1-s*5, 0, 1)+.010*np.clip(s*6-5, 0, 1), tile=.35)
        f.ball("plate", j["elbow"]+[k*.012, .0, -.022], .062, {f"{side} UpperArm": .5, f"{side} Forearm": .5}, (1, 1, .85))
        f.wrap("plate", j["hip"]+thigh*.36, j["hip"]+thigh*.86, 6, 18, .016, bones=(f"{side} Thigh",), rigid=f"{side} Thigh", arc=(-125, 125), soft=4, limit=.14, tile=.35)
        f.ball("plate", j["knee"]+[0, .012, .028], .068, {f"{side} Thigh": .5, f"{side} Calf": .5}, (.92, 1.05, .82))
        f.wrap("plate", j["knee"]+shin*.13, j["knee"]+shin*.93, 8, 18, .014, bones=(f"{side} Calf",), rigid=f"{side} Calf", soft=4, limit=.12, taper=lambda s, a: .010*np.clip(1-s*6, 0, 1)+.006*np.exp(-(a/16)**2), tile=.35)
        f.keep("body", "plate", where=lambda p, k=k, h=j["ankle"][1]*1.35: (p[:, 1] < h) & (p[:, 0]*k > 0), out=.013, tile=.35)
        cuff = j["wrist"]-fore*.2
        f.wrap("leather", cuff, j["wrist"]+fore*.05, 3, 16, .018, bones=(f"{side} Forearm",), rigid=f"{side} Hand", soft=3, limit=.07, taper=lambda s, a: .014*(1-s), tile=.2)
    helm(f, head)
    g = cape(f, "cloth.cape", neck[1]+.005, .27, out=.045)
    for k in (0, -1):
        f.ball("brass", g[0, k]+[0, .0, .012], .024, "Spine2", (1, 1, .55))
    return f.finish({"cloth": (.42, .035, .03), "linen.emblem": (1.6, 1.7, 1.9), "cloth.cape": (.20, .018, .018)})


def helm(f, head):
    """A great helmet with a slit to see through, a ridge down the front and a cross of brass."""
    c = head+[0, 0, .012]
    ridge = lambda a, i: 1+.085*np.exp(-(a/17)**2)
    f.lathe("plate", c, [(-.075, .108, .128), (-.02, .106, .126), (.045, .108, .127), (.10, .109, .126), (.103, .113, .130), (.16, .111, .126), (.205, .095, .108), (.235, .064, .074), (.252, .028, .033), (.256, .002, .002)], 32, "Head", tile=.35, shape=ridge)
    for k in (-1, 1):
        f.lathe("dark", c, [(.066, .1095, .1285), (.078, .1100, .1290)], 10, "Head", shape=ridge, edge=0, arc=(k*7, k*52) if k > 0 else (-52, -7))
        for i in range(4):
            for row in range(3):
                a = np.radians(k*(13+i*9+row*4))
                r = 1+.085*np.exp(-(np.degrees(a)/17)**2)
                f.box("dark", c+[np.sin(a)*.1085*r, .012-row*.02, np.cos(a)*.1285*r], [.006, .009, .004], "Head", turn=np.array([0, np.sin(a/2), 0, np.cos(a/2)]))
    f.lathe("brass", c, [(.049, .1105, .1290), (.054, .1125, .1310), (.060, .1125, .1310), (.064, .1105, .1290)], 20, "Head", shape=ridge, edge=.004, arc=(-62, 62))
    f.lathe("brass", c, [(.081, .1105, .1290), (.085, .1125, .1310), (.090, .1125, .1310), (.094, .1105, .1290)], 20, "Head", shape=ridge, edge=.004, arc=(-62, 62))
    f.lathe("brass", c, [(-.06, .1085, .1290), (.0, .1085, .1290), (.05, .1105, .1300), (.10, .112, .1310), (.16, .113, .1290), (.20, .098, .1125)], 4, "Head", shape=ridge, edge=.005, arc=(-4.5, 4.5))


def torso_and_sleeves(f, material, low, high, out, holes=.3, **more):
    f.wrap(material, [0, low, -.01], [0, high, -.02], 12, 36, out, bones=trunk(f), soft=4, limit=more.pop("limit", .26), high=lambda a: 1-holes*np.exp(-((np.abs(np.abs(a)-90))/34)**4), **more)


def raider(glb):
    f = Figure(glb)
    o, hip = f.o, f.o[f.at("Pelvis")][1]
    neck, head, chest = o[f.at("Neck")], o[f.at("Head")], o[f.at("Spine2")]
    f.keep("head"), f.keep("body")
    f.keep("body", "wool", where=lambda p: (p[:, 1] > .1) & (p[:, 1] < hip+.09) & ~f.flesh("L UpperArm", "R UpperArm"), out=lambda p: .012+.022*np.clip((p[:, 1]-.42)*4, 0, 1)*np.clip((hip-p[:, 1])*8, 0, 1), tile=.3)
    boots(f, "dark_leather", .56, .013, cuff="fur")
    torso_and_sleeves(f, "leather", hip, chest[1]+.16, .02, tile=.3)
    skirt(f, "leather", hip+.05, .33, out=.03, flare=.07, ragged=.22, tile=.3)
    belt(f, "dark_leather", hip+.05, .06, out=.036, buckle="iron")
    # A pelt over the shoulders, longer behind
    rng = np.random.default_rng(4)
    teeth = rng.uniform(-.05, .05, 60)
    f.wrap("fur", [0, chest[1]+.0, -.03], [0, neck[1]+.035, neck[2]-.01], 8, 44, .035, bones=trunk(f)+[f.at("L UpperArm"), f.at("R UpperArm")], soft=5, limit=.30, tile=.22, edge=.02, rigid=None,
           low=lambda a: .30-.24*np.abs(a/180)**1.5+np.interp((a+180)/360*59, np.arange(60), teeth), taper=lambda s, a: .022*np.sin(np.clip(s, 0, 1)*np.pi)+.01*np.sin(np.radians(a*11))*(1-s))
    f.ball("brass", [.0, neck[1]-.035, .118], .026, "Spine2", (1, 1, .5))
    for side, j in limbs(f).items():
        fore = j["wrist"]-j["elbow"]
        f.wrap("dark_leather", j["elbow"]+fore*.32, j["elbow"]+fore*.93, 6, 16, .010, bones=(f"{side} Forearm",), rigid=f"{side} Forearm", soft=4, limit=.09, tile=.22)
        for k in (.42, .62, .82):
            f.wrap("iron", j["elbow"]+fore*k, j["elbow"]+fore*(k+.06), 1, 16, .015, bones=(f"{side} Forearm",), rigid=f"{side} Forearm", soft=4, limit=.09, tile=.2)
    # An iron cap with ribs, a brow band and a guard for the nose, mail behind
    c = head+[0, 0, .016]
    f.lathe("iron", c, [(.128, .094, .117), (.150, .0945, .117), (.185, .086, .104), (.215, .066, .078), (.238, .036, .042), (.252, .004, .004)], 28, "Head", tile=.3)
    f.lathe("brass", c, [(.120, .0945, .1175), (.124, .0985, .1215), (.150, .0985, .1215), (.154, .0945, .1175)], 28, "Head", tile=.2)
    for a in (0, 90, 180, 270):
        f.lathe("brass", c, [(.15, .0965, .1195), (.185, .089, .107), (.215, .069, .081), (.238, .039, .045), (.256, .004, .004)], 3, "Head", arc=(a-7, a+7), tile=.2)
    f.box("iron", c+[0, .098, .121], [.020, .075, .007], "Head")
    f.lathe("mail", c, [(-.075, .128, .108), (-.02, .104, .112), (.05, .095, .113), (.13, .092, .113)], 22, "Head", arc=(75, 285), tile=.16)
    beard(f, head, .15)
    return f.finish({"fur.beard": (1.5, .85, .5)})


def beard(f, head, length, wide=.066):
    turns, rows = 16, 9
    grid, uv = np.zeros((rows+1, turns+1, 3)), np.zeros((rows+1, turns+1, 2))
    for i in range(rows+1):
        s = i/rows
        for k in range(turns+1):
            a = np.radians(-80+160*k/turns)
            top = .028+.050*np.abs(np.sin(a))**3-.012*np.exp(-(a/.25)**2)
            y = top-(length+.03)*s*(1-.45*np.abs(np.sin(a))**2)
            r = (1-.62*max(0, s-.25)**1.1)*(1+.05*np.sin(k*2.4+i*.7))
            grid[i, k] = head+[np.sin(a)*wide*1.02*r, y, .012+np.cos(a)*(.094+.018*np.sin(min(1, s*2)*np.pi/2)-.045*s*s)*(.75+.25*r)]
            uv[i, k] = [a*.066/.1, s*length/.1]
    hair = f.strand("Beard", [grid[4, turns//2]-[0, 0, .02], grid[7, turns//2]-[0, 0, .015], grid[9, turns//2]-[0, 0, .01]], "MJaw")
    f.sheet("fur.beard", grid, uv, f.carried({"Head": .45, "MJaw": .55}), False, .006, outward=(head-[0, .3, 0], np.array([0, 1., 0])))
    y, w = f.parts[-1][1][:, 1:2], f.parts[-1][4]
    low = np.clip((grid[3, turns//2, 1]-y)/max(.01, length*.5), 0, 1)
    tip = np.clip((grid[6, turns//2, 1]-y)/max(.01, length*.4), 0, 1)
    w = w*(1-low)
    w[:, hair[:1]] = low*(1-tip)
    w[:, hair[1:]] = low*tip
    f.parts[-1] = (*f.parts[-1][:4], w, f.parts[-1][5])


def ogre(glb):
    f = Figure(glb)
    for part in ("body", "head"):
        hided(f, part, (.80, .86, .62), 7)
    f.reshape({"Pelvis": (1.0, 1.55, 1.6), "Spine": (1.0, 1.6, 1.75), "Spine1": (1.05, 1.65, 1.7), "Spine2": (1.1, 1.65, 1.6), "Neck": (.55, 1.75, 1.7), "Head": (1.12, 1.16, 1.2), "MJaw": (1.45, 1.4, 1.5), "MNose": (1.3, 1.5, 1.6),
               "* Clavicle": (1.15, 1.6), "* UpperArm": (1.12, 1.75), "* Forearm": (1.15, 1.95), "* Hand": (1.5, 1.6), "* Thigh": (.86, 1.6), "* Calf": (.84, 1.75), "* Foot": (1.05, 1.5)}, tall=1.42)
    o, hip = f.o, f.o[f.at("Pelvis")][1]
    neck, head, chest, waist = o[f.at("Neck")], o[f.at("Head")], o[f.at("Spine2")], o[f.at("Spine")]
    f.push([0, waist[1]+.10, .27], (.50, .50, .50), [0, -.05, .30])
    f.push([0, chest[1]+.12, -.2], (.5, .4, .3), [0, .03, -.12])
    for k in (-1, 1): # ears and brows
        f.push(head+[k*.13, .13, -.02], .075, [k*.09, .05, -.03])
        f.push(head+[k*.06, .20, .20], .08, [0, -.012, .035])
    f.eyes(.0215, .004)
    f.keep("head"), f.keep("body")
    skirt(f, "fur", hip+.1, .52, out=.03, flare=.10, ragged=.38, tile=.35)
    skirt(f, "dark_leather", hip+.1, .72, out=.05, flare=.05, ragged=.30, tile=.35, arc=(-24, 24), turns=8)
    belt(f, "dark_leather", hip+.10, .13, out=.05, buckle=None)
    f.lathe("iron", [0, hip+.10, f.p[np.abs(f.p[:, 1]-hip-.1) < .05][:, 2].max()+.055], [(-.09, .09, .02), (0, .11, .035), (.09, .09, .02)], 16, "Pelvis", tile=.3)
    for side, j in limbs(f).items():
        k = 1 if side == "L" else -1
        fore, arm = j["wrist"]-j["elbow"], j["elbow"]-j["shoulder"]
        f.wrap("dark_leather", j["elbow"]+fore*.30, j["elbow"]+fore*.95, 6, 18, .016, bones=(f"{side} Forearm",), rigid=f"{side} Forearm", soft=4, limit=.25, tile=.3)
        for i, at in enumerate((.36, .62, .86)):
            g = f.wrap("iron", j["elbow"]+fore*at, j["elbow"]+fore*(at+.08), 1, 18, .026, bones=(f"{side} Forearm",), rigid=f"{side} Forearm", soft=4, limit=.25, tile=.3, edge=.02)
            if i == 1:
                for t in (6, 9, 12):
                    q = (g[0, t]+g[1, t])/2
                    away = q-(j["elbow"]+fore*(at+.04))
                    f.spike("iron", q, q+away/np.linalg.norm(away)*.09, .022, f"{side} Forearm")
        f.wrap("fur", j["ankle"]+(j["knee"]-j["ankle"])*.02, j["ankle"]+(j["knee"]-j["ankle"])*.62, 6, 18, .024, bones=(f"{side} Calf",), soft=3, tile=.3, taper=lambda s, a: .02*np.sin(s*np.pi), edge=.02)
        for at in (.2, .45):
            f.wrap("dark_leather", j["ankle"]+(j["knee"]-j["ankle"])*at, j["ankle"]+(j["knee"]-j["ankle"])*(at+.05), 1, 18, .043, bones=(f"{side} Calf",), soft=3, tile=.3)
        if side == "R": # one shoulder is armoured
            for i, (a, b, r) in enumerate(((-.42, .20, .05), (.08, .45, .038))):
                g = f.wrap("iron", j["shoulder"]+arm*a, j["shoulder"]+arm*b, 6, 20, r, bones=[f.at("R UpperArm"), f.at("R Clavicle")], rigid={"R UpperArm": .6, "R Clavicle": .4}, arc=(-125, 125), soft=4, limit=.36, taper=lambda s, a: -.06*(1-np.clip(s, 0, 1))**2, tile=.4, edge=.025)
                if not i:
                    for t in (6, 10, 14):
                        q = g[4, t]
                        away = q-(j["shoulder"]+arm*.0)
                        f.spike("iron", q, q+away/np.linalg.norm(away)*.17, .035, {"R UpperArm": .6, "R Clavicle": .4})
        jaw = o[f.at("MJaw")]
        f.spike("bone", head+[k*.055, .030, .165], head+[k*.082, .135, .205], .019, "MJaw", bend=[k*.012, -.012, .025])
    for k in (-1, 1): # horns
        f.spike("bone", head+[k*.115, .245, .06], head+[k*.25, .40, .02], .038, "Head", bend=[k*.055, -.035, .01], turns=10)
    return f.finish()


def goblin(glb):
    f = Figure(glb)
    for part in ("body", "head"):
        hided(f, part, (.50, .62, .30), 17)
    f.reshape({"Pelvis": (.9, .9, 1.05), "Spine": (.85, .86, 1.12), "Spine1": (.85, .84, 1.0), "Spine2": (.9, .86, .95), "Neck": (.75, .78, .8), "Head": (1.32, 1.5, 1.42), "MJaw": (1.25, 1.3, 1.2), "MNose": (1.5, 1.6, 2.4),
               "* Clavicle": (.85, .85), "* UpperArm": (1.06, .74), "* Forearm": (1.14, .82), "* Hand": (1.35, 1.25), "* Thigh": (.80, .82), "* Calf": (.84, .8), "* Foot": (.9, 1.1)}, tall=.74)
    o, hip = f.o, f.o[f.at("Pelvis")][1]
    neck, head, chest, waist = o[f.at("Neck")], o[f.at("Head")], o[f.at("Spine2")], o[f.at("Spine")]
    f.push([0, waist[1]+.06, .10], (.14, .13, .14), [0, -.01, .055])
    nose = o[f.at("MNose")]
    f.push(nose+[0, -.008, .012], .045, [0, -.018, .055])
    f.push(head+[0, .0, .085], .05, [0, -.012, .03])
    for k in (-1, 1): # high cheeks, a sharp brow
        f.push(head+[k*.062, .062, .075], .045, [k*.012, .008, .008])
        f.push(head+[k*.035, .118, .095], .045, [k*.004, -.004, .016])
    f.eyes(.0165, .0035)
    f.keep("head"), f.keep("body")
    torso_and_sleeves(f, "linen", hip, chest[1]+.115, .012, tile=.22, limit=.21)
    skirt(f, "linen", hip+.03, .22, out=.018, flare=.06, ragged=.45, tile=.22)
    skirt(f, "leather", hip+.04, .27, out=.028, flare=.03, ragged=.35, tile=.22, arc=(-30, 30), turns=10)
    belt(f, "dark_leather", hip+.035, .035, out=.024, buckle="brass")
    f.wrap("fur", [0, chest[1]+.03, -.02], [0, neck[1]+.03, neck[2]], 5, 30, .022, bones=trunk(f), soft=4, limit=.17, tile=.16, taper=lambda s, a: .014, low=lambda a: .25+.14*np.sin(np.radians(a*7)), edge=.012, rigid={"Spine2": .7, "Neck": .3})
    for side, j in limbs(f).items():
        k = 1 if side == "L" else -1
        fore, shin = j["wrist"]-j["elbow"], j["ankle"]-j["knee"]
        f.wrap("leather", j["elbow"]+fore*.35, j["elbow"]+fore*.95, 5, 14, .008, bones=(f"{side} Forearm",), rigid=f"{side} Forearm", soft=3, limit=.07, tile=.2)
        f.wrap("linen.wraps", j["knee"]+shin*.40, j["knee"]+shin*1.0, 7, 14, .006, bones=(f"{side} Calf",), soft=3, limit=.08, tile=.12, taper=lambda s, a: .004*np.abs(np.sin(s*22)))
        # Long ears: a leaf that bends backwards
        root, rows, turns = head+[k*.088, .100, -.005], 8, 8
        ear = f.strand(f"Ear {side}", [root+np.array([k*.215*s, .075*s-.03*s*s, -.075*s*s]) for s in (.08, .5, 1)], "Head")
        grid, uv = np.zeros((rows+1, turns+1, 3)), np.zeros((rows+1, turns+1, 2))
        for i in range(rows+1):
            s = i/rows
            mid = root+np.array([k*.215*s, .075*s-.03*s*s, -.075*s*s])
            wide = .040*np.sin(np.pi*min(1, .16+s*.84)**.72)*(1-s*.15)+.002
            for t in range(turns+1):
                a = 2*np.pi*t/turns
                grid[i, t] = mid+[0, np.cos(a)*wide, np.sin(a)*(.010*(1-s)+.002)-(.018*np.cos(a)**2*(1-s) if np.sin(a) > 0 else 0)]
                uv[i, t] = [.5+.08*np.cos(a), .5+.08*s]
        f.sheet("head", grid, uv*0+f.uv[np.argmin(np.linalg.norm(f.p-(head+[k*.075, .06, .07]), axis=1))]+(uv-.5)*.12, f.carried("Head"), True, 0, outward=(root, np.array([k*1., .2, -.2])/np.linalg.norm([1, .2, .2])))
        f.parts[-1] = (*f.parts[-1][:4], f.hung([ear], np.zeros((rows+1)*(turns+1)), (np.repeat(np.arange(rows+1), turns+1)/rows-.08)/.92*2+.3, "Head"), f.parts[-1][5])
        f.spike("bone", head+[k*.022, .012, .118], head+[k*.026, .045, .132], .0062, "MJaw", turns=6)
    return f.finish({"linen.wraps": (.8, .75, .7)})
