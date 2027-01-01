"""
Own animation clips for the people: sitting, typing, talking, sipping coffee, carrying, lifting, pushing a trolley,
holding a cable reel, working at a rack (standing, reaching up, kneeling) and cycling.

    blender -b --factory-startup -P tools/models/blender/people_anims.py -- [--only Clip,Clip] [--preview dir]

Reads the rig (and the walk cycle under the carried loads) of the CC0 Quaternius people in game/assets/models/people/
and writes only the skeleton plus our clips to people/anims_male.glb and people/anims_female.glb (no character mesh).

Every clip is described as what the body does in space: where the pelvis is, how the spine bends, where the hands and
feet are. A small solver turns that into bone rotations (two-bone IK for arms and legs), so hands really rest on the
desk, the load and the rack, and feet stay on the floor. Lengths are in game metres; the game draws people at about
0.94 of the model size, S converts. Axes here: +x the person's left, +y forward, +z up (turned to the rig's -y front).
"""
import bpy, math, os, sys
from mathutils import Matrix, Vector, Quaternion, Euler
from math import sin, cos, pi, radians as rad

HERE = os.path.dirname(os.path.abspath(__file__))
PEOPLE = os.path.normpath(os.path.join(HERE, '..', '..', '..', 'game', 'assets', 'models', 'people'))
FPS = 24
S = 1 / 0.94
SEAT, DESK, TABLE = 0.47, 0.775, 0.66     # chair seat, desk top with the laptop on it, meeting table


def V(x, y, z):
    """Game metres (left, forward, up) to the rig."""
    return Vector((x * S, -y * S, z * S))


def D(x, y, z):
    return Vector((x, -y, z)).normalized()


def wave(t, period, phase=0.0):
    """-1..1, whole periods per loop keep the clip seamless."""
    return sin(2 * pi * (t / period + phase))


def smooth(x):
    x = min(1, max(0, x))
    return x * x * (3 - 2 * x)


def pulse(t, a, b, ease=0.35):
    """0 outside a..b, 1 inside, eased at both ends."""
    return smooth((t - a) / ease) * smooth((b - t) / ease)


def keys(t, *pts):
    """Eased interpolation through (time, value) points; values are numbers or vectors."""
    if t <= pts[0][0]: return pts[0][1]
    for (t0, v0), (t1, v1) in zip(pts, pts[1:]):
        if t <= t1:
            k = smooth((t - t0) / (t1 - t0))
            return v0 * (1 - k) + v1 * k
    return pts[-1][1]


class Hand:
    """Where a wrist is, which way the fingers point and the palm faces, where the elbow goes and how far the fingers curl."""
    def __init__(self, at, fingers, palm, elbow, curl=0.35, thumb=0.2, spread=None):
        self.at, self.fingers, self.palm, self.elbow = at, fingers, palm, elbow
        self.curl, self.thumb = curl, thumb
        self.spread = spread  # per-finger extra curl: index, middle, ring, pinky


class Pose:
    def __init__(self):
        self.body = Vector((0, 0, 0))      # offset of the pelvis from standing (rig units)
        self.pelvis = (0, 0, 0)            # pitch (+ forward), yaw (+ left), roll, degrees
        self.spine = (0, 0, 0)             # spread over the four spine bones
        self.neck = (0, 0, 0)
        self.shrug = [0, 0]                # left, right, degrees up
        self.hands = [None, None]
        self.feet = [None, None]           # (ankle-ground position, pitch (toes down +), yaw out)
        self.knee = [None, None]
        self.base = None                   # a frame of the walk to lay the upper body over


def rot(pitch, yaw, roll):
    """Degrees to a rotation about the rig's axes; pitch + leans forward (towards -y)."""
    return (Matrix.Rotation(rad(yaw), 3, 'Z') @ Matrix.Rotation(rad(pitch), 3, 'X') @ Matrix.Rotation(rad(roll), 3, 'Y')).to_4x4()


def frame(y, side):
    """Rotation matrix with the first axis along y and the second as near to side as it can be."""
    y = y.normalized(); z = (side - y * side.dot(y)).normalized(); x = y.cross(z)
    return Matrix((y, z, x)).transposed()


class Rig:
    SPINE = ['Hips', 'Abdomen', 'Torso', 'Chest']

    def __init__(self, arm):
        self.arm = arm
        self.rest = {b.name: b.matrix_local.copy() for b in arm.data.bones}
        self.head = {b.name: b.head_local.copy() for b in arm.data.bones}
        self.parent = {b.name: b.parent.name if b.parent else None for b in arm.data.bones}
        self.order = []
        def walk(b):
            self.order.append(b.name)
            for c in b.children: walk(c)
        for b in arm.data.bones:
            if not b.parent: walk(b)
        # the ankle joint seen from the foot bone
        self.ankle = {s: Vector((self.head['Foot.' + s].x, self.head['LowerLeg.' + s].y + 0.021, 0.101 if self.head['UpperLeg.L'].z < 1 else 0.076)) for s in 'LR'}
        self.stand = self.head['UpperLeg.L'].z

    def about(self, name, r):
        h = self.head[name]
        return Matrix.Translation(h) @ r @ Matrix.Translation(-h)

    def limb(self, root, a, b, target, pole, lens, rest_bend, carried):
        """Two-bone IK: world matrices (as deltas from rest) for the upper and lower bone. pole = where the joint points."""
        la, lb = lens
        d = target - root; dist = min(max(d.length, abs(la - lb) + 1e-3), (la + lb) * 0.998)
        n = d.normalized()
        p = (pole - n * pole.dot(n)).normalized()
        c = (la * la + dist * dist - lb * lb) / (2 * la * dist)
        joint = root + n * la * c + p * la * math.sqrt(max(0, 1 - c * c))
        end = root + n * dist
        out = []
        for name, frm, to, tail in ((a, root, joint, b), (b, joint, end, None)):
            rest_dir = (self.head[tail] - self.head[a]) if tail else (self.end[name] - self.head[name])
            # the inside of the joint (where it folds to) keeps the skin of elbow and knee on the right side
            r = frame(to - frm, -p) @ frame(rest_dir, rest_bend).transposed()
            out.append(Matrix.Translation(frm) @ r.to_4x4() @ Matrix.Translation(-self.head[name]))
        return out, end

    def solve(self, pose):
        """World (armature space) matrix per bone."""
        self.end = {'LowerArm.L': self.head['Wrist.L'], 'LowerArm.R': self.head['Wrist.R'], 'LowerLeg.L': self.ankle['L'], 'LowerLeg.R': self.ankle['R']}
        delta = {}   # bone -> matrix that moves it from rest to the pose
        base = pose.base
        def inherit(n): return delta[self.parent[n]] if self.parent[n] else Matrix.Identity(4)
        hips = self.head['UpperLeg.L'].copy(); hips.x = 0
        pel = Matrix.Translation(pose.body) @ Matrix.Translation(hips) @ rot(*pose.pelvis) @ Matrix.Translation(-hips)
        for n in self.order:
            side = n[-1] if n[-2:] in ('.L', '.R') else ''
            i = 0 if side == 'L' else 1; sg = 1 if side == 'L' else -1
            stem = n[:-2] if side else n
            if n == 'Root': delta[n] = Matrix.Identity(4)
            elif n == 'Body':
                delta[n] = (base[n] @ self.rest[n].inverted() @ Matrix.Translation(pose.body)) if base else pel
            elif n in self.SPINE:
                p, y, r = pose.spine; w = (0.15, 0.3, 0.3, 0.25)[self.SPINE.index(n)]
                own = self.about(n, rot(p * w, y * w, r * w))
                if base and n == 'Hips': own = own @ self.local(base, n, 1.0)
                elif base: own = own @ self.local(base, n, 0.45)
                delta[n] = inherit(n) @ own
            elif n in ('Neck', 'Head'):
                p, y, r = pose.neck
                delta[n] = inherit(n) @ self.about(n, rot(p / 2, y / 2, r / 2))
            elif stem == 'Shoulder':
                delta[n] = inherit(n) @ self.about(n, Matrix.Rotation(-sg * rad(pose.shrug[i]), 4, 'Y'))
            elif stem == 'UpperArm':
                h = pose.hands[i]
                root = inherit(n) @ self.head[n]
                la = (self.head['LowerArm.' + side] - self.head[n]).length; lb = (self.head['Wrist.' + side] - self.head['LowerArm.' + side]).length
                (up, lo), end = self.limb(root, n, 'LowerArm.' + side, h.at, h.elbow, (la, lb), Vector((0, -1, 0)), None)
                delta[n] = up
                # the hand, and the forearm turned half way with it so the wrist does not wring
                rh = frame(h.fingers, h.palm) @ frame(Vector((sg, 0, 0)), Vector((0, 0, -1))).transposed()
                hand = Matrix.Translation(end) @ rh.to_4x4() @ Matrix.Translation(-self.head['Wrist.' + side])
                axis = (end - lo @ self.head['LowerArm.' + side]).normalized()
                a = lo.to_3x3() @ Vector((0, 0, -1)); b = rh @ Vector((0, 0, -1))
                a = (a - axis * a.dot(axis)).normalized(); b = (b - axis * b.dot(axis))
                tw = 0 if b.length < 0.2 else math.atan2(axis.dot(a.cross(b.normalized())), a.dot(b.normalized()))
                mid = lo @ self.head['LowerArm.' + side]
                lo = Matrix.Translation(mid) @ Matrix.Rotation(max(-1.9, min(1.9, tw)) * 0.55, 4, axis) @ Matrix.Translation(-mid) @ lo
                delta['LowerArm.' + side] = lo; delta['Wrist.' + side] = hand
            elif stem in ('LowerArm', 'Wrist'): pass
            elif stem[:-1] in ('Index', 'Middle', 'Ring', 'Pinky'):
                h = pose.hands[i]; f = ('Index', 'Middle', 'Ring', 'Pinky').index(stem[:-1]); j = int(stem[-1])
                c = h.curl + (h.spread[f] if h.spread else 0)
                delta[n] = inherit(n) @ self.about(n, Matrix.Rotation(sg * c * (0, 1.0, 1.25, 0.9, 0.0)[j], 4, 'Y'))
            elif stem[:-1] == 'Thumb':
                h = pose.hands[i]; j = int(stem[-1])
                ax = Vector((0.35, 0.75 * sg, 0.45 * sg))
                delta[n] = inherit(n) @ self.about(n, Matrix.Rotation(h.thumb * (0, 0.9, 0.8, 0.6)[j], 4, ax.normalized()))
            elif stem == 'UpperLeg':
                if base:
                    # the feet stay where the walk has them, the legs follow the moved pelvis
                    legs = {k: base[k + side] @ self.rest[k + side].inverted() for k in ('UpperLeg.', 'LowerLeg.', 'Foot.')}
                    root = inherit(n) @ self.head[n]; knee = legs['LowerLeg.'] @ self.head['LowerLeg.' + side]; end = legs['LowerLeg.'] @ self.ankle[side]
                    la = (self.head['LowerLeg.' + side] - self.head[n]).length; lb = (self.ankle[side] - self.head['LowerLeg.' + side]).length
                    (delta[n], delta['LowerLeg.' + side]), _ = self.limb(root, n, 'LowerLeg.' + side, end, knee - (root + end) / 2 + Vector((0, -0.15, 0)), (la, lb), Vector((0, 1, 0)), None)
                    delta['Foot.' + side] = legs['Foot.']
                    continue
                at, pitch, yaw = pose.feet[i]
                fh = self.head['Foot.' + side]
                foot = Matrix.Translation(at) @ (Matrix.Rotation(sg * rad(yaw), 4, 'Z') @ Matrix.Rotation(rad(pitch), 4, 'X')) @ Matrix.Translation(-Vector((fh.x, fh.y, 0)))
                delta['Foot.' + side] = foot
                root = inherit(n) @ self.head[n]
                la = (self.head['LowerLeg.' + side] - self.head[n]).length; lb = (self.ankle[side] - self.head['LowerLeg.' + side]).length
                (up, lo), _ = self.limb(root, n, 'LowerLeg.' + side, foot @ self.ankle[side], pose.knee[i] or D(0.12 * sg, 1, 0.1), (la, lb), Vector((0, 1, 0)), None)
                delta[n] = up; delta['LowerLeg.' + side] = lo
            elif stem in ('LowerLeg', 'Foot'): pass
            else: delta[n] = inherit(n)
        return {n: delta[n] @ self.rest[n] for n in self.order}

    def local(self, base, n, k):
        """How the base clip turns bone n against its parent, scaled by k, as a turn about its rest head."""
        p = self.parent[n]
        d = (base[p] @ self.rest[p].inverted()).inverted() @ base[n] @ self.rest[n].inverted()
        q = Quaternion().slerp(d.to_quaternion(), k)
        return self.about(n, q.to_matrix().to_4x4())

    def key(self, world, f):
        for n in self.order:
            p = self.parent[n]
            par = world[p] @ self.rest[p].inverted() if p else Matrix.Identity(4)
            basis = self.rest[n].inverted() @ par.inverted() @ world[n]
            b = self.arm.pose.bones[n]; b.rotation_mode = 'QUATERNION'
            loc, q, _ = basis.decompose()
            if n in self.last and self.last[n].dot(q) < 0: q.negate()
            self.last[n] = q.copy()
            b.location, b.rotation_quaternion, b.scale = loc, q, (1, 1, 1)
            b.keyframe_insert('rotation_quaternion', frame=f); b.keyframe_insert('location', frame=f)


# ------------------------------------------------------------------ the clips
def breathe(p, t, amount=1.0):
    b = wave(t, 4.0)
    p.spine = (p.spine[0] - 0.9 * b * amount, p.spine[1], p.spine[2])
    p.shrug = [p.shrug[0] + 1.3 * b * amount, p.shrug[1] + 1.3 * b * amount]


def seated(rig, back=0.0, lean=6, z=None):
    """Hips on the chair, feet flat on the floor."""
    p = Pose()
    p.body = Vector((0, 0.045 * S + back * S, ((SEAT if z is None else z) + 0.085) * S - rig.stand))
    p.pelvis = (-4, 0, 0); p.spine = (lean, 0, 0)
    p.feet = [(V(0.13, 0.36, 0), 0, 8), (V(-0.13, 0.33, 0), 0, 8)]
    p.knee = [D(0.25, 1, 0.4), D(-0.25, 1, 0.4)]
    return p


def sit_type(rig, t):
    """Typing on the laptop, a look at the other screen, the right hand to the trackpad and back. 8 s."""
    p = seated(rig, -0.03, 13)
    look = pulse(t, 4.6, 6.6, 0.5)
    pad = pulse(t, 2.9, 4.5, 0.35)
    p.spine = (13 + 0.8 * wave(t, 8), 3 * look, 0.8 * wave(t, 8, 0.2))
    p.neck = (13 - 7 * look, -24 * look + 2 * wave(t, 4), 1.5 * wave(t, 8, 0.4))
    hands = []
    busy = 1 - 0.85 * look
    for i, sg in enumerate((1, -1)):
        k = pad if i == 1 else 0
        drift = 0.014 * wave(t, (4, 8 / 3)[i], 0.3 * i) * busy
        tap = 0.005 * wave(t, (0.4, 1 / 3)[i], 0.2 * i) * busy * (1 - k)
        at = V(sg * 0.085 + drift - 0.0 * k, 0.385 + 0.012 * wave(t, 8 / 3, 0.5 * i) * busy - 0.045 * k, DESK + 0.075 + tap)
        if k: at = at + V(0.055, 0, 0) * k
        h = Hand(at, D(-sg * 0.16, 1, -0.22), D(0, 0.1 * sg * 0 - 0.15, -1), D(sg * 0.75, -0.5, -0.75), 0.42, 0.25)
        # every finger has its own rhythm, in short bursts
        h.spread = [0.16 * max(0, wave(t, per, ph + 0.37 * i)) * busy * (1 - k) for per, ph in ((0.4, 0), (1 / 3, .3), (0.5, .6), (8 / 13, .1))]
        if k: h.spread[0] -= 0.2 * k
        hands.append(h)
    p.hands = hands
    breathe(p, t, 0.8)
    return p


def sit_read(rig, t):
    """Leaning back from the screen for a moment: one hand at the chin, the other on the desk. 8 s."""
    p = seated(rig, 0.02, 1)
    p.feet = [(V(0.14, 0.40, 0), 0, 6), (V(-0.1, 0.2, 0), 28, 4)]
    p.neck = (6 + 2.5 * wave(t, 4, 0.3), 8 * wave(t, 8), 4)
    p.spine = (5, 2 * wave(t, 8, 0.1), 2)
    p.hands = [Hand(V(0.15, 0.37 + 0.004 * wave(t, 4), DESK + 0.035), D(-0.75, 0.75, -0.05), D(0, 0, -1), D(0.8, -0.4, -0.7), 0.3),
               Hand(None, D(0.35, 0.2, 1), D(0.5, -0.9, 0.1), D(-0.45, 0.6, -1), 0.95, 0.35)]
    chin = self_head(rig, p) + V(0.0, 0.075, -0.155)
    p.hands[1].at = chin + V(-0.035, 0.03, -0.045 + 0.004 * wave(t, 2))
    breathe(p, t)
    return p


def self_head(rig, p):
    """Where the head joint ends up for this pose (hands left out)."""
    q = Pose(); q.__dict__.update(p.__dict__)
    q.hands = [Hand(V(0.3, 0.2, 0.9), D(0, 1, 0), D(0, 0, -1), D(1, 0, -1)), Hand(V(-0.3, 0.2, 0.9), D(0, 1, 0), D(0, 0, -1), D(-1, 0, -1))]
    return rig.solve(q)['Head'].to_translation()


def sit_rest(rig, t):
    """Sitting easy: hands on the thighs, looking about. 8 s."""
    p = seated(rig, 0.03, 2)
    p.feet = [(V(0.16, 0.38, 0), 0, 12), (V(-0.13, 0.27, 0), 0, 8)]
    p.spine = (3, 3 * wave(t, 8), 1.5 * wave(t, 8, 0.2))
    p.neck = (3 + 2 * wave(t, 4), 16 * wave(t, 8, 0.05), 2 * wave(t, 8))
    for i, sg in enumerate((1, -1)):
        p.hands[i] = Hand(V(sg * 0.135, 0.205 - 0.02 * i, SEAT + 0.205), D(-sg * 0.35, 1, -0.15), D(0, -0.1, -1), D(sg * 0.9, -0.5, -0.5), 0.3)
    breathe(p, t)
    return p


def sit_talk(rig, t):
    """Talking across the table: leaning in, the hands follow the words. 8 s."""
    p = sit_rest(rig, t)
    p.body = p.body + V(0, 0.03, 0)
    p.spine = (11 + 2 * wave(t, 4), 5 * wave(t, 8), 2 * wave(t, 8, 0.3))
    p.neck = (1 + 4 * wave(t, 2) * pulse(t, 0.5, 5.5), 10 * wave(t, 8, 0.1), 3 * wave(t, 8 / 3))
    gr = pulse(t, 0.3, 3.6, 0.5); gl = pulse(t, 2.2, 5.6, 0.5)
    for i, (sg, g) in enumerate(((1, gl), (-1, gr))):
        a, b = p.hands[i], Hand(V(sg * (0.17 + 0.03 * wave(t, 8 / 5, .3 * i)), 0.37 + 0.03 * wave(t, 2, .2 * i), 0.86 + 0.045 * wave(t, 4 / 3, .4 * i)),
                                D(-sg * 0.25, 1, 0.25), D(-sg * 0.75, 0.1, 0.7), D(sg * 0.6, -0.5, -0.9), 0.28, 0.1)
        p.hands[i] = mix(a, b, g)
    breathe(p, t)
    return p


def mix(a, b, k):
    return Hand(a.at.lerp(b.at, k), a.fingers.lerp(b.fingers, k).normalized(), a.palm.lerp(b.palm, k).normalized(), a.elbow.lerp(b.elbow, k).normalized(),
                a.curl * (1 - k) + b.curl * k, a.thumb * (1 - k) + b.thumb * k)


def standing(rig, t, weight=0.0, width=0.11):
    """Standing with the weight on one leg (weight -1 right .. 1 left)."""
    p = Pose()
    p.body = V(0.045 * weight, 0.0, -0.018 - 0.008 * abs(weight))
    p.pelvis = (0, 0, -3.5 * weight); p.spine = (1, 0, 4.5 * weight)
    p.feet = [(V(width, 0.07, 0), 0, 10), (V(-width, 0.05, 0), 0, 12)]
    return p


def side_hand(sg, t):
    return Hand(V(sg * 0.235, 0.05 + 0.006 * wave(t, 4), 0.845), D(sg * -0.05, 0.16, -1), D(-sg, 0.1, 0), D(sg * 0.4, -1, 0), 0.38)


def stand_talk(rig, t):
    """Explaining something: weight shifts, open hands, nods. 8 s."""
    p = standing(rig, t, 0.8 * wave(t, 8))
    p.spine = (p.spine[0] + 2, 4 * wave(t, 8, 0.2), p.spine[2])
    p.neck = (2 + 4 * wave(t, 2) * pulse(t, 1, 6), 7 * wave(t, 8, 0.15), 3 * wave(t, 4))
    gr = pulse(t, 0.4, 4.4, 0.55); gl = pulse(t, 2.6, 6.8, 0.55)
    for i, (sg, g) in enumerate(((1, gl), (-1, gr))):
        b = Hand(V(sg * (0.2 + 0.035 * wave(t, 8 / 5, .3 * i)), 0.27 + 0.035 * wave(t, 2, .25 * i), 1.07 + 0.05 * wave(t, 4 / 3, .4 * i)),
                 D(-sg * 0.2, 1, 0.35), D(-sg * 0.7, 0.1, 0.75), D(sg * 0.45, -0.7, -0.8), 0.26, 0.1)
        p.hands[i] = mix(side_hand(sg, t), b, g)
    breathe(p, t)
    return p


def stand_sip(rig, t):
    """A mug in the right hand, lifted to the mouth twice, the left hand under the elbow. 8 s."""
    p = standing(rig, t, -0.7 + 0.25 * wave(t, 8))
    up = max(pulse(t, 1.0, 2.7, 0.6), pulse(t, 5.0, 6.4, 0.55))
    p.neck = (1 - 9 * up, 9 * wave(t, 8, 0.6) * (1 - up), 0)
    p.spine = (1 - 2 * up, 2 * wave(t, 8), p.spine[2])
    head = self_head(rig, p)
    rest = Hand(V(-0.13, 0.25, 1.06), D(0.55, 0.85, 0.05), D(0.85, -0.5, 0.0), D(-0.6, -0.5, -0.9), 0.85, 0.45)
    sip = Hand(head + V(-0.075, 0.185, -0.085), D(0.75, 0.15, 0.45), D(0.35, -1, 0.1), D(-0.75, 0.25, -0.8), 0.85, 0.45)
    p.hands = [Hand(V(-0.03, 0.17, 0.965), D(-1, 0.2, 0.05), D(0, -0.9, 0.35), D(0.7, -0.3, -0.8), 0.45), mix(rest, sip, up)]
    breathe(p, t)
    return p


# --- at a rack: its front is 0.5 m ahead
def rack_plug(rig, t):
    """Both hands in the rack at chest height: the left steadies, the right plugs and turns. 8 s."""
    p = standing(rig, t, 0.5 * wave(t, 8), 0.13)
    p.feet[0] = (V(0.13, 0.15, 0), 0, 8); p.feet[1] = (V(-0.14, -0.04, 0), 0, 18)
    p.body = p.body + V(0, 0.05, -0.02)
    reach = keys(t, (0, 0.0), (0.9, 1.0), (1.6, 1.0), (2.3, 0.0), (3.0, 1.0), (4.6, 1.0), (5.3, 0.1), (6.2, 1.0), (7.0, 1.0), (8, 0.0))
    level = keys(t, (0, 0.0), (2.0, 0.0), (2.8, 1.0), (5.0, 1.0), (6.0, -0.6), (7.2, -0.6), (8, 0.0))
    p.spine = (9 + 2 * reach, -5 * level, 2 * wave(t, 8, .1))
    p.neck = (8 - 7 * level, -5, -4 + 3 * wave(t, 4))
    turn = 0.5 * wave(t, 0.8) * pulse(t, 3.2, 4.6, 0.3)
    p.hands = [Hand(V(0.15, 0.345, 1.16 + 0.06 * level), D(-0.25, 1, 0.3), D(-0.35, 0.4, -0.9), D(0.75, -0.4, -0.75), 0.4, 0.2),
               Hand(V(-0.07 + 0.015 * wave(t, 2), 0.27 + 0.075 * reach, 1.2 + 0.11 * level), D(0.12, 1, 0.1), D(0.75 + turn, 0, -0.7 + turn), D(-0.75, -0.4, -0.75), 0.55, 0.5)]
    breathe(p, t, 0.7)
    return p


def rack_reach(rig, t):
    """Up on the toes now and then to the top units, the other hand on the frame. 6 s."""
    p = standing(rig, t, 0.5, 0.12)
    up = keys(t, (0, 0.0), (0.9, 1.0), (2.6, 1.0), (3.3, 0.35), (4.0, 1.0), (5.0, 1.0), (6, 0.0))
    p.feet = [(V(0.12, 0.13 + 0.0 * up, 0.0), 16 * up, 8), (V(-0.13, 0.03, 0.0), 24 * up, 12)]
    p.body = p.body + V(0.0, 0.07, 0.022 * up)
    p.spine = (3 - 7 * up, 7 * up, 5 * up + 1)
    p.neck = (-12 - 10 * up, -3, 0)
    p.shrug = [0, 20 * up]
    p.hands = [Hand(V(0.19, 0.38, 1.24), D(0.05, 0.6, 0.9), D(-0.1, 1, -0.6), D(0.8, -0.3, -0.75), 0.3, 0.2),
               Hand(V(-0.1 + 0.02 * wave(t, 2) * up, 0.29 + 0.05 * up, 1.38 + 0.24 * up), D(0.05, 0.75, 0.8), D(0.4, 0.55, -0.6), D(-0.9, -0.2, -0.5), 0.35, 0.45)]
    breathe(p, t, 0.6)
    return p


def rack_kneel(rig, t):
    """Down on the right knee at the lowest units, both hands at work. 8 s."""
    p = Pose()
    low = 0.5
    p.body = Vector((0, 0, 0)) + V(0, -0.06, 0) + Vector((0, 0, low * S - rig.stand))
    p.pelvis = (6, -6, 0)
    look = pulse(t, 4.8, 6.6, 0.5)
    p.spine = (20 + 2 * wave(t, 4) - 7 * look, 3 * wave(t, 8), 2 * wave(t, 8, .2))
    p.neck = (16 - 14 * look, -6 + 10 * look, 4 * wave(t, 8))
    # left foot flat in front, right knee on the floor behind, on the toes
    p.feet = [(V(0.15, 0.26, 0), 0, 8), (V(-0.13, -0.42, 0.045), 62, 4)]
    p.knee = [D(0.25, 1, 0.3), D(-0.1, 1, -0.6)]
    r = keys(t, (0, 0.0), (1.0, 1.0), (2.2, 1.0), (2.9, 0.2), (3.7, 1.0), (4.8, 1.0), (5.4, 0.3), (6.8, 0.3), (7.4, 0.9), (8, 0.0))
    tw = 0.5 * wave(t, 0.8) * pulse(t, 1.1, 2.3, 0.3)
    p.hands = [Hand(V(0.13, 0.33, 0.56), D(-0.2, 1, -0.1), D(-0.5, 0.2, -0.85), D(0.9, -0.3, -0.3), 0.45, 0.25),
               Hand(V(-0.08, 0.27 + 0.075 * r, 0.53 + 0.02 * wave(t, 2)), D(0.1, 1, -0.05), D(0.75 + tw, 0, -0.7 + tw), D(-0.9, -0.3, -0.35), 0.55, 0.5)]
    breathe(p, t, 0.7)
    return p


# --- loads; the game puts the crate and the reel between the hands
def crate_hands(z, y, wob=0.0, roll=0.0):
    return [Hand(V(0.2, y, z + roll), D(-0.3, 1, 0.1), D(-0.6, 0, 0.8), D(0.5, -0.9, -0.6), 0.5, 0.1),
            Hand(V(-0.2, y, z - roll), D(0.3, 1, 0.1), D(0.6, 0, 0.8), D(-0.5, -0.9, -0.6), 0.5, 0.1)]


def carry(rig, t, n=None):
    p = standing(rig, t, 0.5 * wave(t, 4)) if n is None else Pose()
    step = 0 if n is None else n
    p.spine = (-6, 0, p.spine[2] if n is None else 0)          # leaning back against the weight
    p.neck = (6, 0, 0)
    p.hands = crate_hands(0.93 + 0.008 * cos(4 * pi * step) + 0.004 * wave(t, 4), 0.27, roll=0.008 * sin(2 * pi * step))
    p.shrug = [-3, -3]
    if n is None: breathe(p, t)
    return p


def lift(rig, t):
    """Squat, take the crate by its bottom edges, stand up with a straight back. 1.5 s, plays once."""
    down = keys(t, (0, 0.0), (0.5, 1.0), (0.68, 1.0), (1.35, 0.0), (1.5, 0.0))
    have = smooth((t - 0.5) / 0.15)
    p = carry(rig, 0)
    a = Pose(); a.__dict__.update(p.__dict__)
    a.body = V(0, -0.13 * down, -0.018 - 0.46 * down)
    a.pelvis = (22 * down, 0, 0)
    a.spine = (-6 * have * (1 - down) + 20 * down, 0, 0)
    a.neck = (6 - 14 * down, 0, 0)
    a.feet = [(V(0.17, 0.05, 0), 0, 16), (V(-0.17, -0.02, 0), 12 * down, 16)]
    a.knee = [D(0.45, 1, 0.2), D(-0.45, 1, 0.2)]
    z = 0.93 + (0.06 - 0.93) * down; y = 0.27 + 0.09 * down
    held = crate_hands(z, y)
    a.hands = [mix(side_hand(1, 0), held[0], smooth(t / 0.45)), mix(side_hand(-1, 0), held[1], smooth(t / 0.45))]
    return a


def push(rig, t, n=None):
    """Both hands on the trolley handle (0.97 m up, 0.42 m ahead), the body leaning into it."""
    p = standing(rig, t, 0.4 * wave(t, 4)) if n is None else Pose()
    walk = n is not None
    p.body = V(0, -0.05 if walk else -0.03, -0.03 if walk else -0.018)
    p.spine = (21 if walk else 9, 0, p.spine[2]); p.neck = (-12 if walk else 2, 0 if walk else 8 * wave(t, 4), 0)
    for i, sg in enumerate((1, -1)):
        p.hands[i] = Hand(V(sg * 0.19, 0.345, 1.0), D(-sg * 0.12, 0.9, -0.15), D(0, 0.35, -1), D(sg * 0.7, -0.7, -0.6), 0.85, 0.55)
    if not walk: breathe(p, t)
    return p


def reel(rig, t, n=None):
    """A cable reel held low by its axle, one hand at each side, arms nearly straight."""
    p = standing(rig, t, 0.5 * wave(t, 4)) if n is None else Pose()
    step = 0 if n is None else n
    p.spine = (-3, 0, p.spine[2] if n is None else 0); p.neck = (6, 0, 0)
    for i, sg in enumerate((1, -1)):
        p.hands[i] = Hand(V(sg * 0.155, 0.255, 0.865 + 0.008 * cos(4 * pi * step)), D(-sg * 0.08, 0.75, -0.75), D(-sg, 0, 0), D(sg * 0.5, -1, -0.1), 0.7, 0.4)
    if n is None: breathe(p, t)
    return p


def ride(rig, t):
    """On a Dutch bike: upright, hands on the grips, feet following the pedals. One turn of the cranks, 1.2 s."""
    p = Pose()
    p.body = V(0.008 * wave(t, 1.2), -0.31, 0) + Vector((0, 0, 1.045 * S - rig.stand))
    p.pelvis = (8, 0, 1.5 * wave(t, 1.2)); p.spine = (9, 0, -1.5 * wave(t, 1.2)); p.neck = (-11, 0, 0)
    for i, sg in enumerate((1, -1)):
        a = 2 * pi * t / 1.2 + pi * i
        c, s = cos(a), sin(a)
        p.feet[i] = (V(sg * 0.14, -0.05 + 0.13 * s - 0.08, 0.31 + 0.13 * c), 10 - 12 * c + 6 * s, 2)
        p.knee[i] = D(sg * 0.06, 1, 0.4)
        p.hands[i] = Hand(V(sg * 0.3, 0.03, 1.065), D(-sg * 0.05, 1, -0.2), D(0, -0.2, -1), D(sg * 0.6, -0.8, -0.6), 0.85, 0.5)
    return p


# name: (function, seconds, loops, walk cycle underneath)
CLIPS = {
    'Sit_Type': (sit_type, 8, False), 'Sit_Read': (sit_read, 8, False), 'Sit_Rest': (sit_rest, 8, False), 'Sit_Talk': (sit_talk, 8, False),
    'Stand_Talk': (stand_talk, 8, False), 'Stand_Sip': (stand_sip, 8, False),
    'Rack_Plug': (rack_plug, 8, False), 'Rack_Reach': (rack_reach, 6, False), 'Rack_Kneel': (rack_kneel, 8, False),
    'Lift': (lift, 1.5, False), 'Carry_Idle': (carry, 4, False), 'Carry_Walk': (carry, 0, True),
    'Push_Idle': (push, 4, False), 'Push_Walk': (push, 0, True), 'Reel_Idle': (reel, 4, False), 'Reel_Walk': (reel, 0, True),
    'Ride': (ride, 1.2, False),
}


def assign(arm, act):
    if not arm.animation_data: arm.animation_data_create()
    arm.animation_data.action = act
    if act and hasattr(act, 'slots') and len(act.slots): arm.animation_data.action_slot = act.slots[0]


def build(source, target, only, preview):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = FPS
    bpy.ops.import_scene.gltf(filepath=os.path.join(PEOPLE, source))
    arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    for t in list(arm.animation_data.nla_tracks): arm.animation_data.nla_tracks.remove(t)
    rig = Rig(arm)
    walk = bpy.data.actions['Walk']; assign(arm, walk)
    n = round(walk.frame_range[1]); cycle = []
    for f in range(n + 1):
        bpy.context.scene.frame_set(f)
        cycle.append({b.name: b.matrix.copy() for b in arm.pose.bones})
    made = []
    for name, (fn, secs, walks) in CLIPS.items():
        if only and name not in only: continue
        act = bpy.data.actions.new(name); made.append(act)
        assign(arm, act); rig.last = {}
        frames = n if walks else round(secs * FPS)
        for f in range(frames + 1):
            if walks: p = fn(rig, 0, f / n); p.base = cycle[f]
            else: p = fn(rig, f / FPS)
            rig.key(rig.solve(p), f)
    if preview: previews(arm, made, preview, source[:4])
    for a in list(bpy.data.actions):
        if a not in made: bpy.data.actions.remove(a)
    for o in list(bpy.data.objects):
        if o.type == 'MESH' or o.type == 'CAMERA' or o.type == 'LIGHT': bpy.data.objects.remove(o)
    # one speck of our own, tied to the root bone: without a skin the importer would not make a skeleton
    me = bpy.data.meshes.new('Rig'); me.from_pydata([(0, 0, 0), (0.0005, 0, 0), (0, 0.0005, 0)], [], [(0, 1, 2)])
    o = bpy.data.objects.new('Rig', me); bpy.context.scene.collection.objects.link(o); o.parent = arm
    o.vertex_groups.new(name='Root').add([0, 1, 2], 1, 'REPLACE'); o.modifiers.new('Armature', 'ARMATURE').object = arm
    bpy.ops.export_scene.gltf(filepath=target, export_format='GLB', export_animation_mode='ACTIONS', export_force_sampling=True,
                              export_optimize_animation_size=True, export_skins=True, export_def_bones=False, export_yup=True, export_morph=False,
                              export_materials='NONE', export_frame_range=False)
    print('wrote', target, os.path.getsize(target) // 1024, 'KB', len(made), 'clips')


def previews(arm, acts, folder, tag):
    """Quick grey pictures of a few moments of every clip, from the front left and the side."""
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'; sc.render.resolution_x = 260; sc.render.resolution_y = 340
    sc.display.shading.light = 'STUDIO'; sc.display.shading.show_cavity = True; sc.display.shading.color_type = 'MATERIAL'
    for o in bpy.data.objects:
        if o.name.startswith('Icosphere'): o.hide_render = True
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.1
    os.makedirs(folder, exist_ok=True)
    for a in acts:
        assign(arm, a)
        end = a.frame_range[1]
        for k in range(3):
            sc.frame_set(round(end * (0.12 + 0.3 * k)))
            for v, yaw in (('a', 50), ('b', 95)):
                y = rad(yaw); d = Vector((sin(y), -cos(y), 0.25)).normalized()
                cam.location = Vector((0, -0.15, 0.9)) + d * 5; cam.rotation_euler = d.to_track_quat('Z', 'Y').to_euler()
                sc.render.filepath = os.path.join(folder, f'{tag}_{a.name}_{k}{v}.png'); bpy.ops.render.render(write_still=True)


if __name__ == '__main__':
    args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    only = args[args.index('--only') + 1].split(',') if '--only' in args else None
    preview = args[args.index('--preview') + 1] if '--preview' in args else None
    sex = args[args.index('--sex') + 1] if '--sex' in args else 'male,female'
    for s in sex.split(','):
        build({'male': 'Male_Worker.glb', 'female': 'Female_Worker.glb'}[s], os.path.join(PEOPLE, f'anims_{s}.glb'), only, preview)
