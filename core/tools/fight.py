#!/usr/bin/env python3
"""Makes core/models/fight.glb: the movements of a fight for every human figure, without a figure. Model.Borrow adds them.

A movement is written as keys on a few channels, the way one would direct an actor: where the hips are, how the chest is
wound up, where the sword hand points, where the blade points, what the shield faces, when a foot steps. Curves run through
the keys without overshooting, each channel on its own, so hips can lead the chest and the chest the arm. The skeleton
follows: legs and arms reach, heels lift when a leg gets too short, the wrist never bends further than a wrist does, and
the edge of the blade leads. Space and angles as in moves.py; degrees, left and up are positive. Needs only numpy:
python3 core/tools/fight.py [names]     --sheet DIR draws them as sticks, seen from the side, the front and above
"""
import sys
from pathlib import Path

import numpy as np

import moves
from moves import Glb, Pose, arc, inv, mul, rotate, smooth

root = Path(__file__).resolve().parents[2]
FPS = 60
X, Y, Z = np.eye(3)
unit = lambda v: np.asarray(v, float)/max(1e-9, np.sqrt(np.dot(v, v)))


def about(axis, angle):
    return np.append(unit(axis)*np.sin(angle/2), np.cos(angle/2))


def way(az, el):
    """The direction of an angle to the left of the front and one above the horizon. Beyond 90 it leans over backwards."""
    a, e = np.radians(az), np.radians(el)
    return np.array([np.sin(a)*np.cos(e), np.sin(e), np.cos(a)*np.cos(e)])


def curve(keys, times):
    """A curve through keys that never overshoots them: it rests at every turning point (PCHIP)."""
    keys = sorted({k[0]: k for k in keys}.values(), key=lambda k: k[0])
    t, v = np.array([k[0] for k in keys], float), np.array([np.atleast_1d(k[1]) for k in keys], float)
    if len(t) == 1:
        return np.repeat(v, len(times), 0)
    h, d = np.diff(t)[:, None], np.diff(v, axis=0)/np.diff(t)[:, None]
    m = np.zeros_like(v)
    if len(t) > 2:
        a, b, wa, wb = d[:-1], d[1:], 2*h[1:]+h[:-1], h[1:]+2*h[:-1]
        with np.errstate(divide="ignore", invalid="ignore"):
            m[1:-1] = np.where(a*b > 0, (wa+wb)/(wa/a+wb/b), 0)
    x = np.clip(times, t[0], t[-1])
    i = np.clip(np.searchsorted(t, x, "right")-1, 0, len(t)-2)
    s = ((x-t[i])/h[i, 0])[:, None]
    return v[i]*(1+2*s)*(1-s)**2+m[i]*h[i]*s*(1-s)**2+v[i+1]*s*s*(3-2*s)+m[i+1]*h[i]*s*s*(s-1)


def qmul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (aw*bx+ax*bw+ay*bz-az*by, aw*by-ax*bz+ay*bw+az*bx, aw*bz+ax*by-ay*bx+az*bw, aw*bw-ax*bx-ay*by-az*bz)


def qrot(q, v):
    x, y, z, w = q
    a, b, c = v
    tx, ty, tz = 2*(y*c-z*b), 2*(z*a-x*c), 2*(x*b-y*a)
    return (a+w*tx+y*tz-z*ty, b+w*ty+z*tx-x*tz, c+w*tz+x*ty-y*tx)


class Quick(Pose):
    """A Pose that only works out the bones a fight needs, and only again what has changed."""
    def __init__(self, glb, r, t, bones=None):
        super().__init__(glb, r, t)
        self.bones = bones
        self.wr, self.wp = [None]*len(self.r), [None]*len(self.r)
        self.fresh(bones)

    def copy(self):
        return Quick(self.glb, self.r, self.t, self.bones)

    def fresh(self, bones):
        up, r, t, wr, wp = self.glb.parent, self.r, self.t, self.wr, self.wp
        for i in bones:
            k = up[i]
            if k < 0:
                wr[i], wp[i] = tuple(r[i].tolist()), tuple(t[i].tolist())
            else:
                v = qrot(wr[k], t[i].tolist())
                wr[i], wp[i] = qmul(wr[k], r[i].tolist()), (wp[k][0]+v[0], wp[k][1]+v[1], wp[k][2]+v[2])

    def world(self):
        return ({i: np.array(self.wr[i]) for i in self.bones}, {i: np.array(self.wp[i]) for i in self.bones})

    def place(self, i):
        return np.array(self.wp[i])

    def spin(self, i, q):
        up = self.glb.parent[i]
        q = tuple(np.asarray(q, float).tolist())
        new = qmul(q, self.wr[i])
        if up >= 0:
            x, y, z, w = self.wr[up]
            new = qmul((-x, -y, -z, w), new)
        n = sum(v*v for v in new)**.5
        self.r[i] = [v/n for v in new]
        self.fresh(self.below[i])
        return self

    def moved(self):
        self.fresh(self.bones)

    def reach(self, tip, goal, pole):
        c = self.at(tip)
        b = self.glb.parent[c]
        a = self.glb.parent[b]
        keep, goal = np.array(self.wr[c]), np.asarray(goal, float)
        pa, pb, pc = self.place(a), self.place(b), self.place(c)
        ab, bc = np.linalg.norm(pb-pa), np.linalg.norm(pc-pb)
        d = goal-pa
        far = np.clip(np.linalg.norm(d), abs(ab-bc)+1e-3, ab+bc-1e-3)
        d /= np.linalg.norm(d)
        side = np.asarray(pole, float)-d*(np.asarray(pole, float)@d)
        side /= np.linalg.norm(side)
        cos = np.clip((ab*ab+far*far-bc*bc)/(2*ab*far), -1, 1)
        elbow = pa+d*cos*ab+side*np.sqrt(1-cos*cos)*ab
        self.spin(a, arc(pb-pa, elbow-pa))
        pb = self.place(b)
        self.spin(b, arc(self.place(c)-pb, pa+d*far-pb))
        return self.spin(c, mul(keep, inv(np.array(self.wr[c]))))


# How it stands ready: left foot and shield ahead, the sword beside the hip with its point towards the enemy.
READY = dict(
    hips=(0, -.075, .0), turn=(-26, 3, 0),          # metres beside, above and ahead of standing; yaw, forwards, to the left
    chest=(6, 7, 0), look=(0, 0),                   # the same for the back, on top of the hips. look is in the world
    arm=(-38, -52, .74), elbow=(-.9, -.35, -.55),   # from the shoulder to the hand: left, up, share of the length of the arm. And where the elbow goes
    blade=(8, 38), roll=0.,                         # where the point is. roll turns the edge
    shield=(-22, -39, .5), brace=(1, -.45, 1), face=(8, 3),  # the other hand, its elbow, and what the shield looks at
    travel=(0, 0),                                  # how far the whole figure has gone, to the left and ahead
)
FEET = dict(L=(.13, .23, 12), R=(-.16, -.21, -44))  # left, ahead, turned


class Move:
    def __init__(self, name, seconds, loop=False, start=None, end=None, **more):
        self.name, self.seconds, self.loop, self.keys, self.steps, self.wild = name, seconds, loop, {}, [], {}
        base = {**READY, **(start or {}), **more}
        last = {**READY, **(end or start or {}), **more}
        self.feet, self.start, self.last = {k: base.pop(k, last.get(k, v)) for k, v in FEET.items()}, base, last
        self.at(0, **{k: v for k, v in base.items()})

    def at(self, t, **channels):
        for k, v in channels.items():
            self.keys.setdefault(k, []).append((t, v))
        return self

    def back(self, t=None, but=()):
        """Everything returns to how it ends."""
        t = self.seconds if t is None else t
        gone = self.keys["travel"][-1][1]
        return self.at(t, **{k: v for k, v in self.last.items() if k in READY and k not in but and k != "travel"}).at(t, travel=gone)

    def step(self, foot, start, end, to, high=.07, heel=0.):
        """A foot goes somewhere: to is left, ahead and turned, in the world where the movement began."""
        self.steps.append((foot, start, end, to, high, heel))
        return self

    def roll(self, *keys):
        """Turns the whole figure head over heels, with keys of (seconds, degrees, how high the middle of the turn is)."""
        self.wild["tumble"] = [(t, (a, h)) for t, a, h in keys]
        return self

    def limb(self, foot, *keys):
        """A foot off the ground: (seconds, weight, left, up, ahead) from the hip, in the space of the pelvis."""
        self.wild[foot] = [(t, tuple(v)) for t, *v in keys]
        return self


class Actor:
    def __init__(self, path):
        self.glb = Glb(path)
        r, t = self.glb.clip("idle")
        s = self.stand = Pose(self.glb, r[0], t[0])
        for side in "LR":  # hands nearly closed: whatever they hold closes them for good
            self.fist(s, side)
        self.b = {n: s.at(n) for n in ("Bip01", "Pelvis", "Spine", "Spine1", "Spine2", "Neck", "Head", *(f"{x} {n}" for x in "LR" for n in ("Clavicle", "UpperArm", "Forearm", "Hand", "Finger1", "Finger4", "Thigh", "Calf", "Foot", "Toe0")))}
        up, needed = self.glb.parent, set()
        for i in self.b.values():
            while i >= 0:
                needed.add(i)
                i = up[i]
        bones = sorted(needed)
        Quick.below = {i: [k for k in bones if self.under(k, i)] for i in bones}
        self.stand = s = Quick(self.glb, s.r, s.t, bones)
        self.places = {}
        w, p = s.world()
        for x in "LR":  # the hand in its own space
            h, a, b = p[self.b[f"{x} Hand"]], p[self.b[f"{x} Finger1"]], p[self.b[f"{x} Finger4"]]
            along = unit((a+b)/2-h)
            palm = np.cross(b-a, along)*(1 if x == "L" else -1)
            q = inv(w[self.b[f"{x} Hand"]])
            self.places[x] = rotate(q, along), rotate(q, unit(palm-along*(palm@along)))
        # A strapped shield follows the forearm: where the back of the hand is, seen from there (as Held in Hands.cs has it)
        hand = self.b["L Hand"]
        self.outside, elbow = rotate(self.glb.rest_r[hand], -self.places["L"][1]), unit(-self.glb.rest_t[hand])
        self.outside = unit(self.outside-elbow*(self.outside@elbow))
        g = lambda n: p[self.b[n]]
        self.leg = {x: np.linalg.norm(g(f"{x} Thigh")-g(f"{x} Calf"))+np.linalg.norm(g(f"{x} Calf")-g(f"{x} Foot")) for x in "LR"}
        self.arm = {x: np.linalg.norm(g(f"{x} UpperArm")-g(f"{x} Forearm"))+np.linalg.norm(g(f"{x} Forearm")-g(f"{x} Hand")) for x in "LR"}
        # A foot flat on the ground, pointing ahead, from a pose in which it stands
        self.flat, self.ankle, self.ball = {}, {}, {}
        for x in "LR":
            toe = g(f"{x} Toe0")-g(f"{x} Foot")
            turned = np.degrees(np.arctan2(toe[0], toe[2]))
            self.flat[x] = mul(about(Y, np.radians(-turned)), w[self.b[f"{x} Foot"]])
            self.ankle[x], self.ball[x] = g(f"{x} Foot")[1], np.hypot(toe[0], toe[2])

    def fist(self, pose, side, much=52):
        r, p = pose.world()
        hand = pose.at(f"{side} Hand")
        for i, n in enumerate(self.glb.names):
            if f" {side} Finger" in n and "Finger0" not in n:
                a, b = pose.at(f"{side} Finger1"), pose.at(f"{side} Finger4")
                across, along = p[b]-p[a], p[a]-p[hand]
                palm = np.cross(across, along)*(1 if side == "L" else -1)
                pose.spin(i, about(np.cross(along, palm), np.radians(much)))
                r, p = pose.world()

    def under(self, i, top):
        while i >= 0 and i != top:
            i = self.glb.parent[i]
        return i == top

    def hand(self, pose, side):
        """Where the knuckles point and where the palm faces."""
        q = np.array(pose.wr[self.b[f"{side} Hand"]])
        return rotate(q, self.places[side][0]), rotate(q, self.places[side][1])

    def point(self, pose, side, along, palm):
        a, f = self.hand(pose, side)
        frame = lambda z, y: np.stack([np.cross(y, z), y, z], 1)
        z = unit(along)
        y = unit(np.asarray(palm)-z*(np.asarray(palm)@z))
        m = frame(z, y)@frame(a, f).T
        w = np.sqrt(max(1e-9, 1+np.trace(m)))/2
        q = np.array([m[2, 1]-m[1, 2], m[0, 2]-m[2, 0], m[1, 0]-m[0, 1], 4*w*w])
        if w < .05:  # half a turn
            e, v = np.linalg.eigh((m+m.T)/2)
            q = np.append(v[:, -1], 0)
        pose.spin(self.b[f"{side} Hand"], q/np.linalg.norm(q))

    def film(self, move):
        n = int(round(move.seconds*FPS))
        times = np.arange(n+1)/FPS
        c = {k: curve(v+([(move.seconds, v[0][1])] if move.loop and v[-1][0] < move.seconds else []), times) for k, v in move.keys.items()}
        wild = {k: curve(v, times) for k, v in move.wild.items()}
        feet, lifts, heels = {}, {}, {}
        for x in "LR":
            f, l, k = np.repeat(np.array([move.feet[x]], float), n+1, 0), np.zeros(n+1), np.zeros(n+1)
            for foot, start, end, to, high, heel in sorted((s for s in move.steps if s[0] == x), key=lambda s: s[1]):
                s = np.clip((times-start)/(end-start), 0, 1)
                f = np.where(times[:, None] >= start, f+(np.array(to, float)-f)*smooth(s)[:, None], f)
                l += np.sin(np.pi*np.clip(s*1.04, 0, 1))**.8*high
                k += np.sin(np.pi*s)*heel
            feet[x], lifts[x], heels[x] = f, l, k
        poses, thumbs = [], []
        # First where the shoulders are, for the way of the blade; then the hands
        for i in range(n+1):
            poses.append(self.body(c, i, feet, lifts, heels, wild))
        hands, edge = [], []
        for i, pose in enumerate(poses):
            p = pose.wp
            d, b = way(*c["arm"][i, :2]), way(*c["blade"][i])
            if "tumble" in wild:
                q = about(X, np.radians(wild["tumble"][i, 0]))
                d, b = rotate(q, d), rotate(q, b)
            hands.append(np.array(p[self.b["R UpperArm"]])+d*c["arm"][i, 2]*self.arm["R"])
            edge.append(b)
        hands, edge = np.array(hands), np.array(edge)
        speed = np.gradient(hands+edge*.7, 1/FPS, axis=0)
        for i, pose in enumerate(poses):
            q = about(X, np.radians(wild["tumble"][i, 0])) if "tumble" in wild else np.array([0, 0, 0, 1.])
            pose.reach("R Hand", hands[i], rotate(q, c["elbow"][i]))
            f, b = unit(pose.place(self.b["R Hand"])-pose.place(self.b["R Forearm"])), edge[i]
            side, v = b-f*(b@f), speed[i]-f*(speed[i]@f)
            thumbs.append(unit(side*2.2+rotate(q, Y)*.15-v*np.clip(np.linalg.norm(v)/9, 0, 1)*.9/max(1e-6, np.linalg.norm(v))))
        # No twitching of the wrist: what the forearm does is softened over a few frames
        thumbs = np.array(thumbs)
        for _ in range(3):
            thumbs[1:-1] = (thumbs[:-2]+2*thumbs[1:-1]+thumbs[2:])/4
        self.worst = 0
        for i, pose in enumerate(poses):
            f, b = unit(pose.place(self.b["R Hand"])-pose.place(self.b["R Forearm"])), edge[i]
            thumb = unit(rotate(about(f, np.radians(c["roll"][i, 0])), unit(thumbs[i]-f*(thumbs[i]@f))))
            cock = np.degrees(np.arctan2(b@thumb, b@f))
            held = np.clip(cock, 32, 128)
            self.worst = max(self.worst, abs(cock-held))
            a = np.radians(held)
            blade, knuckles = np.cos(a)*f+np.sin(a)*thumb, np.sin(a)*f-np.cos(a)*thumb
            self.twist(pose, "R", f, thumb, .62)
            self.point(pose, "R", knuckles, np.cross(blade, knuckles))
            self.left(pose, c, i, wild)
        if move.loop:
            poses[-1] = poses[0]
        return poses, edge

    def twist(self, pose, side, f, thumb, share):
        """Turn the forearm around itself, so that the thumb side of the hand faces thumb. The rest is left to the wrist."""
        along, palm = self.hand(pose, side)
        now = np.cross(along, palm)*(1 if side == "R" else -1)
        now = unit(now-f*(now@f))
        a = np.arctan2(np.cross(now, thumb)@f, now@thumb)
        pose.spin(self.b[f"{side} Forearm"], about(f, a*share))

    def left(self, pose, c, i, wild):
        q = about(X, np.radians(wild["tumble"][i, 0])) if "tumble" in wild else np.array([0, 0, 0, 1.])
        a = c["shield"][i]
        goal = pose.place(self.b["L UpperArm"])+rotate(q, way(a[0], a[1]))*a[2]*self.arm["L"]
        if "both" in c:  # both hands on the handle
            g = c["both"][i, 0]
            h, along, palm = pose.place(self.b["R Hand"]), *self.hand(pose, "R")
            handle = np.cross(along, palm)
            goal = goal+(h+along*.0-handle*.105-goal)*g
        pose.reach("L Hand", goal, rotate(q, c["brace"][i]))
        f, n = unit(pose.place(self.b["L Hand"])-pose.place(self.b["L Forearm"])), rotate(q, way(*c["face"][i]))
        out = unit(n-f*(n@f))
        if "both" in c:
            self.twist(pose, "L", f, unit(np.cross(out, f)), .5)
        else:
            now = rotate(np.array(pose.wr[self.b["L Forearm"]]), self.outside)
            pose.spin(self.b["L Forearm"], about(f, np.arctan2(np.cross(now, out)@f, now@out)))
        self.point(pose, "L", f, -out)
        if "both" in c and c["both"][i, 0] > .01:
            before = pose.r[self.b["L Hand"]].copy()
            along, palm = self.hand(pose, "R")
            self.point(pose, "L", unit(along+f*.25), -palm)
            pose.r[self.b["L Hand"]] = moves.mix(before, pose.r[self.b["L Hand"]], c["both"][i, 0])
            pose.fresh(pose.below[self.b["L Hand"]])

    def body(self, c, i, feet, lifts, heels, wild):
        p, b = self.stand.copy(), self.b
        body = b["Bip01"]
        h, t, ch, look, gone = c["hips"][i], c["turn"][i], c["chest"][i], c["look"][i], c["travel"][i]
        p.t[body] = p.t[body]+[h[0]+gone[0], h[1], h[2]+gone[1]]
        p.moved()
        yaw = about(Y, np.radians(t[0]))
        # Lean and tilt in the direction of the hips
        q = mul(yaw, mul(about(X, np.radians(t[1])), about(Z, np.radians(-t[2]))))
        p.spin(body, q)
        for bone, share in (("Spine", .12), ("Spine1", .42), ("Spine2", .46)):
            side = rotate(yaw, X)
            p.spin(b[bone], about(Y, np.radians(ch[0]*share)))
            p.spin(b[bone], about(side, np.radians(ch[1]*share)))
            p.spin(b[bone], about(rotate(yaw, Z), np.radians(-ch[2]*share)))
        # The head stays with the enemy as far as a neck can turn
        have = t[0]+ch[0]
        want = np.clip(look[0]-have, -72, 72)
        lean = np.clip(look[1]+(t[1]+ch[1])*.85, -45, 50)
        for bone, share in (("Neck", .42), ("Head", .58)):
            p.spin(b[bone], about(Y, np.radians(want*share)))
            p.spin(b[bone], about(rotate(about(Y, np.radians(have+want)), X), np.radians(-lean*share)))
        # Shoulders go with the arms
        for x, k, name in (("R", -1, "arm"), ("L", 1, "shield")):
            az, el, far = c[name][i]
            d = way(az, el)
            up, ahead = max(0, d[1]+.25)*22, (d@rotate(yaw, Z))*13*far
            p.spin(b[f"{x} Clavicle"], about(rotate(yaw, Z), np.radians(up*k*(1 if x == "L" else 1))))
            p.spin(b[f"{x} Clavicle"], about(Y, np.radians(-ahead*k)))
        if "tumble" in wild:  # head over heels around a point above the ground
            a, high = wild["tumble"][i]
            middle = (p.place(b["Spine1"])+p.place(b["Pelvis"]))/2
            turn = about(X, np.radians(a))
            p.t[body] = rotate(turn, p.t[body]-middle)+np.array([middle[0], high if high > 0 else middle[1], middle[2]])
            p.r[body] = mul(turn, p.r[body])
            p.moved()
        for x, k in (("L", 1), ("R", -1)):
            fx, fz, fy = feet[x][i]
            facing = about(Y, np.radians(fy))
            ankle = np.array([fx, self.ankle[x]+lifts[x][i], fz])
            hip = p.place(b[f"{x} Thigh"])
            pitch = heels[x][i]
            ball = np.array([0, 0, self.ball[x]])
            for _ in range(24):  # the heel comes up when the leg gets too short
                foot = ankle+rotate(facing, ball+rotate(about(X, np.radians(pitch)), -ball+[0, 0, 0]))
                foot[1] = ankle[1]+np.sin(np.radians(pitch))*self.ball[x]
                if np.linalg.norm(foot-hip) < self.leg[x]*.985 or pitch > 62:
                    break
                pitch += 3
            knee = rotate(about(Y, np.radians(fy*.75+t[0]*.25)), Z)+rotate(yaw, X)*.12*k
            stand = mul(facing, mul(about(X, np.radians(pitch)), self.flat[x]))
            if x in wild:  # off the ground
                w, lx, ly, lz = wild[x][i]
                q = mul(about(X, np.radians(wild["tumble"][i, 0])) if "tumble" in wild else np.array([0, 0, 0, 1.]), yaw)
                air = hip+rotate(q, np.array([lx*k, ly, lz])*self.leg[x])
                foot = foot+(air-foot)*w
                knee = knee*(1-w)+rotate(q, Z+Y*.25+X*.15*k)*w
                stand = moves.mix(stand, mul(q, mul(about(X, np.radians(28)), self.flat[x])), w)
            p.reach(f"{x} Foot", foot, knee)
            p.spin(b[f"{x} Foot"], mul(stand, inv(np.array(p.wr[b[f"{x} Foot"]]))))
        return p


# ---------------------------------------------------------------- what fighters do
ALL = []


def move(*a, **k):
    m = Move(*a, **k)
    ALL.append(m)
    return m


def write():
    m = move("ready", 3.2, loop=True)
    m.at(.8, hips=(.012, -.082, .008), chest=(7, 8.4, .6), arm=(-37, -51, .745), blade=(10, 41), shield=(-21, -37.5, .505))
    m.at(1.6, hips=(.004, -.09, .014), chest=(5, 9, 0), blade=(6, 36), arm=(-39, -53, .735), shield=(-22.5, -39.5, .495), look=(2, 0))
    m.at(2.4, hips=(-.012, -.08, .004), chest=(5.5, 7.6, -.6), blade=(5, 39), arm=(-39, -51.5, .74), shield=(-22, -38.5, .5), look=(-2, 0))

    # ---- light: a cut from the right shoulder down to the left hip
    m = move("slash", .74)
    m.at(.15, hips=(-.05, -.06, -.05), turn=(-44, 1, 0), chest=(-30, 0, -3), arm=(-112, 34, .72), elbow=(-1, -.2, -.7), blade=(-160, 62), shield=(-18, -30, .52))
    m.at(.19, arm=(-114, 37, .71), blade=(-166, 58))
    m.at(.245, turn=(-20, 5, 0), chest=(-10, 6, 0), arm=(-66, 22, .88), blade=(-128, 34), hips=(-.01, -.09, .06))
    m.at(.285, chest=(16, 14, 2), arm=(-14, -3, .97), blade=(-26, -2), hips=(.02, -.12, .14))
    m.at(.33, turn=(6, 9, 2), chest=(34, 18, 4), arm=(36, -30, .92), elbow=(-.5, .1, -.8), blade=(62, -26))
    m.at(.42, turn=(10, 9, 2), chest=(40, 20, 4), arm=(54, -48, .8), blade=(120, -34), hips=(.03, -.13, .17), shield=(62, -34, .56), face=(40, 0), brace=(1, -.3, -.6))
    m.at(.5, arm=(52, -50, .78), blade=(126, -32), chest=(37, 19, 3), hips=(.03, -.125, .16), turn=(8, 8, 1))
    m.step("L", .16, .3, (.12, .52, 10), .06).step("R", .36, .6, (-.17, .08, -44), .04)
    m.at(.12, travel=(0, 0)).at(.42, travel=(0, .24)).at(.62, travel=(0, .29))
    m.back()

    # ---- back again: from the left hip up and across to the right
    m = move("backslash", .72)
    m.at(.14, hips=(.03, -.1, -.02), turn=(6, 8, 2), chest=(38, 14, 3), arm=(62, -34, .72), elbow=(-.3, .5, -.8), blade=(142, -4), shield=(40, -30, .5), face=(44, 0), brace=(1, -.3, -.6))
    m.at(.18, arm=(64, -32, .71), blade=(150, 0), chest=(41, 14, 3))
    m.at(.24, turn=(-6, 6, 0), chest=(20, 11, 1), arm=(26, -12, .92), blade=(66, 0), hips=(.01, -.1, .07))
    m.at(.28, chest=(-6, 8, -1), arm=(-22, 2, .98), elbow=(-.6, -.3, -.6), blade=(-14, 6), hips=(-.01, -.1, .12))
    m.at(.325, turn=(-38, 4, -2), chest=(-24, 4, -3), arm=(-72, 14, .95), blade=(-96, 18))
    m.at(.42, turn=(-46, 3, -2), chest=(-32, 1, -4), arm=(-104, 20, .84), elbow=(-.9, -.4, -.7), blade=(-152, 34), hips=(-.03, -.09, .14), shield=(-14, -40, .56), face=(14, 4))
    m.at(.5, arm=(-102, 14, .82), blade=(-150, 38), chest=(-30, 2, -4), hips=(-.03, -.09, .14))
    m.step("L", .14, .28, (.14, .42, 14), .05).step("R", .3, .5, (-.16, .0, -44), .04)
    m.at(.1, travel=(0, 0)).at(.4, travel=(0, .17)).at(.6, travel=(0, .21))
    m.back()

    # ---- the third: over the head and straight down, with a step
    m = move("chop", .95)
    m.at(.2, hips=(-.03, -.03, -.07), turn=(-34, -5, 0), chest=(-14, -12, -2), arm=(-38, 108, .66), elbow=(-1, .5, .1), blade=(-150, 152 - 90), shield=(-20, -12, .55), face=(10, 10), look=(0, 0))
    m.at(.27, arm=(-34, 114, .64), blade=(-160, 40), chest=(-16, -14, -2), hips=(-.03, -.02, -.07))
    m.at(.345, turn=(-14, 3, 0), chest=(0, 2, 0), arm=(-22, 66, .86), blade=(-150, 74), hips=(0, -.08, .1))
    m.at(.385, chest=(8, 18, 0), arm=(-10, 22, .96), elbow=(-.8, -.2, -.5), blade=(-4, 52), hips=(.01, -.13, .2))
    m.at(.43, turn=(4, 14, 0), chest=(14, 30, 1), arm=(0, -26, .93), blade=(0, -14), hips=(.01, -.19, .27))
    m.at(.52, turn=(6, 15, 0), chest=(16, 34, 1), arm=(6, -46, .84), blade=(4, -30), hips=(.01, -.21, .28), shield=(58, -36, .6), face=(36, 6), brace=(1, -.3, -.6))
    m.at(.66, turn=(5, 14, 0), chest=(15, 32, 1), arm=(6, -47, .83), blade=(4, -28), hips=(.01, -.2, .27))
    m.step("R", .2, .4, (-.13, .48, -20), .1).step("L", .5, .82, (.15, .78, 12), .05)
    m.at(.18, travel=(0, 0)).at(.44, travel=(0, .38)).at(.8, travel=(0, .55))
    m.back()

    # ---- a thrust behind the shield
    m = move("thrust", .74)
    m.at(.17, hips=(-.02, -.11, -.08), turn=(-46, 4, 0), chest=(-20, 6, -2), arm=(-150, -18, .6), elbow=(-.6, .1, -1), blade=(2, 6), shield=(-20, -26, .55), face=(4, 4))
    m.at(.22, arm=(-152, -16, .59), blade=(1, 5))
    m.at(.3, turn=(-8, 10, 0), chest=(16, 14, 0), arm=(-6, -4, .97), elbow=(-.6, -.6, -.2), blade=(1, 0), hips=(.02, -.18, .3))
    m.at(.36, turn=(-2, 12, 0), chest=(22, 16, 0), arm=(-3, -5, 1.), blade=(1, -1), hips=(.02, -.19, .33), shield=(58, -44, .62), face=(50, -8), brace=(1, -.2, -.6))
    m.at(.43, arm=(-4, -6, .98), blade=(1, 0), hips=(.02, -.18, .32), chest=(21, 15, 0))
    m.step("L", .17, .31, (.1, .72, 6), .06).step("R", .42, .64, (-.17, .22, -44), .04)
    m.at(.16, travel=(0, 0)).at(.34, travel=(0, .3)).at(.62, travel=(0, .44))
    m.back()

    # ---- heavy: wound up long, a leap of a step, all the weight behind it
    m = move("cleave", 1.34)
    m.at(.3, hips=(-.05, -.13, -.13), turn=(-52, 2, -2), chest=(-34, -2, -4), arm=(-128, 48, .72), elbow=(-1, .2, -.4), blade=(-190, 48), shield=(-14, -22, .6), face=(8, 6))
    m.at(.52, hips=(-.05, -.12, -.14), turn=(-56, 0, -2), chest=(-38, -6, -4), arm=(-134, 60, .68), blade=(-204, 34), shield=(-16, -18, .62))
    m.at(.62, turn=(-30, 4, 0), chest=(-18, 0, 0), arm=(-92, 62, .82), blade=(-190, 58), hips=(0, -.02, .12))
    m.at(.67, chest=(6, 14, 2), arm=(-40, 34, .96), blade=(-96, 60), hips=(.01, -.08, .24))
    m.at(.71, turn=(4, 14, 2), chest=(26, 26, 4), arm=(4, -8, .98), elbow=(-.6, 0, -.7), blade=(-4, 4), hips=(.02, -.18, .32))
    m.at(.76, turn=(14, 17, 3), chest=(40, 32, 6), arm=(34, -40, .9), blade=(44, -36), hips=(.03, -.24, .36), shield=(74, -34, .62), face=(60, 4), brace=(1, -.1, -.7))
    m.at(.86, turn=(18, 18, 3), chest=(46, 34, 6), arm=(50, -56, .8), blade=(96, -42), hips=(.03, -.25, .37))
    m.at(1.02, turn=(16, 16, 3), chest=(42, 31, 5), arm=(50, -56, .8), blade=(98, -40), hips=(.03, -.23, .35), shield=(70, -34, .6))
    m.step("L", .5, .72, (.12, .82, 14), .12).step("R", .86, 1.16, (-.17, .38, -44), .05)
    m.at(.46, travel=(0, 0)).at(.76, travel=(0, .42)).at(1.12, travel=(0, .6))
    m.back()

    # ---- heavy, after another one: once around, the blade level
    m = move("whirl", 1.3)
    m.at(.28, hips=(-.03, -.15, -.04), turn=(-58, 6, 0), chest=(-40, 6, 0), arm=(-142, -4, .82), elbow=(-.6, -.5, -.6), blade=(-190, 2), shield=(-34, -30, .52), face=(-6, 4), look=(0, 0))
    m.at(.4, turn=(-62, 6, 0), chest=(-42, 6, 0), arm=(-146, -2, .82), blade=(-196, 4))
    m.at(.62, turn=(118, 7, 0), chest=(-6, 9, 0), arm=(86, 2, .97), blade=(60, 3), look=(150, 0), hips=(0, -.13, .06), shield=(210, -22, .6), face=(210, 0))
    m.at(.74, turn=(262, 9, 0), chest=(18, 12, 0), arm=(300, -4, .98), blade=(292, 0), look=(340, 0), hips=(0, -.17, .1), shield=(330, -20, .6), face=(330, 0))
    m.at(.86, turn=(356, 10, 2), chest=(36, 14, 2), arm=(414, -18, .9), blade=(446, -12), look=(360, 0), hips=(.02, -.19, .12), shield=(418, -30, .6), face=(410, 0))
    m.at(1.0, turn=(362, 9, 2), chest=(38, 14, 2), arm=(420, -26, .84), blade=(470, -14), look=(360, 0), shield=(420, -30, .58), face=(405, 0))
    m.at(1.3, turn=(334, 3, 0), chest=(6, 7, 0), arm=(322, -52, .74), blade=(368, 38), look=(360, 0), shield=(338, -39, .5), face=(368, 3), hips=(0, -.075, 0), elbow=READY["elbow"], brace=READY["brace"])
    m.at(.55, elbow=(0, -1, -.2), brace=(0, -1, 0)).at(.95, elbow=(-.4, -.2, -.8), brace=(.9, -.4, -.6))
    m.step("L", .36, .56, (-.1, .42, 100), .07).step("R", .5, .74, (-.12, .66, 215), .08).step("L", .72, .9, (.14, .74, 372), .06).step("R", .92, 1.14, (-.16, .3, 316), .05)
    m.at(.34, travel=(0, 0)).at(.86, travel=(0, .42)).at(1.2, travel=(0, .5))

    # ---- behind the shield
    guard = dict(hips=(0, -.13, .02), turn=(-30, 8, 0), chest=(6, 10, 0), shield=(-26, 6, .56), face=(2, 6), brace=(.9, -.6, .5), arm=(-62, -48, .7), blade=(-6, 30))
    m = move("block", 2.4, loop=True, start=guard)
    m.at(1.2, hips=(.004, -.138, .024), chest=(6, 11.4, 0), shield=(-26, 7, .565), blade=(-4, 32))
    m = move("blocked", .42, start=guard)
    m.at(.06, hips=(0, -.17, -.08), turn=(-40, 1, 0), chest=(0, 1, 0), shield=(-30, 4, .42), face=(4, 16), look=(0, 4))
    m.at(.16, hips=(0, -.16, -.075), shield=(-28, 5, .46), chest=(2, 5, 0))
    m.at(.08, travel=(0, -.05)).at(.2, travel=(0, -.09))
    m.back()
    # The shield flies out to the left and takes the other's weapon with it
    m = move("parry", .62)
    m.at(.07, shield=(-48, 2, .46), face=(-14, 4), brace=(1, -.5, .4), turn=(-38, 5, 0), chest=(-6, 7, 0), hips=(0, -.1, .02))
    m.at(.15, shield=(46, 12, .86), face=(62, 10), brace=(1, -.5, -.3), turn=(-6, 5, 0), chest=(20, 6, 2), hips=(.03, -.09, .09))
    m.at(.24, shield=(66, 14, .88), face=(84, 10), turn=(0, 5, 0), chest=(26, 6, 2), hips=(.03, -.09, .1), arm=(-64, -34, .7), blade=(-20, 44))
    m.at(.34, shield=(64, 10, .84), face=(80, 8), chest=(24, 6, 2))
    m.step("L", .05, .17, (.17, .36, 18), .03).step("L", .38, .56, FEET["L"], .03)
    m.back()

    # ---- hurt: thrown off balance, and thrown far
    m = move("stagger", .84)
    m.at(.07, hips=(0, -.06, -.1), turn=(-14, -10, 3), chest=(18, -17, 6), look=(16, 16), arm=(-70, -20, .8), blade=(-60, 30), shield=(58, -16, .72), face=(70, 0))
    m.at(.2, hips=(.0, -.13, -.13), turn=(-20, -5, 2), chest=(10, 4, 4), look=(6, -6), arm=(-74, -34, .8), blade=(-40, 10), shield=(52, -30, .74), face=(60, 0))
    m.at(.42, hips=(0, -.14, -.06), turn=(-28, 7, 0), chest=(4, 18, 0), look=(0, -8), arm=(-52, -50, .78), blade=(0, 14), shield=(-8, -40, .58), face=(16, 0))
    m.step("R", .03, .17, (-.18, -.52, -48), .05).step("L", .16, .34, (.15, -.12, 14), .05).step("R", .42, .62, (-.17, -.6, -44), .04)
    m.at(.05, travel=(0, -.03)).at(.24, travel=(0, -.32)).at(.6, travel=(0, -.39))
    m.back()
    m = move("reel", 1.75)
    m.at(.08, hips=(0, -.05, -.12), turn=(-8, -13, 4), chest=(26, -22, 8), look=(24, 22), arm=(-86, 6, .9), blade=(-120, 40), shield=(78, 0, .86), face=(100, 10))
    m.at(.26, hips=(.02, -.13, -.16), turn=(-12, -7, 2), chest=(16, -6, 4), look=(10, 4), arm=(-78, -30, .88), blade=(-96, -20), shield=(70, -30, .84), face=(80, 0))
    m.at(.55, hips=(.0, -.24, -.08), turn=(-22, 14, -2), chest=(4, 24, -4), look=(-6, -26), arm=(-46, -64, .84), blade=(-30, -40), shield=(44, -56, .78), face=(50, -10))
    m.at(1.0, hips=(.01, -.25, -.06), turn=(-24, 17, 0), chest=(6, 27, 0), look=(4, -28), arm=(-42, -66, .84), blade=(-24, -44), shield=(40, -58, .78), face=(46, -10))
    m.at(1.32, hips=(0, -.2, -.04), turn=(-24, 13, 0), chest=(6, 20, 0), look=(0, -12), arm=(-42, -62, .8), blade=(-14, -20))
    m.step("R", .03, .18, (-.2, -.58, -50), .06).step("L", .16, .34, (.18, -.24, 16), .06).step("R", .34, .54, (-.2, -.86, -46), .05).step("L", 1.3, 1.55, (.13, -.38, 12), .04)
    m.at(.05, travel=(0, -.03)).at(.3, travel=(0, -.42)).at(.62, travel=(0, -.62))
    m.back()

    # ---- out of the way
    m = move("hop", .56)
    m.at(.08, hips=(0, -.16, .03), turn=(-24, 10, 0), chest=(4, 12, 0)).at(.2, hips=(0, -.02, -.05), turn=(-28, 12, 0), chest=(4, 12, 0), shield=(10, -16, .62)).at(.36, hips=(0, -.17, -.04), turn=(-28, 9, 0), chest=(6, 14, 0))
    m.step("L", .07, .31, (.13, -1.5, 12), .16).step("R", .06, .27, (-.17, -1.95, -44), .13)
    m.at(.05, travel=(0, 0)).at(.3, travel=(0, -1.62)).at(.42, travel=(0, -1.74))
    m.back()
    tuck = dict(arm=(-30, -46, .55), blade=(-70, 24), shield=(30, -40, .5), face=(20, 10), elbow=(-1, -.2, -.2), brace=(1, -.2, -.2))
    m = move("roll", .82)
    m.at(.1, hips=(0, -.3, .12), turn=(-14, 30, 0), chest=(4, 34, 0), look=(0, -40), **tuck)
    m.at(.2, hips=(0, -.4, .1), turn=(0, 20, 0), chest=(0, 52, 0), look=(0, -70)).at(.5, hips=(0, -.42, .02), turn=(-4, 14, 0), chest=(0, 54, 0), look=(0, -70), arm=(-28, -40, .5), shield=(26, -36, .48))
    m.at(.62, hips=(0, -.34, 0), turn=(-14, 12, 0), chest=(4, 34, 0), look=(0, -16)).at(.12, travel=(0, .16)).at(.3, travel=(0, 1.15)).at(.52, travel=(0, 2.3)).at(.7, travel=(0, 2.72)).at(.82, travel=(0, 2.76))
    m.roll((0, 0, .95), (.09, 14, .76), (.18, 82, .5), (.3, 176, .4), (.42, 268, .2), (.54, 346, .47), (.62, 360, .64), (.82, 360, .95))
    m.limb("L", (0, 0, 0, -.9, .1), (.1, 0, 0, -.8, 0), (.2, 1, .1, -.62, .2), (.34, 1, .08, -.5, .34), (.48, 1, .1, -.56, .34), (.58, 0, .1, -.62, .3))
    m.limb("R", (0, 0, 0, -.9, -.1), (.08, 0, 0, -.8, -.1), (.18, 1, .1, -.7, .0), (.34, 1, .08, -.52, .3), (.46, 1, .1, -.6, .26), (.55, 0, .1, -.7, .1))
    m.step("L", .1, .5, (.13, 3.0, 12), 0).step("R", .1, .5, (-.16, 2.55, -44), 0)
    m.back(but=("travel",))

    # ---- thrown on the back, and up again
    flat = dict(hips=(0, -.6, 0), turn=(-8, 0, 0), chest=(4, -4, 0), look=(10, 6), arm=(-86, -34, .92), elbow=(-.6, -1, .3), blade=(-84, 6), shield=(74, -34, .86), face=(20, 10), brace=(.8, -1, .3))
    m = move("floored", .95)
    m.at(.07, hips=(0, -.02, -.1), turn=(-10, -12, 0), chest=(8, -20, 0), look=(8, 24), arm=(-80, 10, .9), blade=(-110, 40), shield=(74, 6, .88), face=(90, 10))
    m.at(.34, **flat).at(.95, **flat)
    m.roll((0, 0, .95), (.1, -16, .93), (.2, -46, .68), (.34, -82, .27), (.41, -92, .17), (.5, -86, .22), (.6, -90, .165), (.95, -90, .165))
    m.limb("L", (0, 0, 0, -.9, 0), (.1, .7, .05, -.85, .4), (.3, 1, .1, -.72, .62), (.44, 1, .14, -.82, .22), (.6, 1, .16, -.7, .02), (.95, 1, .16, -.7, .0))
    m.limb("R", (0, 0, 0, -.9, 0), (.1, .4, .05, -.9, .2), (.3, 1, .12, -.8, .5), (.44, 1, .2, -.92, .06), (.56, 1, .2, -.9, -.07), (.95, 1, .2, -.9, -.07))
    m.at(.04, travel=(0, -.03)).at(.36, travel=(0, -.92)).at(.6, travel=(0, -1.12)).at(.95, travel=(0, -1.12))
    m = move("rise", 1.35, start=flat, end=READY)
    m.at(.3, hips=(0, -.6, 0), turn=(-14, 8, 0), chest=(8, 26, 0), look=(4, -10), arm=(-70, -40, .8), shield=(40, -30, .7))
    m.at(.62, hips=(0, -.44, .0), turn=(-26, 16, 0), chest=(8, 32, 0), look=(0, -14), arm=(-50, -58, .82), blade=(-30, -6), shield=(-16, -40, .55), face=(14, 8), elbow=READY["elbow"], brace=READY["brace"])
    m.at(.95, hips=(0, -.2, .02), turn=(-26, 14, 0), chest=(6, 22, 0), look=(0, -8))
    m.roll((0, -90, .165), (.26, -62, .3), (.5, -14, .48), (.72, 0, .66), (1.0, 0, .86), (1.35, 0, .95))
    m.limb("L", (0, 1, .16, -.7, 0), (.26, 1, .12, -.45, .62), (.46, .6, .1, -.5, .5), (.62, 0, .1, -.6, .3))
    m.limb("R", (0, 1, .2, -.9, -.07), (.28, 1, .2, -.4, .5), (.44, .5, .16, -.4, .2), (.6, 0, .1, -.6, -.1))
    m.back()

    # ---- the other one is helpless: all the way in, and out again
    m = move("finish", 1.55)
    m.at(.26, hips=(-.03, -.12, -.14), turn=(-54, 4, 0), chest=(-26, 4, -3), arm=(-156, -10, .56), elbow=(-.6, .2, -1), blade=(2, 2), shield=(16, -10, .8), face=(30, 10), brace=(1, -.6, 0))
    m.at(.34, arm=(-158, -8, .55))
    m.at(.44, turn=(-4, 13, 0), chest=(20, 18, 0), arm=(4, -12, .9), elbow=(-.7, -.6, -.2), blade=(2, 10), hips=(.02, -.2, .3), shield=(20, -2, .7), face=(30, 10))
    m.at(.6, turn=(0, 12, 0), chest=(24, 16, 0), arm=(6, -8, .86), blade=(2, 16), hips=(.02, -.16, .34), look=(0, 4))
    m.at(.9, turn=(-2, 10, 0), chest=(22, 14, 0), arm=(5, -8, .85), blade=(2, 17), hips=(.02, -.15, .33))
    m.at(1.06, turn=(-44, 2, 0), chest=(-20, 0, -3), arm=(-96, -14, .8), elbow=(-.9, -.1, -.8), blade=(-60, 20), hips=(-.02, -.1, .04), shield=(16, 0, .82), face=(24, 8))
    m.at(1.2, arm=(-100, -22, .8), blade=(-90, -10))
    m.step("L", .24, .42, (.12, .74, 8), .07).step("R", 1.02, 1.26, (-.17, .24, -44), .05)
    m.at(.24, travel=(0, 0)).at(.46, travel=(0, .3)).at(1.25, travel=(0, .46))
    m.back()

    # ---- without words
    m = move("taunt", 1.7)
    for t in (.42, .8):
        m.at(t-.16, arm=(-70, 4, .74), blade=(-20, 66), shield=(10, -6, .7), face=(-10, 8), chest=(-8, 2, 0), brace=(.7, -.9, .1))
        m.at(t, arm=(-22, -4, .72), blade=(66, 24), chest=(8, 6, 0), shield=(6, -4, .66), face=(-14, 8))
        m.at(t+.08, arm=(-26, -4, .72), blade=(60, 28), shield=(6, -6, .64))
    m.at(1.12, arm=(-84, 22, .9), blade=(-50, 62), chest=(10, -10, 0), hips=(0, -.03, .02), look=(0, 12), shield=(60, -14, .8), face=(70, 6), brace=(1, -.4, -.3))
    m.at(1.36, arm=(-82, 18, .9), blade=(-52, 58), chest=(9, -8, 0), shield=(58, -16, .8), look=(0, 8))
    m.back()
    m = move("drink", 1.5)
    m.at(.34, shield=(-14, 22, .46), face=(70, 30), brace=(1, -.6, .1), chest=(4, 2, 0), arm=(-46, -60, .8), blade=(-8, 6), hips=(0, -.05, 0))
    m.at(.56, shield=(-18, 30, .45), chest=(4, -8, 0), look=(0, 22)).at(1.0, shield=(-18, 32, .45), chest=(4, -10, 0), look=(0, 26))
    m.at(1.2, shield=(6, -4, .54), look=(0, 0), chest=(6, 4, 0))
    m.back()
    m = move("hurl", .95)
    m.at(.3, turn=(-54, -4, 0), chest=(-26, -8, -4), hips=(-.04, -.06, -.1), arm=(-130, 46, .72), elbow=(-1, .2, -.4), blade=(-170, 60), shield=(4, 14, .9), face=(80, 10), brace=(1, -.6, 0))
    m.at(.36, arm=(-134, 48, .72)).at(.45, chest=(14, 12, 2), arm=(-26, 34, .98), blade=(-10, 60), turn=(4, 9, 0), hips=(0, -.1, .1))
    m.at(.55, chest=(34, 26, 4), arm=(28, -34, .92), blade=(40, -40), turn=(12, 12, 0), shield=(70, -40, .7), hips=(0, -.12, .14))
    m.step("L", .22, .42, (.13, .5, 12), .08).step("R", .5, .74, (-.16, .08, -44), .04)
    m.at(.2, travel=(0, 0)).at(.5, travel=(0, .24)).at(.74, travel=(0, .29))
    m.back()

    # ---- with both hands: greatswords, hammers, clubs
    heavy = dict(both=1., hips=(0, -.1, 0), turn=(-34, 5, 0), chest=(4, 9, 0), arm=(-4, -56, .66), elbow=(-1, -.5, -.3), blade=(24, 62), shield=(-20, -50, .7), face=(60, 0), brace=(1, -.6, -.1))
    m = move("heavy ready", 3.6, loop=True, start=heavy)
    m.at(.9, hips=(.01, -.108, .008), chest=(5, 10.6, .5), blade=(25, 65)).at(1.8, hips=(0, -.115, .012), chest=(4, 11, 0), blade=(23, 60)).at(2.7, hips=(-.01, -.106, .004), chest=(4, 9.6, -.5), blade=(23, 63))
    m = move("smash", 2.1, start=heavy)
    m.at(.4, hips=(-.03, -.05, -.1), turn=(-30, -6, 0), chest=(-10, -14, -3), arm=(-20, 86, .7), elbow=(-1, .4, .2), blade=(-160, 96 - 40), look=(0, 0))
    m.at(.8, hips=(-.03, -.02, -.13), turn=(-32, -9, 0), chest=(-12, -20, -3), arm=(-26, 112, .72), blade=(-168, 26))
    m.at(.9, hips=(-.02, -.02, .0), turn=(-16, 2, 0), chest=(0, 0, 0), arm=(-10, 74, .9), blade=(-160, 74))
    m.at(.96, hips=(0, -.12, .16), turn=(-4, 12, 0), chest=(6, 18, 0), arm=(0, 24, .97), elbow=(-.9, -.3, -.2), blade=(0, 62))
    m.at(1.02, hips=(.01, -.28, .28), turn=(2, 20, 0), chest=(8, 36, 0), arm=(4, -34, .95), blade=(2, -24), look=(0, -16))
    m.at(1.12, hips=(.01, -.32, .29), turn=(2, 21, 0), chest=(8, 40, 0), arm=(4, -40, .94), blade=(2, -34))
    m.at(1.42, hips=(.01, -.31, .28), turn=(2, 21, 0), chest=(8, 39, 0), arm=(4, -40, .94), blade=(2, -33))
    m.step("L", .78, 1.0, (.17, .84, 12), .14).step("R", 1.5, 1.8, (-.17, .36, -44), .05)
    m.at(.74, travel=(0, 0)).at(1.04, travel=(0, .4)).at(1.75, travel=(0, .57))
    m.back()
    m = move("sweep", 1.75, start=heavy)
    m.at(.36, hips=(-.05, -.14, -.05), turn=(-62, 3, 0), chest=(-36, 4, -4), arm=(-96, -6, .74), elbow=(-.8, .2, -1), blade=(-168, 22), look=(0, 0))
    m.at(.66, turn=(-66, 2, 0), chest=(-40, 3, -4), arm=(-100, 0, .74), blade=(-178, 20), hips=(-.06, -.15, -.07))
    m.at(.76, turn=(-24, 6, 0), chest=(-10, 10, 0), arm=(-56, -8, .88), blade=(-116, 8), hips=(0, -.18, .1))
    m.at(.83, turn=(8, 9, 2), chest=(20, 14, 3), arm=(4, -14, .92), elbow=(-.6, -.4, -.6), blade=(-8, -4), hips=(.02, -.2, .2))
    m.at(.91, turn=(28, 10, 3), chest=(44, 16, 4), arm=(62, -12, .8), blade=(94, 0), hips=(.04, -.2, .24))
    m.at(1.04, turn=(34, 9, 3), chest=(50, 14, 4), arm=(78, -8, .74), blade=(140, 12), hips=(.04, -.18, .23))
    m.at(1.2, turn=(33, 9, 3), chest=(48, 14, 4), arm=(76, -10, .74), blade=(138, 12))
    m.step("L", .62, .84, (.2, .6, 24), .09).step("R", 1.2, 1.5, (-.17, .16, -44), .05)
    m.at(.6, travel=(0, 0)).at(.92, travel=(0, .26)).at(1.5, travel=(0, .37))
    m.back()
    left = dict(turn=(34, 9, 3), chest=(48, 14, 4), arm=(76, -10, .74), elbow=(-.4, .3, -.9), blade=(140, 12), hips=(.04, -.16, .0))
    m = move("backsweep", 1.5, start=heavy)
    m.at(.3, **left).at(.48, **{**left, "chest": (52, 12, 4), "blade": (148, 14)})
    m.at(.58, turn=(10, 8, 0), chest=(20, 12, 0), arm=(36, -8, .86), blade=(74, 6), hips=(.02, -.18, .12))
    m.at(.65, turn=(-20, 7, -2), chest=(-10, 11, -2), arm=(-20, -6, .93), elbow=(-.8, -.3, -.4), blade=(-14, 0), hips=(-.01, -.18, .18))
    m.at(.74, turn=(-52, 6, -3), chest=(-34, 8, -4), arm=(-78, 0, .84), blade=(-116, 6), hips=(-.04, -.17, .2), elbow=(-.8, .1, -.9))
    m.at(.88, turn=(-58, 5, -3), chest=(-40, 6, -4), arm=(-96, 4, .78), blade=(-166, 14)).at(1.0, turn=(-57, 5, -3), chest=(-39, 6, -4), arm=(-95, 3, .78), blade=(-164, 14))
    m.step("R", .44, .66, (-.2, .3, -60), .08).step("L", .86, 1.1, (.13, .62, 12), .06).step("R", 1.1, 1.36, (-.17, .18, -44), .04)
    m.at(.42, travel=(0, 0)).at(.76, travel=(0, .28)).at(1.3, travel=(0, .39))
    m.back()
    m = move("leap", 2.05, start=heavy)
    m.at(.45, hips=(0, -.34, -.06), turn=(-34, 22, 0), chest=(-6, 24, 0), arm=(-60, -46, .8), elbow=(-1, .2, -.6), blade=(-150, 20), look=(0, 6))
    m.at(.58, hips=(0, -.36, -.02), blade=(-160, 24)).at(.74, hips=(0, .28, .1), turn=(-24, 4, 0), chest=(-8, -10, 0), arm=(-22, 92, .8), blade=(-164, 50), look=(0, -10))
    m.at(.92, hips=(0, .52, .06), turn=(-22, -4, 0), chest=(-8, -20, 0), arm=(-20, 112, .8), blade=(-168, 28), look=(0, -24))
    m.at(1.04, hips=(0, .3, .06), turn=(-8, 10, 0), chest=(4, 8, 0), arm=(-6, 62, .94), blade=(-150, 84))
    m.at(1.13, hips=(0, -.24, .1), turn=(0, 20, 0), chest=(8, 34, 0), arm=(4, -28, .96), elbow=(-.9, -.3, -.2), blade=(2, -10), look=(0, -16))
    m.at(1.22, hips=(0, -.4, .12), turn=(2, 22, 0), chest=(8, 42, 0), arm=(4, -40, .94), blade=(2, -32)).at(1.5, hips=(0, -.38, .12), turn=(2, 21, 0), chest=(8, 40, 0), arm=(4, -40, .94), blade=(2, -30))
    m.limb("L", (.6, 0, .05, -.95, .1), (.72, 1, .06, -.86, .1), (.9, 1, .1, -.6, .5), (1.04, 1, .1, -.8, .5), (1.11, 0, .1, -.9, .3))
    m.limb("R", (.62, 0, .05, -.95, -.2), (.74, 1, .06, -.9, -.24), (.9, 1, .12, -.66, -.3), (1.04, 1, .1, -.86, .0), (1.11, 0, .1, -.9, 0))
    m.step("L", .62, 1.1, (.17, 4.02, 12), 0).step("R", .62, 1.1, (-.17, 3.4, -44), 0).step("R", 1.55, 1.85, (-.17, 3.52, -44), .05)
    m.at(.56, travel=(0, 0)).at(.72, travel=(0, .5)).at(1.12, travel=(0, 3.55)).at(1.3, travel=(0, 3.68)).at(1.85, travel=(0, 3.76))
    m.back(but=("travel",))
    m = move("roar", 2.2, start=heavy)
    m.at(.4, both=0., hips=(0, -.22, -.02), turn=(-10, 14, 0), chest=(0, 26, 0), look=(0, -20), arm=(-50, -50, .7), blade=(-70, 20), shield=(50, -44, .7), face=(70, 0))
    m.at(.72, both=0., hips=(0, -.02, .06), turn=(0, -4, 0), chest=(0, -26, 0), look=(0, 26), arm=(-78, 4, .92), blade=(-84, 40), shield=(78, 4, .92), face=(90, 40), elbow=(-.4, -1, -.3), brace=(.4, -1, -.3))
    m.at(1.0, both=0., chest=(8, -27, 0), look=(10, 24), arm=(-80, 8, .93), shield=(80, 0, .92)).at(1.28, both=0., chest=(-8, -27, 0), look=(-10, 26), arm=(-78, 2, .92), shield=(80, 8, .93)).at(1.5, both=0., chest=(0, -20, 0), look=(0, 16), arm=(-74, 0, .9), shield=(74, 0, .9), hips=(0, -.04, .04))
    m.back()
    # The weapon across, both hands high
    m = move("heavy block", 2.4, loop=True, start={**heavy, **dict(hips=(0, -.15, -.02), turn=(-18, 4, 0), chest=(2, 6, 0), arm=(-34, 6, .66), elbow=(-1, -.8, .2), blade=(74, 26), shield=(30, 4, .7), brace=(1, -.8, .2))})
    m.at(1.2, hips=(.004, -.156, -.016), blade=(75, 28), chest=(2, 7.2, 0))
    m = move("heavy blocked", .5, start={**heavy, **dict(hips=(0, -.15, -.02), turn=(-18, 4, 0), chest=(2, 6, 0), arm=(-34, 6, .66), elbow=(-1, -.8, .2), blade=(74, 26), shield=(30, 4, .7), brace=(1, -.8, .2))})
    m.at(.06, hips=(0, -.19, -.12), turn=(-22, -3, 0), chest=(0, -4, 0), arm=(-36, 0, .52), blade=(74, 40), look=(0, 4)).at(.18, hips=(0, -.18, -.1), arm=(-35, 2, .56), blade=(74, 36), chest=(1, 1, 0))
    m.at(.08, travel=(0, -.06)).at(.24, travel=(0, -.12))
    m.back()
    m = move("heavy hurt", 1.1, start=heavy)
    m.at(.08, hips=(0, -.08, -.1), turn=(-20, -8, 2), chest=(16, -14, 5), look=(14, 12), blade=(0, 80), arm=(-20, -30, .72)).at(.26, hips=(0, -.17, -.1), turn=(-30, 4, 1), chest=(8, 8, 2), look=(4, -8), arm=(-14, -54, .7), blade=(10, 48)).at(.6, hips=(0, -.16, -.05), chest=(4, 16, 0))
    m.step("R", .04, .2, (-.18, -.44, -48), .05).step("L", .3, .55, (.14, .0, 12), .04)
    m.at(.05, travel=(0, -.03)).at(.3, travel=(0, -.2)).at(.55, travel=(0, -.23))
    m.back()

    # ---- a bow in the left hand
    archer = dict(hips=(0, -.04, 0), turn=(-62, 2, 0), chest=(-8, 2, 0), look=(0, 0), arm=(-20, -50, .6), elbow=(-1, -.3, -.6), blade=(20, 60), shield=(6, -46, .84), face=(86, 0), brace=(1, -.4, 0), L=(.1, .26, -10), R=(-.08, -.2, -84))
    aimed = dict(turn=(-70, 0, 0), chest=(-14, -1, 0), shield=(1, 2, .99), face=(90, 0), brace=(.6, -1, 0), arm=(28, 9, .52), elbow=(-1, .25, -.55), blade=(20, 74))
    m = move("bow ready", 3, loop=True, start=archer)
    m.at(1.5, chest=(-8, 4, 0), shield=(6, -48, .84), hips=(0, -.05, .01))
    m = move("draw", .95, start=archer, end={**archer, **aimed})
    m.at(.3, turn=(-66, 1, 0), chest=(-2, 1, 0), shield=(2, -4, .93), arm=(24, -6, .84), elbow=(-.8, -.6, -.3), blade=(10, 80)).at(.8, **aimed)
    m.back()
    m = move("drawn", 2, loop=True, start={**archer, **aimed})
    m.at(1, chest=(-14, 0, 0), shield=(1, 2.6, .99))
    m = move("loose", .7, start={**archer, **aimed}, end=archer)
    m.at(.05, arm=(-28, 9, .6), blade=(-20, 74), shield=(4, 3, 1)).at(.14, arm=(-52, 8, .66), chest=(-18, -2, 0), blade=(-40, 70)).at(.3, arm=(-50, 4, .66), shield=(4, 0, .98))
    m.back()


def sheet(actor, m, poses, edge, folder, count=10):
    """Sticks from the side, the front and above, for a quick look."""
    from PIL import Image, ImageDraw
    size, scale = 250, 95
    pic = Image.new("RGB", (size*count, size*3), "#f4f1ea")
    d = ImageDraw.Draw(pic)
    b = actor.b
    lines = [("Pelvis", "Spine1", "#333", 5), ("Spine1", "Spine2", "#333", 6), ("Spine2", "Neck", "#333", 6), ("Neck", "Head", "#333", 4)]
    for x, col in (("L", "#2a6fb0"), ("R", "#c0432a")):
        lines += [("Neck", f"{x} UpperArm", col, 3), (f"{x} UpperArm", f"{x} Forearm", col, 4), (f"{x} Forearm", f"{x} Hand", col, 4), ("Pelvis", f"{x} Thigh", col, 3), (f"{x} Thigh", f"{x} Calf", col, 5), (f"{x} Calf", f"{x} Foot", col, 5), (f"{x} Foot", f"{x} Toe0", col, 4)]
    for k in range(count):
        i = round(k*(len(poses)-1)/(count-1))
        _, p = poses[i].world()
        along, palm = actor.hand(poses[i], "R")
        blade = np.cross(along, palm)
        grip = p[b["R Hand"]]+along*.07
        la, lp = actor.hand(poses[i], "L")
        mid = (p[b["L Hand"]]+p[b["L Forearm"]])/2
        centre = p[b["Bip01"]]
        for row, (u, v) in enumerate(((2, 1), (0, 1), (0, 2))):
            def at(q):
                c = centre if row != 2 else centre
                base = (size*k+size/2, size*row+size*(.86 if row < 2 else .5))
                return (base[0]+(q[u]-c[u])*scale*(1 if u == 2 else -1), base[1]-(q[v]-(0 if row < 2 else c[v]))*scale)
            if row < 2:
                d.line([(size*k, size*row+size*.86+1), (size*k+size, size*row+size*.86+1)], fill="#bbb")
            for s, e, col, w in lines:
                d.line([at(p[b[s]]), at(p[b[e]])], fill=col, width=w)
            d.line([at(grip), at(grip+blade*.85)], fill="#111", width=2)
            across = np.cross(-lp, la)
            d.line([at(mid-la*.25), at(mid+la*.25)], fill="#7aa7d0", width=3)
            d.line([at(mid), at(mid-lp*.18)], fill="#7aa7d0", width=2)
            h = at(p[b["Head"]]+Y*.1)
            d.ellipse([h[0]-10, h[1]-10, h[0]+10, h[1]+10], outline="#333", width=3)
        d.text((size*k+6, 4), f"{m.name} {i/FPS:.2f}", fill="#000")
    pic.save(Path(folder)/f"{m.name}.png")


if __name__ == "__main__":
    args = sys.argv[1:]
    folder = args.pop(args.index("--sheet")+1) if "--sheet" in args else None
    names = [a for a in args if not a.startswith("-")]
    if folder:
        FPS = 30
    moves.FPS = FPS
    write()
    out = root/"core/models/fight.glb"
    actor = Actor(root/"core/models/man.glb")
    made = []
    for m in ALL:
        if names and m.name not in names:
            continue
        poses, edge = actor.film(m)
        made.append((m.name, poses))
        if folder:
            Path(folder).mkdir(parents=True, exist_ok=True)
            sheet(actor, m, poses, edge, folder)
        if "-v" in args or actor.worst > 30:
            print(f"{m.name:12} {m.seconds:.2f} s, wrist {actor.worst:.0f} degrees too far")
    if not names and not folder:
        # Only the bones that a fight moves, and those they hang on
        glb, bones = actor.glb, actor.stand.bones
        keep = {old: new for new, old in enumerate(bones)}
        nodes = [{"name": glb.names[i], "rotation": glb.rest_r[i].tolist(), "translation": glb.rest_t[i].tolist(), **({"children": c} if (c := [keep[k] for k in bones if glb.parent[k] == i]) else {})} for i in bones]
        glb.json = {"asset": {"version": "2.0", "generator": "core/tools/fight.py"}, "scene": 0, "scenes": [{"nodes": [0]}], "nodes": nodes, "accessors": [], "bufferViews": [], "meshes": [], "skins": [], "animations": []}
        glb.bin, glb.names, glb.parent = bytearray(), [glb.names[i] for i in bones], [keep.get(glb.parent[i], -1) for i in bones]
        glb.rest_r, glb.rest_t = glb.rest_r[bones], glb.rest_t[bones]
        for name, poses in made:
            glb.write(name, np.array([p.r[bones] for p in poses]), np.array([p.t[bones] for p in poses]))
        for empty in ("meshes", "skins"):
            glb.json.setdefault(empty, [])
        glb.save(out)
        print(f"{out.name}: {len(made)} movements, {out.stat().st_size/1e6:.2f} MB")
