"""Reads and writes GLB files and computes movements for the skeletons in them. Used by cast.py.

Space: right-handed, Y up, figures face +Z with their left side at +X. Quaternions are x y z w.
"""
import json
import struct

import numpy as np

FPS = 30


def mul(a, b):
    ax, ay, az, aw = np.moveaxis(np.asarray(a), -1, 0)
    bx, by, bz, bw = np.moveaxis(np.asarray(b), -1, 0)
    return np.stack([aw*bx+ax*bw+ay*bz-az*by, aw*by-ax*bz+ay*bw+az*bx, aw*bz+ax*by-ay*bx+az*bw, aw*bw-ax*bx-ay*by-az*bz], -1)


def inv(q):
    return np.asarray(q)*[-1, -1, -1, 1]


def rotate(q, v):
    q, v = np.asarray(q), np.asarray(v)
    u = q[..., :3]
    return v+2*np.cross(u, np.cross(u, v)+q[..., 3:]*v)


def about(axis, angle):
    axis = np.asarray(axis, float)
    return np.append(axis/np.linalg.norm(axis)*np.sin(angle/2), np.cos(angle/2))


def arc(a, b):
    a, b = a/np.linalg.norm(a), b/np.linalg.norm(b)
    q = np.append(np.cross(a, b), 1+a@b)
    return q/np.linalg.norm(q)


def mix(a, b, k):
    b = np.where(np.sum(a*b, -1, keepdims=True) < 0, -b, b)
    q = a+(b-a)*k
    return q/np.linalg.norm(q, axis=-1, keepdims=True)


class Glb:
    def __init__(self, path):
        data = path.read_bytes()
        n = struct.unpack("<I", data[12:16])[0]
        self.json, self.bin = json.loads(data[20:20+n]), bytearray(data[28+n:])
        self.names = [x.get("name", "") for x in self.json["nodes"]]
        self.parent = [-1]*len(self.names)
        for i, x in enumerate(self.json["nodes"]):
            for c in x.get("children", []):
                self.parent[c] = i
        self.rest_r = np.array([x["rotation"] for x in self.json["nodes"]], float)
        self.rest_t = np.array([x["translation"] for x in self.json["nodes"]], float)

    def view(self, data):
        self.bin += bytes(-len(self.bin) % 4)
        self.json["bufferViews"].append({"buffer": 0, "byteOffset": len(self.bin), "byteLength": len(data)})
        self.bin += data
        return len(self.json["bufferViews"])-1

    def store(self, array, shape, normalized=False, **more):
        kind = {"int16": 5122, "float32": 5126}[array.dtype.name]
        self.json["accessors"].append({"bufferView": self.view(array.tobytes()), "componentType": kind, "count": len(array), "type": shape, **({"normalized": True} if normalized else {}), **more})
        return len(self.json["accessors"])-1

    def read(self, index):
        a = self.json["accessors"][index]
        v = self.json["bufferViews"][a["bufferView"]]
        kind = {5122: "<i2", 5126: "<f4"}[a["componentType"]]
        wide = {"SCALAR": 1, "VEC3": 3, "VEC4": 4}[a["type"]]
        x = np.frombuffer(self.bin, kind, a["count"]*wide, v["byteOffset"]).reshape(-1, wide).astype(float)
        return x/32767 if a.get("normalized") else x

    def clip(self, name):
        """The frames of a clip as (rotations, translations) of all nodes."""
        a = next(x for x in self.json["animations"] if x["name"] == name)
        frames = max(len(self.read(s["input"])) for s in a["samplers"])
        r, t = np.repeat(self.rest_r[None], frames, 0), np.repeat(self.rest_t[None], frames, 0)
        for c in a["channels"]:
            values = self.read(a["samplers"][c["sampler"]]["output"])
            (r if c["target"]["path"] == "rotation" else t)[:, c["target"]["node"]] = values
        return r, t

    def write(self, name, r, t):
        """Add or replace a clip. Channels that rest are left out and still ones keep a single key."""
        channels, samplers, clocks = [], [], {}
        for path, rest, values in (("rotation", self.rest_r, r), ("translation", self.rest_t, t)):
            for i in range(len(self.names)):
                v = values[:, i]
                if path == "rotation":
                    v = v/np.linalg.norm(v, axis=1, keepdims=True)
                    v = v*np.where(np.cumprod(np.append(1, np.where(np.sum(v[1:]*v[:-1], 1) < 0, -1, 1)))[:, None] < 0, -1, 1)
                still = np.abs(v-v[0]).max() < 4e-4
                if still and min(np.abs(v[0]-rest[i]).max(), np.abs(v[0]+rest[i]).max() if path == "rotation" else 9) < 1e-3:
                    continue
                if still:
                    v = v[:1]
                if len(v) not in clocks:
                    clocks[len(v)] = self.store((np.arange(len(v))/FPS).astype("float32"), "SCALAR", min=[0], max=[(len(v)-1)/FPS])
                out = self.store(np.round(v*32767).astype("int16"), "VEC4", True) if path == "rotation" else self.store(v.astype("float32"), "VEC3")
                channels.append({"sampler": len(samplers), "target": {"node": i, "path": path}})
                samplers.append({"input": clocks[len(v)], "output": out})
        rest = [a for a in self.json.get("animations", []) if a["name"] != name]
        self.json["animations"] = rest+[{"name": name, "channels": channels, "samplers": samplers}]

    def borrow(self, other):
        """Take the clips of a figure of another size, whose bones have the same names but for a number: Bip02 becomes Bip01."""
        for n in self.json["nodes"]:
            n["name"] = n.get("name", "").replace("Bip02", "Bip01")
        self.names = [n["name"] for n in self.json["nodes"]]
        theirs = {n: i for i, n in enumerate(other.names)}
        pairs = [(i, theirs[n]) for i, n in enumerate(self.names) if n in theirs]
        height = lambda g: Pose(g).world()[1][Pose(g).at("Pelvis")][1]
        size, root = height(self)/height(other), self.names.index("Bip01")
        self.json["animations"] = []
        for name in [a["name"] for a in other.json["animations"]]:
            r, t = other.clip(name)
            mine_r, mine_t = np.repeat(self.rest_r[None], len(r), 0), np.repeat(self.rest_t[None], len(r), 0)
            for i, k in pairs:
                mine_r[:, i] = r[:, k]
                if i == root:
                    mine_t[:, i] = t[:, k]*size
            self.write(name, mine_r, mine_t)

    def points(self):
        """Every corner of the figure as it was built."""
        return np.concatenate([self.read(p["attributes"]["POSITION"]) for m in self.json["meshes"] for p in m["primitives"]])

    def save(self, path):
        """Write the file with only the data that something still uses."""
        j = self.json
        used = {}
        def keep(i):
            return used.setdefault(i, len(used))
        for m in j["meshes"]:
            for p in m["primitives"]:
                p["indices"] = keep(p["indices"])
                p["attributes"] = {k: keep(v) for k, v in p["attributes"].items()}
        for s in j["skins"]:
            s["inverseBindMatrices"] = keep(s["inverseBindMatrices"])
        for a in j.get("animations", []):
            for s in a["samplers"]:
                s["input"], s["output"] = keep(s["input"]), keep(s["output"])
        accessors = [j["accessors"][i] for i in used]
        views, data, places = [], bytearray(), {}
        def move(i):
            if i not in places:
                v = j["bufferViews"][i]
                data.extend(bytes(-len(data) % 4))
                places[i] = len(views)
                views.append({"buffer": 0, "byteOffset": len(data), "byteLength": v["byteLength"]})
                data.extend(self.bin[v["byteOffset"]:v["byteOffset"]+v["byteLength"]])
            return places[i]
        for a in accessors+j.get("images", []):
            a["bufferView"] = move(a["bufferView"])
        data.extend(bytes(-len(data) % 4))
        j |= {"accessors": accessors, "bufferViews": views, "buffers": [{"byteLength": len(data)}]}
        text = json.dumps(j, separators=(",", ":")).encode()
        text += b" "*(-len(text) % 4)
        path.write_bytes(struct.pack("<III", 0x46546C67, 2, 28+len(text)+len(data))+struct.pack("<II", len(text), 0x4E4F534A)+text+struct.pack("<II", len(data), 0x004E4942)+data)


class Pose:
    """One moment of a skeleton. Turns happen in the space of the figure, around a bone's own joint."""
    def __init__(self, glb, r=None, t=None):
        self.glb, self.r, self.t = glb, np.array(glb.rest_r if r is None else r), np.array(glb.rest_t if t is None else t)

    def copy(self):
        return Pose(self.glb, self.r, self.t)

    def at(self, name):
        return next(i for i, n in enumerate(self.glb.names) if n == name or n.endswith(" "+name))

    def world(self):
        r, p = np.zeros_like(self.r), np.zeros_like(self.t)
        for i, up in enumerate(self.glb.parent):
            r[i] = self.r[i] if up < 0 else mul(r[up], self.r[i])
            p[i] = self.t[i] if up < 0 else p[up]+rotate(r[up], self.t[i])
        return r, p

    def turn(self, bone, axis, degrees):
        return self.spin(self.at(bone), about(axis, np.radians(degrees)))

    def spin(self, i, q):
        r, _ = self.world()
        up = self.glb.parent[i]
        self.r[i] = mul(inv(r[up]), mul(q, r[i])) if up >= 0 else mul(q, r[i])
        return self

    def reach(self, tip, goal, pole):
        """Two bones above tip bend so that tip lands on goal; the joint between points to pole."""
        c = self.at(tip)
        b = self.glb.parent[c]
        a = self.glb.parent[b]
        r, p = self.world()
        keep, goal = r[c], np.asarray(goal, float)
        ab, bc = np.linalg.norm(p[b]-p[a]), np.linalg.norm(p[c]-p[b])
        d = goal-p[a]
        far = np.clip(np.linalg.norm(d), abs(ab-bc)+1e-3, ab+bc-1e-3)
        d /= np.linalg.norm(d)
        side = np.asarray(pole, float)-d*(np.asarray(pole, float)@d)
        side /= np.linalg.norm(side)
        cos = np.clip((ab*ab+far*far-bc*bc)/(2*ab*far), -1, 1)
        elbow = p[a]+d*cos*ab+side*np.sqrt(1-cos*cos)*ab
        self.spin(a, arc(p[b]-p[a], elbow-p[a]))
        _, p = self.world()
        self.spin(b, arc(p[c]-p[b], p[a]+d*far-p[b]))
        r, _ = self.world()
        return self.spin(c, mul(keep, inv(r[c])))

    def to(self, other, k):
        return Pose(self.glb, mix(self.r, other.r, k), self.t+(other.t-self.t)*k)


def smooth(k):
    k = np.clip(k, 0, 1)
    return k*k*(3-2*k)


def keys(glb, name, poses):
    """A clip through poses at given seconds, easing in between."""
    frames = []
    for f in range(int(poses[-1][0]*FPS+.5)+1):
        s = f/FPS
        k = next((i for i in range(1, len(poses)) if poses[i][0] >= s-1e-6), len(poses)-1)
        a, b = poses[k-1], poses[k]
        frames.append(a[1].to(b[1], smooth((s-a[0])/(b[0]-a[0]))))
    glb.write(name, np.array([p.r for p in frames]), np.array([p.t for p in frames]))


def people(glb):
    # Long recordings become loops of at most eight seconds.
    for name in [a["name"] for a in glb.json["animations"]]:
        r, t = glb.clip(name)
        most, fade = 8*FPS, FPS*2//3
        if len(r) > most+fade:
            k = smooth(np.arange(fade)/fade)[:, None, None]
            r[:fade] = mix(r[most:most+fade], r[:fade], k)
            t[:fade] = t[most:most+fade]*(1-k)+t[:fade]*k
            r, t = r[:most+1], t[:most+1]
            r[-1], t[-1] = r[0], t[0]
        glb.write(name, r, t)

    r, t = glb.clip("idle")
    stand = Pose(glb, r[0], t[0])
    r, t = glb.clip("crouch")
    crouch = Pose(glb, r[0], t[0])
    body = stand.at("Bip01")
    _, p = stand.world()
    hip, head = p[stand.at("Pelvis")][1], p[stand.at("Head")][1]
    X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)

    def leg(pose, side, forward, out, knee, toe=0):
        pose.turn(f"{side} Thigh", X, -forward).turn(f"{side} Thigh", Z, out if side == "L" else -out)
        return pose.turn(f"{side} Calf", X, knee).turn(f"{side} Foot", X, toe)

    def arm(pose, side, forward, out, elbow):
        s = 1 if side == "L" else -1
        pose.turn(f"{side} UpperArm", X, -forward).turn(f"{side} UpperArm", Z, out*s)
        return pose.turn(f"{side} Forearm", X, -elbow)

    def turn_hand(pose, side, along, palm):
        """Point a hand: from the wrist to the knuckles, and where its palm faces."""
        r, p = pose.world()
        frame = lambda z, y: (lambda z, x: np.stack([x, np.cross(z, x), z], 1))(z/np.linalg.norm(z), np.cross(y, z)/np.linalg.norm(np.cross(y, z)))
        hand, a, b = (pose.at(f"{side} {n}") for n in ("Hand", "Finger1", "Finger4"))
        now = (p[a]+p[b])/2-p[hand]
        face = np.cross(p[b]-p[a], now)*(1 if side == "L" else -1)
        m = frame(np.asarray(along, float), np.asarray(palm, float))@frame(now, face).T
        w = np.sqrt(max(0, 1+np.trace(m)))/2
        q = np.array([m[2, 1]-m[1, 2], m[0, 2]-m[2, 0], m[1, 0]-m[0, 1], 4*w*w])
        pose.spin(hand, q/np.linalg.norm(q))
        return pose

    def fist(pose, side, much=60):
        r, p = pose.world()
        hand = pose.at(f"{side} Hand")
        for i, n in enumerate(glb.names):
            if f" {side} Finger" in n and "Finger0" not in n and glb.parent[i] >= 0:
                # Fingers bend around the line across the knuckles.
                a, b = pose.at(f"{side} Finger1"), pose.at(f"{side} Finger4")
                across = p[b]-p[a]
                along = p[a]-p[hand]
                palm = np.cross(across, along)*(1 if side == "L" else -1)
                pose.spin(i, about(np.cross(along, palm), np.radians(much)))
                r, p = pose.world()
        return pose

    leap = stand.copy().turn("Spine", X, 8)
    leg(leg(leap, "L", 58, 4, 78, 25), "R", -12, 4, 48, 40)
    arm(arm(leap, "L", -30, 32, 40), "R", 45, 30, 55)
    leap2 = leap.copy().turn("L Thigh", X, 10).turn("R Thigh", X, -8).turn("L UpperArm", Z, 8).turn("R UpperArm", Z, -8)
    keys(glb, "jump", [(0, leap), (.45, leap2), (.9, leap)])

    drop = stand.copy().turn("Spine", X, 10)
    leg(leg(drop, "L", 34, 9, 52, 28), "R", 12, 9, 40, 30)
    arm(arm(drop, "L", 12, 62, 35), "R", 12, 62, 35)
    drop2 = drop.copy().turn("L UpperArm", Z, 16).turn("R UpperArm", Z, -16).turn("L Thigh", X, 14).turn("R Thigh", X, -14)
    keys(glb, "fall", [(0, drop), (.3, drop2), (.6, drop)])

    low = stand.to(crouch, .55)
    keys(glb, "land", [(0, drop.to(low, .7)), (.1, low), (.42, stand)])

    ride = stand.copy()
    for side, s in (("L", 1), ("R", -1)):
        leg(ride, side, 48, 24, 62, 6).turn(f"{side} Foot", Y, 14*s)
        ride.reach(f"{side} Hand", (s*.07, hip+.24, .36), (s, -.7, -.5))
        fist(ride, side)
    ride2 = ride.copy().turn("Spine1", X, 3)
    keys(glb, "ride", [(0, ride), (1.4, ride2), (2.8, ride)])

    # Riding fast: out of the saddle, leaning over the neck.
    jockey = ride.copy()
    jockey.t[body][1] += .07
    jockey.turn("Spine", X, 32).turn("Neck", X, -24)
    for side, s in (("L", 1), ("R", -1)):
        jockey.turn(f"{side} Thigh", X, -8).turn(f"{side} Calf", X, 10)
        jockey.reach(f"{side} Hand", (s*.08, hip+.3, .6), (s, -.7, -.5))
    jockey2 = jockey.copy().turn("Spine", X, 5)
    jockey2.t[body][1] += .035
    keys(glb, "gallop", [(0, jockey), (.25, jockey2), (.5, jockey)])

    # A rifle at the shoulder. The right hand holds the grip, the left the fore-end.
    aim = stand.copy().turn("Spine", Y, -14).turn("Spine1", X, 7)
    leg(leg(aim, "L", 13, 5, 14, 0), "R", -9, 7, 12, 0)
    aim.t[body][1] -= .035
    chest = head-.16
    fist(turn_hand(aim.reach("R Hand", (-.13, chest-.02, .27), (-1, -.55, -.2)), "R", (.12, -.3, 1), (1, 0, -.1)), "R", 52)
    fist(turn_hand(aim.reach("L Hand", (-.04, chest-.02, .56), (.8, -1, 0)), "L", (-.25, .2, 1), (-1, 0, -.2)), "L", 52)
    aim.turn("Neck", X, 6).turn("Head", Z, -8).turn("Neck", Y, 12)
    aim2 = aim.copy().turn("Spine1", X, 1.5)
    keys(glb, "aim", [(0, aim), (1.5, aim2), (3, aim)])

    hang = stand.copy().turn("Spine", X, 12).turn("Neck", X, -16)
    for side, s in (("L", 1), ("R", -1)):
        hang.turn(f"{side} Clavicle", Z, 18*s).turn(f"{side} UpperArm", X, -150)
        hang.reach(f"{side} Hand", (s*.24, head+.4, .2), (s*1.5, 0, .3))
        fist(hang, side, 65)
    leg(leg(hang, "L", -28, 3, 26, 40), "R", -38, 3, 34, 40)
    hang2 = hang.copy().turn("L Thigh", X, 7).turn("R Thigh", X, -5).turn("Spine", X, 3)
    keys(glb, "glide", [(0, hang), (1.1, hang2), (2.2, hang)])

    # Swimming: the whole figure lies forward in the water.
    def stroke(arms, legs):
        s = stand.copy()
        for side, k in (("L", 1), ("R", -1)):
            s.turn(f"{side} Clavicle", Z, 14*k)
            s.turn(f"{side} UpperArm", X, -168+70*arms).turn(f"{side} UpperArm", Z, k*(10+72*np.sin(arms*np.pi)))
            s.turn(f"{side} Forearm", X, -78*np.sin(arms*np.pi))
            leg(s, side, 62*legs, 26*legs, 108*legs, 45)
        s.turn("Neck", X, -30)
        s.spin(body, about(X, np.radians(74)))
        s.t[body][1] -= .1
        return s
    keys(glb, "swim", [(0, stroke(0, 0)), (.7, stroke(1, .15)), (1.1, stroke(.5, 1)), (1.5, stroke(0, 0))])
    # Treading water.
    tread = []
    for k in range(5):
        a = k/4*2*np.pi
        s = stand.copy().turn("Spine", X, 6)
        leg(leg(s, "L", 25+22*np.sin(a), 8, 45+20*np.cos(a), 35), "R", 25-22*np.sin(a), 8, 45-20*np.cos(a), 35)
        arm(arm(s, "L", 30+10*np.cos(a), 48+14*np.sin(a), 45), "R", 30+10*np.cos(a), 48+14*np.sin(a), 45)
        tread.append((k*.45, s))
    keys(glb, "tread", tread)

    # One blow from the right shoulder, for tools and swords.
    ready = stand.copy()
    fist(ready.turn("Spine", Y, -30).turn("Spine1", X, -6).reach("R Hand", (-.3, head+.12, -.12), (-1, -.2, -.6)), "R", 70)
    ready.turn("R Hand", X, -50)
    hit = stand.copy().turn("Spine", Y, 34).turn("Spine1", X, 24)
    fist(hit.reach("R Hand", (.02, hip+.12, .52), (-1, -.3, -.3)), "R", 70)
    leg(leg(hit, "L", 16, 3, 22, 0), "R", -14, 3, 18, 0)
    keys(glb, "strike", [(0, stand), (.2, ready), (.27, ready), (.4, hit), (.5, hit), (.85, stand)])

    ouch = stand.copy().turn("Spine", X, -14).turn("Spine1", Y, 18).turn("Neck", X, 20)
    arm(arm(ouch, "L", 25, 22, 50), "R", 15, 26, 45)
    keys(glb, "hurt", [(0, stand), (.09, ouch), (.45, stand)])

    down = stand.copy()
    arm(arm(leg(leg(down, "L", 24, 12, 44, 20), "R", 6, 16, 16, 20), "L", 10, 58, 40), "R", -20, 42, 20)
    down.turn("Neck", Y, 28)
    knees = stand.to(crouch, .6).turn("Spine", X, -18)
    down.spin(body, about(X, np.radians(-88)))
    down.t[body] = (.0, .13, -.45)
    knees.t[body][2] -= .15
    keys(glb, "die", [(0, stand), (.1, ouch), (.42, knees), (.85, down), (1.1, down)])


# Degrees the neck rises and the bones of the tail drop from how the model was built.
KINDS = {"horse": dict(neck=0, tail=(38, 22, 10)), "deer": dict(neck=-34, tail=(20,)), "dog": dict(neck=0, tail=(0,)), "sheep": dict(neck=0, tail=(20,)), "goat": dict(neck=0, tail=(0,))}
KINDS["donkey"] = KINDS["horse"]


def animal(glb, kind):
    still = Pose(glb)
    names = [n.split(" ", 1)[-1] for n in glb.names]
    _, p = still.world()
    hip = p[still.at("L Thigh")][1]
    size = hip/1.37
    ground = 0
    X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)
    neck = [n for n in ("Neck", "Neck1", "Neck2") if n in names]
    spine = [n for n in ("Spine", "Spine1", "Spine2") if n in names]
    tail = [n for n in ("Tail", "Tail1", "Tail2", "Tail3") if n in names]
    how = KINDS.get(kind, dict(neck=0, tail=(0,)))
    raised = how["neck"]
    for n in neck:
        still.turn(n, X, raised/len(neck))
    still.turn("Head", X, -raised*.8)
    for t, drop in zip(tail, how["tail"]):
        still.turn(t, X, -drop)
    chains = {}
    for side in "LR":
        chains[side+"F"] = [still.at(f"{side} {b}") for b in ("Clavicle", "UpperArm", "Forearm", "Hand", "Finger0") if f"{side} {b}" in names]
        chains[side+"H"] = [still.at(f"{side} {b}") for b in ("Thigh", "Calf", "Foot", "Toe0") if f"{side} {b}" in names]
    tips = {k: next(i for i, up in enumerate(glb.parent) if up == c[-1]) if c[-1] in glb.parent else c[-1] for k, c in chains.items()}

    def plant(pose, leg, goal, prefer, firm):
        """Turn the joints of a leg in its plane so that the hoof reaches goal (height, forward), close to the preferred bends."""
        chain, tip = chains[leg], tips[leg]
        r, p = pose.world()
        points = np.array([p[i][[1, 2]] for i in [*chain, tip]])
        n = len(chain)
        rods = points[1:]-points[:-1]
        def end(a):
            c = np.cumsum(a)
            cos, sin = np.cos(c), np.sin(c)
            return points[0]+np.array([np.sum(rods[:, 0]*cos-rods[:, 1]*sin), np.sum(rods[:, 0]*sin+rods[:, 1]*cos)])
        a, prefer = np.array(prefer, float), np.array(prefer, float)
        hold = np.array([2.2, 1, 1, 1, 1] if n == 5 else [1, 1, 1, 1])*firm*size
        for _ in range(12):
            e = end(a)
            j = np.array([(end(a+d)-e)/1e-4 for d in np.eye(n)*1e-4])
            miss = np.concatenate([(goal-e)*6, (prefer-a)*hold])
            m = np.concatenate([j.T*6, np.diag(hold)])
            a += np.linalg.lstsq(m, miss, rcond=None)[0]
        for i, angle in zip(chain, a):
            pose.spin(i, about(X, angle))

    def gait(name, speed, seconds, duty, phase, lift, bob, pitch, nod, bend):
        """speed in m/s for a horse; everything scales with the size of the animal."""
        seconds = seconds*np.sqrt(size)
        frames = max(8, round(seconds*FPS))
        seconds = frames/FPS
        reach = speed*np.sqrt(size)*seconds*duty
        rest = {k: still.world()[1][tips[k]] for k in chains}
        out = []
        for f in range(frames+1):
            u = f/frames
            pose = still.copy()
            root = pose.at("Bip01")
            wave = 2*np.pi*u
            pose.t[root][1] += (bob[0]*np.cos(bob[1]*wave+bob[2]))*size
            pose.spin(root, about(X, np.radians(pitch*np.sin(wave+bob[2]))))
            for i, s in enumerate(spine):
                pose.turn(s, X, bend*np.sin(wave+.6)*(1 if i else -1))
            for n in neck:
                pose.turn(n, X, nod[0]/len(neck)+nod[1]*np.cos(nod[2]*wave+nod[3])/len(neck))
            pose.turn("Head", X, -nod[0]*.7)
            for i, t in enumerate(tail):
                pose.turn(t, Y, 7*np.sin(wave-i*.7)).turn(t, X, (4+abs(pitch)*3)/(1+i))
            for k, start in phase.items():
                x = (u-start) % 1
                if x < duty:
                    s = x/duty
                    z, y, fold = .5-s, 0, 0
                    push = max(0, s-.75)*4
                    prefer = [0, 0, 0, -.1*np.sin(s*np.pi), -.25*np.sin(s*np.pi)+.5*push] if k[1] == "F" else [0, 0, 0, -.2*np.sin(s*np.pi)+.4*push]
                else:
                    s = (x-duty)/(1-duty)
                    z, y, fold = -.5+smooth(s), np.sin(np.pi*s**.8)**1.2, np.sin(np.pi*s**.75)
                    prefer = [-.12*fold, -.2*fold, -.75*fold, 1.35*fold, .9*fold] if k[1] == "F" else [-.5*fold, .9*fold, -.75*fold, .9*fold]
                    prefer = [v*min(1.4, .6+lift*2.2) for v in prefer]
                plant(pose, k, np.array([rest[k][1]+lift*size*y, rest[k][2]+z*reach]), prefer, .35)
            out.append(pose)
        out[-1] = out[0]
        glb.write(name, np.array([p.r for p in out]), np.array([p.t for p in out]))

    #     m/s  cycle duty  order of the feet                                 lift  bob               pitch nod                bend
    gait("walk", 1.6, 1.12, .62, {"LH": 0, "LF": .25, "RH": .5, "RF": .75}, .13, (.012, 2, 0), .6, (4, 3, 2, .5), .4)
    gait("trot", 3.8, .70, .43, {"LH": 0, "RF": 0, "RH": .5, "LF": .5}, .22, (.03, 2, .8), .4, (-2, 1.5, 2, 0), .4)
    gait("run", 10.5, .50, .25, {"LH": 0, "RH": .14, "LF": .46, "RF": .60}, .3, (.05, 1, 2.6), 4.5, (12, 7, 1, .4), 3)

    def quiet(name, seconds, head):
        out = []
        for f in range(seconds*FPS+1):
            u = f/(seconds*FPS)*2*np.pi
            pose = still.copy()
            pose.t[pose.at("Bip01")][1] += .003*size*np.sin(u*2)
            pose.turn(spine[-1], X, .6*np.sin(u*2))
            head(pose, u)
            for i, t in enumerate(tail):
                pose.turn(t, Y, (9 if kind != "dog" else 16)*np.sin(u*(2 if kind != "dog" else 6)-i*.8)*(.4+.6*np.sin(u/2)**2))
            for e in ("Ear L", "Ear R"):
                if e in names:
                    pose.turn(e, Y, 22*np.sin(u*3+(1 if e[-1] == "L" else 0))**9)
            feet = still.world()[1]
            for k in chains:
                plant(pose, k, feet[tips[k]][[1, 2]], [0]*len(chains[k]), .2)
            out.append(pose)
        out[-1] = out[0]
        glb.write(name, np.array([p.r for p in out]), np.array([p.t for p in out]))

    def watch(pose, u):
        for n in neck:
            pose.turn(n, Y, 16/len(neck)*np.sin(u)).turn(n, X, 3/len(neck)*np.sin(u*2+1))
        pose.turn("Head", Y, 9*np.sin(u+.5))
    quiet("idle", 7, watch)

    # Struck down: the legs give way and it falls on its side, head last.
    wide = np.percentile(np.abs(glb.points()[:, 0]), 97)
    def fallen(limp, over, sink):
        pose = still.copy()
        root = pose.at("Bip01")
        for k, chain in chains.items():
            near = 1 if k[0] == "L" else -1
            for i, bend in zip(chain, (-14, -30, 55, 30, 0) if k[1] == "F" else (-24, 52, -40, 20)):
                pose.spin(i, about(X, np.radians(bend*limp*(1 if near > 0 else .6))))
        for n in neck:
            pose.turn(n, X, 16*limp/len(neck)).turn(n, Y, 15*over/len(neck))
        pose.turn("Head", Y, 12*over)
        pose.spin(root, about(Z, np.radians(-86*over)))
        pose.t[root][1] += (wide*.92-pose.t[root][1])*sink
        pose.t[root][0] += .35*hip*over
        return pose
    keys(glb, "die", [(0, still), (.22, fallen(.7, .06, .12)), (.62, fallen(.9, .95, .97)), (.74, fallen(.7, 1.02, 1.03)), (.95, fallen(.75, 1, 1)), (1.1, fallen(.75, 1, 1))])

    # The neck goes down steeply but still forwards, and the chest gives way until the mouth is in the grass.
    mouth, base = still.at("Head"), still.at("Neck")
    down, dip = 0, 0
    def lower(pose, down, dip):
        root = pose.at("Bip01")
        pose.spin(root, about(X, np.radians(dip)))
        pose.t[root][1] -= dip*.011*size
        for n, share in zip(neck, (1.5, 1, .5) if len(neck) == 3 else (1.2, .8) if len(neck) == 2 else (1,)):
            pose.turn(n, X, down*share/len(neck))
        return pose.turn("Head", X, -down*.72)
    while down < 170:
        p = lower(still.copy(), down, dip)
        p = p.world()[1]
        if p[mouth][1] < .46*size or np.degrees(np.arctan2(p[mouth][1]-p[base][1], p[mouth][2]-p[base][2])) < -58:
            break
        down += 2
    while dip < 11 and lower(still.copy(), down, dip).world()[1][mouth][1] > .46*size:
        dip += 1
    def eat(pose, u):
        lower(pose, down+3*np.sin(u*2), dip)
        for n in neck:
            pose.turn(n, Y, 11/len(neck)*np.sin(u))
        pose.turn("Head", X, 4*np.sin(u*9)*(np.sin(u) > -.5))
    quiet("graze", 6, eat)
