"""Builds the placeable outdoor items in HD as .glb files (own models, CC0 like the game).

    python3 tools/models/blender/outdoor.py game/assets/models/made

Seating (bench, park bench, picnic table, terrace set), bike rack, bike shed, bollard, gatehouse, intercom, the
barrier (post + arm on the game's "Arm" node, hinge at the origin, boom along +x) and the newer pieces of street
furniture: waste bin, planter, flagpole, smoking shelter and a wayfinding sign.

Godot coordinates through g()/gs() as in vehicles.py: +Y up, the front of an item faces +Z, the back -Z, and every
item stands on its footprint centred on the origin (1 cell = 1 m). Wooden parts alternate between a few wood tones so
rows of slats never look like one flat colour; small bolts and seams are kept to a few hundred triangles per item.
"""
import os, sys, math, random
sys.path.insert(0, os.path.dirname(__file__))
import kit
from kit import *
from vehicles import g, gs
from mathutils import Vector as V

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

kit.PALETTE.update({
    'navy': ((0.18, 0.29, 0.42, 1), 0.1, 0.45),
    'wood_teak': ((0.6, 0.38, 0.2, 1), 0.0, 0.65),
    'wood_grey': ((0.52, 0.47, 0.4, 1), 0.0, 0.8),
    'wood_dark': ((0.38, 0.24, 0.14, 1), 0.0, 0.6),
    'corten': ((0.45, 0.22, 0.11, 1), 0.3, 0.75),
    'cast_iron': ((0.12, 0.13, 0.13, 1), 0.6, 0.55),
    'reflective': ((0.92, 0.93, 0.9, 1), 0.3, 0.25),
    'canvas': ((0.92, 0.89, 0.82, 1), 0.0, 0.85),
    'soil': ((0.18, 0.13, 0.09, 1), 0.0, 1.0),
    'leaves': ((0.25, 0.42, 0.18, 1), 0.0, 0.7),
    'flower_a': ((0.92, 0.75, 0.2, 1), 0.0, 0.6),
    'flower_b': ((0.75, 0.3, 0.45, 1), 0.0, 0.6),
    'flag': ((1.0, 0.7, 0.16, 1), 0.0, 0.8),
    'polycarb': ((0.62, 0.72, 0.76, 1), 0.1, 0.15),
    'sedum': ((0.42, 0.5, 0.25, 1), 0.0, 0.95),
    'gravel': ((0.55, 0.53, 0.5, 1), 0.0, 0.95),
    'sign_dark': ((0.11, 0.13, 0.15, 1), 0.2, 0.5),
    'sign_text': ((0.9, 0.92, 0.93, 1), 0.0, 0.5),
    'alu': ((0.75, 0.77, 0.79, 1), 0.8, 0.3),
})

WOODS = ('wood_teak', 'wood', 'wood_teak', 'wood_dark')


def wood(i):
    return WOODS[i % len(WOODS)]


def plank(size, loc, m, rot=(0, 0, 0)):
    """A wooden slat with softly rounded edges."""
    return box(size, loc, m, 0.008, rot, 2)


def bolt(o, p, axis='z', r=0.008):
    """A round bolt head; axis is the Godot direction it faces."""
    rot = {'z': (math.radians(90), 0, 0), 'y': (0, 0, 0), 'x': (0, math.radians(90), 0)}[axis]
    o.append(cyl(r, 0.006, p, 'steel', 8, rot, 0))


def profile_slats(o, x0, x1, pts, step, w, t, mats):
    """Slats along a side profile (a list of (y, z) points in Godot), each turned along the local slope, from x0 to x1."""
    # resample the profile by arc length
    seg = []
    for (y0, z0), (y1, z1) in zip(pts, pts[1:]):
        seg.append(((y0, z0), (y1, z1), math.hypot(y1 - y0, z1 - z0)))
    total = sum(s[2] for s in seg)
    n = max(2, int(total / step))
    for i in range(n):
        d = (i + 0.5) * total / n
        for (a, b, L) in seg:
            if d <= L:
                f = d / L
                y = a[0] + (b[0] - a[0]) * f; z = a[1] + (b[1] - a[1]) * f
                ang = math.atan2(b[0] - a[0], a[1] - b[1])   # slope of the profile in the y/z plane
                o.append(plank(gs(x1 - x0, t, w), g((x0 + x1) / 2, y, z), mats[i % len(mats)], (ang, 0, 0)))
                break
            d -= L


# ---------------------------------------------------------------- seating

def bench():
    """2 m contoured street bench: two cast-aluminium side frames on anchor plates, hardwood slats following one curve
    from the seat front up the back, a centre support and armrests with rounded ends."""
    reset(); o = []
    prof = [(0.44, 0.24), (0.43, 0.05), (0.42, -0.14), (0.47, -0.22), (0.62, -0.27), (0.84, -0.31)]
    for x in (-0.86, 0.0, 0.86):
        side = x != 0
        frame = [g(x, 0.0, 0.2), g(x, 0.38, 0.2), g(x, 0.4, -0.12), g(x, 0.44, -0.2), g(x, 0.6, -0.25), g(x, 0.82, -0.29)]
        o.append(tube_path(smooth(frame, 3), 0.024 if side else 0.018, 'alu', 8))
        o.append(tube_path(smooth([g(x, 0.0, -0.22), g(x, 0.2, -0.2), g(x, 0.38, -0.12)], 3), 0.022 if side else 0.016, 'alu', 8))
        for z in (0.2, -0.22):
            o.append(box(gs(0.1, 0.012, 0.12), g(x, 0.006, z), 'dark_steel', 0.003))
            for dx in (-0.03, 0.03):
                bolt(o, g(x + dx, 0.015, z), 'y', 0.007)
        if side:   # armrest: post and rounded top
            o.append(cyl(0.018, 0.22, g(x, 0.53, 0.12), 'alu', 10))
            o.append(box(gs(0.06, 0.035, 0.36), g(x, 0.65, 0.02), 'wood_dark', 0.015, segs=3))
    profile_slats(o, -0.95, 0.95, prof, 0.066, 0.056, 0.03, WOODS)
    save(P('bench'), o)


def park_bench():
    """2 m classic park bench: cast-iron scroll sides with feet, armrests that curl at the front, seven seat and back
    slats with bolts, a brass plaque on the backrest."""
    reset(); o = []
    for x in (-0.88, 0.88):
        o.append(tube_path(smooth([g(x, 0.0, 0.24), g(x, 0.2, 0.22), g(x, 0.42, 0.2), g(x, 0.44, -0.1), g(x, 0.43, -0.2)], 3), 0.028, 'cast_iron', 8))
        o.append(tube_path(smooth([g(x, 0.0, -0.28), g(x, 0.22, -0.24), g(x, 0.43, -0.2), g(x, 0.66, -0.27), g(x, 0.9, -0.34), g(x, 0.95, -0.3)], 3), 0.028, 'cast_iron', 8))
        # armrest curling down into a scroll at the front
        scroll = [g(x, 0.66, -0.22), g(x, 0.68, 0.0), g(x, 0.66, 0.18), g(x, 0.6, 0.24), g(x, 0.54, 0.2), g(x, 0.56, 0.14), g(x, 0.6, 0.16)]
        o.append(tube_path(smooth(scroll, 3), 0.022, 'cast_iron', 8))
        o.append(tube_path(smooth([g(x, 0.43, 0.18), g(x, 0.5, 0.2), g(x, 0.56, 0.18)], 2), 0.018, 'cast_iron', 8))
        o.append(box(gs(0.07, 0.03, 0.34), g(x, 0.695, -0.01), 'wood_dark', 0.012, segs=3))
        for z in (0.24, -0.28):   # feet
            o.append(box(gs(0.08, 0.02, 0.1), g(x, 0.01, z), 'cast_iron', 0.006))
        o.append(tube_path([g(x, 0.12, 0.23), g(x, 0.12, -0.26)], 0.012, 'cast_iron', 6))
    o.append(tube_path([g(-0.88, 0.12, 0.0), g(0.88, 0.12, 0.0)], 0.014, 'cast_iron', 6))   # stretcher
    for k in range(5):
        z = 0.17 - k * 0.083
        o.append(plank(gs(1.94, 0.034, 0.068), g(0, 0.455 - k * 0.004, z), wood(k)))
        for x in (-0.88, 0.88):
            bolt(o, g(x, 0.474 - k * 0.004, z), 'y', 0.007)
    for k in range(3):
        y = 0.58 + k * 0.12
        z = -0.255 - k * 0.03
        o.append(plank(gs(1.94, 0.095, 0.03), g(0, y, z), wood(k + 1), (math.radians(-14), 0, 0)))
    o.append(box(gs(0.22, 0.05, 0.006), g(0, 0.7, -0.252), 'accent_power', 0.002, (math.radians(-14), 0, 0)))
    save(P('park_bench'), o)


def picnic_table():
    """2 x 2 m picnic table: thick planks with gaps, splayed legs bolted to the seat bearers, a diagonal brace each side."""
    reset(); o = []
    for k in range(5):
        o.append(plank(gs(1.86, 0.045, 0.145), g(0, 0.745, -0.31 + k * 0.155), wood(k)))
    for x in (-0.72, 0.72):
        for z in (-1, 1):
            o.append(plank(gs(0.08, 0.84, 0.08), g(x, 0.35, z * 0.37), 'wood_dark', (math.radians(z * 33), 0, 0)))
            for y in (0.42, 0.68):
                bolt(o, g(x + 0.045, y, z * (0.36 if y < 0.5 else 0.12)), 'x')
        o.append(plank(gs(0.075, 0.08, 1.62), g(x, 0.38, 0), 'wood_dark'))                                  # seat bearer
        o.append(plank(gs(0.065, 0.06, 0.74), g(x, 0.695, 0), 'wood_dark'))                                 # top cleat
    o.append(plank(gs(1.3, 0.06, 0.06), g(0, 0.55, 0), 'wood_dark', (0, 0, 0)))
    for x in (-1, 1):
        o.append(plank(gs(0.06, 0.05, 0.58), g(x * 0.42, 0.55, 0), 'wood_dark', (math.radians(90), 0, math.radians(x * 30))))
    for z in (-0.7, 0.7):
        for k in range(2):
            o.append(plank(gs(1.86, 0.045, 0.13), g(0, 0.44, z - 0.07 + k * 0.14), wood(k + 2)))
    save(P('picnic_table'), o)


def bistro_chair(o, cx, cz, face):
    """A slatted bistro chair at (cx, cz) whose front looks along angle 'face' (radians, 0 = +z)."""
    c, s = math.cos(face), math.sin(face)

    def p(x, y, z):   # local chair space -> Godot -> Blender
        return g(cx + x * c + z * s, y, cz - x * s + z * c)

    for x in (-0.19, 0.19):
        o.append(tube_path(smooth([p(x, 0.0, 0.2), p(x, 0.44, 0.19), p(x, 0.45, -0.16), p(x, 0.82, -0.22)], 3), 0.012, 'dark_steel', 6))
        o.append(tube_path([p(x, 0.0, -0.2), p(x, 0.44, -0.15)], 0.012, 'dark_steel', 6))
    o.append(tube_path([p(-0.19, 0.12, 0.2), p(0.19, 0.12, 0.2)], 0.008, 'dark_steel', 6))
    for k in range(5):
        z = 0.15 - k * 0.075
        sl = box(gs(0.4, 0.02, 0.06), p(0, 0.455, z), wood(k), 0.006)
        sl.rotation_euler = (0, 0, face); o.append(sl)
    for k in range(2):
        b = box(gs(0.4, 0.07, 0.018), p(0, 0.66 + k * 0.1, -0.19 - k * 0.012), wood(k + 1), 0.006)
        b.rotation_euler = (math.radians(-10) * 0, 0, face); o.append(b)


def terrace_set():
    """Round bistro table with four slatted chairs under a canvas parasol with eight ribs, 2 x 2 m."""
    reset(); o = []
    o.append(cyl(0.38, 0.028, g(0, 0.735, 0), 'wood_teak', 32, bevel=0.01))
    o.append(torus(0.38, 0.012, g(0, 0.72, 0), 'dark_steel', major=32, minor=6))
    o.append(cyl(0.028, 0.7, g(0, 0.37, 0), 'dark_steel', 12))
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4
        o.append(tube_path(smooth([g(0, 0.12, 0), g(math.cos(a) * 0.2, 0.05, math.sin(a) * 0.2), g(math.cos(a) * 0.3, 0.0, math.sin(a) * 0.3)], 2), 0.012, 'dark_steel', 6))
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        cx, cz = math.cos(a) * 0.68, math.sin(a) * 0.68
        bistro_chair(o, cx, cz, math.atan2(-cx, -cz))
    # parasol: pole through the table, crank, eight ribs and canvas panels that sag a little between them
    o.append(cyl(0.022, 2.4, g(0, 1.2, 0), 'paint_light', 10))
    o.append(cyl(0.035, 0.08, g(0, 1.3, 0), 'dark_steel', 10))
    o.append(box(gs(0.012, 0.012, 0.1), g(0.04, 1.3, 0.04), 'dark_steel', 0))
    top, R, drop = 2.45, 1.25, 0.42
    bm = bmesh.new()
    apex = bm.verts.new(g(0, top + 0.02, 0))
    N, S = 8, 6
    rings = []
    for i in range(N * S):
        a = 2 * math.pi * i / (N * S)
        f = (i % S) / S
        sag = math.sin(f * math.pi) * 0.06
        rr = R * (1 - sag * 0.4)
        rings.append(bm.verts.new(g(math.cos(a) * rr, top - drop - sag, math.sin(a) * rr)))
    for i in range(N * S):
        bm.faces.new((apex, rings[(i + 1) % (N * S)], rings[i]))
    from common import obj_from_bmesh
    canvas = obj_from_bmesh(bm, 'canvas', None)
    sol = canvas.modifiers.new('s', 'SOLIDIFY'); sol.thickness = 0.01
    apply_all(canvas); canvas.data.materials.append(mat('canvas')); shade_smooth(canvas, 50)
    o.append(canvas)
    for i in range(N):   # valance flaps and ribs
        a = 2 * math.pi * i / N
        a2 = 2 * math.pi * (i + 1) / N
        m = (a + a2) / 2
        o.append(box(gs(2 * R * math.sin(math.pi / N) * 0.98, 0.1, 0.008), g(math.cos(m) * R * 0.93, top - drop - 0.05, math.sin(m) * R * 0.93),
                     'accent_power' if i % 2 == 0 else 'canvas', 0, (0, 0, -m + math.pi / 2)))
        o.append(tube_path([g(0, top - 0.02, 0), g(math.cos(a) * R * 0.98, top - drop - 0.01, math.sin(a) * R * 0.98)], 0.007, 'paint_light', 5))
        o.append(tube_path([g(0, 1.85, 0), g(math.cos(a) * 0.55, top - 0.2, math.sin(a) * 0.55)], 0.005, 'paint_light', 4))
    o.append(cyl(0.04, 0.1, g(0, top + 0.06, 0), 'paint_light', 10))
    save(P('terrace_set'), o)


# ---------------------------------------------------------------- bikes

def bike_rack():
    """Five galvanised 'Sheffield' hoops with base flanges on a steel rail, reflective bands, a small bike sign."""
    reset(); o = []
    o.append(box(gs(1.94, 0.025, 0.12), g(0, 0.013, 0), 'dark_steel', 0.006))
    for k in range(5):
        x = -0.8 + k * 0.4
        pts = [g(x, 0.02, -0.36), g(x, 0.62, -0.36)] + [g(x, 0.62 + 0.2 * math.sin(t), -0.36 * math.cos(t)) for t in [i * math.pi / 10 for i in range(1, 10)]] + [g(x, 0.62, 0.36), g(x, 0.02, 0.36)]
        o.append(tube_path(smooth(pts, 2), 0.024, 'galvanised', 10))
        for z in (-0.36, 0.36):
            o.append(cyl(0.05, 0.012, g(x, 0.006, z), 'galvanised', 12, bevel=0.002))
            for a in range(3):
                t = a * 2 * math.pi / 3
                bolt(o, g(x + math.cos(t) * 0.035, 0.014, z + math.sin(t) * 0.035), 'y', 0.006)
        o.append(tube_path([g(x, 0.25, 0.36), g(x, 0.25, -0.36)], 0.012, 'galvanised', 6))   # low bar for small wheels
        for z in (-0.36, 0.36):
            o.append(cyl(0.0255, 0.05, g(x, 0.75, z), 'reflective', 10, bevel=0))
    o.append(tube_path([g(-0.95, 0.02, 0.0), g(-0.95, 0.9, 0.0)], 0.02, 'galvanised', 8))
    o.append(box(gs(0.012, 0.22, 0.22), g(-0.95, 1.0, 0.0), 'sign_blue', 0.004))
    o.append(box(gs(0.014, 0.16, 0.12), g(-0.95, 1.0, 0.0), 'sign_text', 0.0))
    save(P('bike_rack'), o)


def bike_shed():
    """A 4 x 2 m bike shed open to the front (+z): steel portal frames, a sedum roof with an aluminium edge and a gutter
    with a downpipe, framed glass sides, a slatted back wall, wheel stands, two e-bike chargers and LED lights under the roof."""
    reset(); o = []
    tilt = math.atan2(0.3, 2.0)
    for x in (-1.95, -0.65, 0.65, 1.95):
        o.append(box(gs(0.08, 2.35, 0.08), g(x, 1.175, 0.95), 'dark_steel', 0.01))
        o.append(box(gs(0.08, 2.05, 0.08), g(x, 1.025, -0.95), 'dark_steel', 0.01))
        o.append(box(gs(0.08, 0.14, 2.06), g(x, 2.14, 0), 'dark_steel', 0.01, rot=(tilt, 0, 0)))   # rafter
        for z in (0.95, -0.95):
            o.append(box(gs(0.16, 0.015, 0.16), g(x, 0.008, z), 'dark_steel', 0.004))
    for x in (-1.95, 1.95):   # framed glass sides
        o.append(box(gs(0.02, 1.7, 1.8), g(x, 1.05, 0), 'polycarb', 0.005))
        for y in (0.2, 1.9):
            o.append(box(gs(0.05, 0.05, 1.85), g(x, y, 0), 'dark_steel', 0.006))
        o.append(box(gs(0.04, 1.7, 0.04), g(x, 1.05, 0), 'dark_steel', 0.006))
    o.append(box(gs(4.2, 0.1, 2.2), g(0, 2.27, 0), 'dark_steel', 0.02, rot=(tilt, 0, 0)))
    o.append(box(gs(4.0, 0.07, 2.0), g(0, 2.35, 0), 'sedum', 0.03, rot=(tilt, 0, 0)))
    o.append(box(gs(4.24, 0.2, 0.03), g(0, 2.43, 1.09), 'alu', 0.005))                     # edge trim front
    o.append(box(gs(4.24, 0.2, 0.03), g(0, 2.13, -1.09), 'alu', 0.005))
    gutter = cyl(0.06, 4.2, g(0, 2.06, -1.16), 'alu', 12, (0, math.radians(90), 0), 0)
    o.append(gutter)
    o.append(cyl(0.035, 2.0, g(1.98, 1.05, -1.16), 'alu', 10))                                     # downpipe
    for i in range(20):  # slatted back wall
        o.append(box(gs(3.82, 0.07, 0.03), g(0, 0.12 + i * 0.095, -0.97), wood(i), 0.005))
    for k in range(10):  # wheel stands, one per bike
        x = -1.71 + k * 0.38
        o.append(tube_path(smooth([g(x, 0.0, -0.75), g(x, 0.45, -0.6), g(x, 0.45, -0.3), g(x, 0.0, -0.2)], 2), 0.012, 'galvanised'))
    for x in (-0.9, 0.9):  # e-bike charging boxes with a green light
        o.append(box(gs(0.3, 0.4, 0.1), g(x, 1.15, -0.9), 'paint_white', 0.02))
        o.append(box(gs(0.2, 0.03, 0.01), g(x, 1.27, -0.845), 'glow_ok', 0.003))
        o.append(box(gs(0.08, 0.08, 0.01), g(x, 1.08, -0.845), 'paint_dark', 0.003))
        o.append(tube_path(smooth([g(x, 1.0, -0.85), g(x + 0.05, 0.6, -0.8), g(x + 0.1, 0.5, -0.7)], 3), 0.008, 'cable_dark'))
    for x in (-1.3, 0.0, 1.3):   # LED battens under the roof
        o.append(box(gs(0.6, 0.03, 0.08), g(x, 2.12, 0.0), 'lamp', 0.005, rot=(tilt, 0, 0)))
    o.append(box(gs(0.5, 0.18, 0.02), g(0, 1.85, -0.94), 'glow_ok', 0.003))  # e-bike sign
    save(P('bike_shed'), o)


# ---------------------------------------------------------------- security

def bollard():
    """Anti-ram bollard: steel post with a domed cap, two reflective bands, a base collar with bolts."""
    reset(); o = []
    o.append(cyl(0.14, 0.02, g(0, 0.01, 0), 'dark_steel', 24, bevel=0.004))
    for a in range(6):
        t = a * math.pi / 3
        bolt(o, g(math.cos(t) * 0.115, 0.022, math.sin(t) * 0.115), 'y', 0.009)
    o.append(cyl(0.11, 0.06, g(0, 0.05, 0), 'dark_steel', 24, bevel=0.01))
    o.append(cyl(0.1, 0.84, g(0, 0.48, 0), 'dark_steel', 24, bevel=0.004))
    for y in (0.68, 0.78):
        o.append(cyl(0.102, 0.05, g(0, y, 0), 'reflective', 24, bevel=0))
    bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=8, radius=0.1, location=g(0, 0.9, 0))
    dome = bpy.context.view_layer.objects.active
    dome.scale = (1, 1, 0.55); bpy.ops.object.transform_apply(scale=True)
    dome.data.materials.append(mat('dark_steel')); shade_smooth(dome)
    o.append(dome)
    save(P('bollard'), o)


def guard_booth():
    """2 x 2 m gatehouse: concrete plinth with a step, insulated panels with seams, framed glazing with a sliding
    service hatch, a flat roof with a fascia and an amber band, a split AC unit on the side wall, a downlight, a door
    with a handle, and a desk with a monitor and chair inside."""
    reset(); o = []
    o.append(box(gs(2.0, 0.2, 2.0), g(0, 0.1, 0), 'concrete', 0.03))
    o.append(box(gs(0.7, 0.1, 0.3), g(1.15, 0.05, -0.3), 'concrete', 0.02))   # step at the door
    o.append(box(gs(1.8, 0.9, 1.8), g(0, 0.65, 0), 'paint_white', 0.03))                       # lower panels
    for x in (-0.45, 0.0, 0.45):                                                                 # panel seams
        for z in (0.905, -0.905):
            o.append(box(gs(0.012, 0.86, 0.006), g(x, 0.65, z), 'paint_grey', 0))
    o.append(box(gs(1.84, 0.05, 1.84), g(0, 1.125, 0), 'alu', 0.01))                            # sill
    o.append(box(gs(1.72, 1.0, 1.72), g(0, 1.64, 0), 'glass', 0.01))                            # glazing
    for x, z in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
        o.append(box(gs(0.09, 1.06, 0.09), g(x * 0.87, 1.64, z * 0.87), 'paint_dark', 0.01))     # corner posts
    for x in (-0.3, 0.3):
        for z in (0.885, -0.885):
            o.append(box(gs(0.035, 1.0, 0.035), g(x, 1.64, z), 'paint_dark', 0))                # mullions
    for z in (-0.3, 0.3):
        o.append(box(gs(0.035, 1.0, 0.035), g(-0.885, 1.64, z), 'paint_dark', 0))
    o.append(box(gs(0.56, 0.4, 0.02), g(0.0, 1.4, 0.9), 'alu', 0.004))                          # service hatch frame
    o.append(box(gs(0.5, 0.34, 0.012), g(0.08, 1.4, 0.91), 'glass', 0.002))
    o.append(box(gs(0.9, 0.04, 0.32), g(0, 1.14, 1.02), 'alu', 0.01))                            # counter at the window
    o.append(box(gs(1.82, 0.2, 1.82), g(0, 2.24, 0), 'paint_white', 0.03))
    o.append(box(gs(2.3, 0.16, 2.3), g(0, 2.42, 0), 'paint_dark', 0.03))                         # roof slab
    o.append(box(gs(2.34, 0.06, 2.34), g(0, 2.32, 0), 'accent_power', 0.01))                     # fascia band
    o.append(box(gs(2.1, 0.03, 2.1), g(0, 2.51, 0), 'gravel', 0.01))                             # roof finish
    o.append(box(gs(0.08, 0.02, 0.08), g(0, 2.33, 1.0), 'lamp', 0.005))                          # downlight over the hatch
    o.append(box(gs(0.6, 0.12, 0.04), g(0, 2.24, 0.92), 'sign_dark', 0.01))                      # "SECURITY" sign
    o.append(box(gs(0.5, 0.05, 0.01), g(0, 2.24, 0.945), 'sign_text', 0))
    # door on the +x side with a handle and a little window
    o.append(box(gs(0.04, 1.95, 0.78), g(0.905, 1.08, -0.3), 'paint_grey', 0.01))
    o.append(box(gs(0.02, 0.5, 0.4), g(0.93, 1.55, -0.3), 'glass', 0.004))
    o.append(box(gs(0.06, 0.03, 0.14), g(0.95, 1.05, -0.02), 'steel', 0.006))
    # split AC unit on the back wall with its fan grille, pipes into the wall
    o.append(box(gs(0.7, 0.5, 0.26), g(-0.3, 0.55, -1.05), 'paint_white', 0.02))
    o.append(cyl(0.18, 0.02, g(-0.4, 0.55, -1.18), 'dark_steel', 20, (math.radians(90), 0, 0), 0))
    for r in (0.06, 0.12, 0.17):
        o.append(torus(r, 0.005, g(-0.4, 0.55, -1.185), 'dark_steel', (math.radians(90), 0, 0), 20, 4))
    o.append(tube_path([g(0.0, 0.7, -1.05), g(0.1, 0.7, -0.95), g(0.1, 1.0, -0.92)], 0.015, 'insulation' if 'insulation' in kit.PALETTE else 'paint_white', 6))
    # inside: desk, monitor, chair
    o.append(box(gs(1.5, 0.04, 0.5), g(0, 0.95, 0.6), 'wood_teak', 0.008))
    o.append(box(gs(0.45, 0.28, 0.03), g(-0.3, 1.18, 0.6), 'paint_dark', 0.004))
    o.append(box(gs(0.42, 0.25, 0.01), g(-0.3, 1.18, 0.62), 'screen', 0))
    o.append(cyl(0.2, 0.06, g(0.2, 0.62, 0.15), 'paint_dark', 16))
    o.append(box(gs(0.4, 0.45, 0.06), g(0.2, 0.9, -0.05), 'paint_dark', 0.02))
    save(P('guard_booth'), o)


def intercom():
    """Drive-up intercom column: base plate with bolts, a bent post at car-window height, a housing with camera lens,
    speaker grille, call button, display, a rain hood, and a yellow guard bollard in front."""
    reset(); o = []
    o.append(box(gs(0.32, 0.02, 0.32), g(0, 0.01, 0), 'dark_steel', 0.004))
    for x in (-0.12, 0.12):
        for z in (-0.12, 0.12):
            bolt(o, g(x, 0.022, z), 'y', 0.01)
    o.append(tube_path(smooth([g(0, 0.0, -0.04), g(0, 0.9, -0.04), g(0, 1.05, 0.02), g(0, 1.12, 0.04)], 3), 0.045, 'dark_steel', 12))
    o.append(box(gs(0.3, 0.46, 0.16), g(0, 1.3, 0.06), 'paint_grey', 0.03, segs=3))
    o.append(box(gs(0.26, 0.42, 0.01), g(0, 1.3, 0.145), 'paint_dark', 0.004))                 # face plate
    o.append(box(gs(0.16, 0.1, 0.008), g(0, 1.42, 0.152), 'screen', 0.002))
    o.append(cyl(0.022, 0.02, g(0, 1.5, 0.152), 'glass', 16, (math.radians(90), 0, 0), 0))     # camera lens
    o.append(cyl(0.012, 0.022, g(0, 1.5, 0.155), 'screen', 12, (math.radians(90), 0, 0), 0))
    for k in range(5):
        o.append(box(gs(0.12, 0.008, 0.004), g(0, 1.27 + k * 0.018, 0.153), 'dark_steel', 0))     # speaker slots
    o.append(cyl(0.03, 0.015, g(0, 1.17, 0.153), 'steel', 16, (math.radians(90), 0, 0), 0.003))
    o.append(torus(0.03, 0.004, g(0, 1.17, 0.157), 'glow_ok', (math.radians(90), 0, 0), 16, 4))
    o.append(box(gs(0.36, 0.03, 0.26), g(0, 1.55, 0.08), 'dark_steel', 0.008, (math.radians(-8), 0, 0)))  # rain hood
    o.append(cyl(0.07, 0.75, g(0, 0.375, 0.45), 'hazard', 16))                                  # guard bollard
    o.append(cyl(0.072, 0.05, g(0, 0.58, 0.45), 'paint_dark', 16, bevel=0))
    o.append(cyl(0.07, 0.03, g(0, 0.765, 0.45), 'hazard', 16, r2=0.05))
    save(P('intercom'), o)


def barrier_post():
    """Barrier cabinet at x = -1.3 (hinge 0.9 m up on the game's Arm node): steel housing with a door seam, louvres,
    cap and a red/green signal; a fork rest post at the far end."""
    reset(); o = []
    cx = -1.3
    o.append(box(gs(0.56, 0.08, 0.5), g(cx, 0.04, 0), 'concrete', 0.015))
    o.append(box(gs(0.36, 0.82, 0.34), g(cx, 0.49, 0), 'paint_white', 0.03, segs=3))
    o.append(box(gs(0.3, 0.7, 0.006), g(cx, 0.48, 0.171), 'paint_light', 0.002))                   # door
    o.append(box(gs(0.03, 0.04, 0.012), g(cx + 0.11, 0.62, 0.178), 'dark_steel', 0.002))           # lock
    o += [p for p in louvres(0.2, 0.14, g(cx, 0.22, -0.172), '+Y', 4)]
    o.append(box(gs(0.4, 0.06, 0.38), g(cx, 0.93, 0), 'red_paint', 0.02, segs=3))                  # cap
    o.append(box(gs(0.34, 0.03, 0.32), g(cx, 0.975, 0), 'paint_dark', 0.01))
    for i, m in enumerate(('glow_alert', 'glow_ok')):                                                # signal on the front
        o.append(box(gs(0.09, 0.09, 0.03), g(cx - 0.08 + i * 0.16, 0.74, 0.18), 'paint_dark', 0.01))
        o.append(cyl(0.03, 0.012, g(cx - 0.08 + i * 0.16, 0.74, 0.198), m, 12, (math.radians(90), 0, 0), 0))
    o.append(box(gs(0.2, 0.06, 0.012), g(cx, 0.82, 0.172), 'hazard', 0.002))
    # rest post with a fork and a rubber pad
    o.append(box(gs(0.2, 0.02, 0.2), g(1.45, 0.01, 0), 'dark_steel', 0.004))
    o.append(cyl(0.035, 0.78, g(1.45, 0.4, 0), 'paint_white', 12))
    for y in (0.5, 0.62):
        o.append(cyl(0.036, 0.05, g(1.45, y, 0), 'red_paint', 12, bevel=0))
    for z in (-0.06, 0.06):
        o.append(box(gs(0.05, 0.16, 0.02), g(1.45, 0.86, z), 'dark_steel', 0.005))
    o.append(box(gs(0.06, 0.02, 0.1), g(1.45, 0.79, 0), 'rubber', 0.005))
    save(P('barrier_post'), o)


def barrier_arm():
    """The boom, hinged at the origin and running 2.8 m along +x: round aluminium tube with red reflective bands, a
    rubber skirt underneath, an end cap, the hinge hub and a counterweight behind it."""
    reset(); o = []
    o.append(cyl(0.085, 0.36, g(0, 0, 0), 'paint_dark', 20, (math.radians(90), 0, 0), 0.01))
    o.append(cyl(0.05, 0.38, g(0, 0, 0), 'steel', 16, (math.radians(90), 0, 0), 0.005))
    o.append(box(gs(0.24, 0.16, 0.12), g(0.1, 0, 0), 'paint_dark', 0.02))                          # clamp
    o.append(cyl(0.045, 2.75, g(1.5, 0, 0), 'paint_white', 16, (0, math.radians(90), 0), 0))
    for i in range(6):
        o.append(cyl(0.0465, 0.22, g(0.55 + i * 0.42, 0, 0), 'red_paint', 16, (0, math.radians(90), 0), 0))
    o.append(box(gs(2.6, 0.08, 0.02), g(1.55, -0.08, 0), 'rubber', 0.006))                          # skirt
    o.append(cyl(0.05, 0.04, g(2.88, 0, 0), 'paint_dark', 16, (0, math.radians(90), 0), 0.008))     # end cap
    o.append(box(gs(0.18, 0.36, 0.1), g(-0.2, 0, 0), 'paint_grey', 0.02))                          # counterweight
    save(P('barrier_arm'), o)


# ---------------------------------------------------------------- new street furniture

def waste_bin():
    """Park waste bin (1 x 1 cell): a round steel bin clad with wooden slats, a domed lid with a side opening and an
    ash plate, on a small concrete pad."""
    reset(); o = []
    o.append(cyl(0.34, 0.06, g(0, 0.03, 0), 'concrete', 24, bevel=0.01))
    o.append(cyl(0.24, 0.84, g(0, 0.48, 0), 'paint_dark', 24, bevel=0.01))
    n = 16
    for k in range(n):
        a = 2 * math.pi * k / n
        s = box(gs(0.075, 0.72, 0.03), g(math.cos(a) * 0.255, 0.48, math.sin(a) * 0.255), wood(k), 0.006)
        s.rotation_euler = (0, 0, a + math.pi / 2); o.append(s)
    for y in (0.17, 0.79):
        o.append(torus(0.272, 0.012, g(0, y, 0), 'dark_steel', major=32, minor=5))
    bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=8, radius=0.27, location=g(0, 0.9, 0))
    lid = bpy.context.view_layer.objects.active
    lid.scale = (1, 1, 0.35); bpy.ops.object.transform_apply(scale=True)
    bm = bmesh.new(); bm.from_mesh(lid.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -0.001], context='VERTS'); bm.to_mesh(lid.data); bm.free()
    lid.data.materials.append(mat('paint_dark')); shade_smooth(lid); o.append(lid)
    o.append(box(gs(0.24, 0.1, 0.05), g(0, 0.93, 0.25), 'soot', 0.01))                              # throw-in opening
    o.append(cyl(0.07, 0.015, g(0, 0.995, 0), 'steel', 16, bevel=0.003))                            # ash plate
    o.append(box(gs(0.1, 0.04, 0.005), g(0, 0.6, 0.272), 'sign_text', 0))
    save(P('waste_bin'), o)


def leaf_blob(o, c, r, m='leaves', seed=0):
    """A lumpy ball of leaves (the game's foliage shader makes it sway)."""
    rnd = random.Random(seed)
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=3, radius=r, location=c)
    ob = bpy.context.view_layer.objects.active
    for v in ob.data.vertices:
        v.co *= 0.82 + rnd.random() * 0.36
    ob.scale = (1, 1, 0.8); bpy.ops.object.transform_apply(scale=True)
    ob.data.materials.append(mat(m)); shade_smooth(ob, 80)
    o.append(ob)


def planter():
    """2 x 1 m Corten steel planter with a rolled rim, soil, a low clipped hedge, grasses and yellow and pink flowers."""
    reset(); o = []
    W, D, H = 1.9, 0.85, 0.55
    for sx, sz, w, d in ((0, D / 2, W, 0.02), (0, -D / 2, W, 0.02), (W / 2, 0, 0.02, D), (-W / 2, 0, 0.02, D)):
        o.append(box(gs(w, H, d), g(sx, H / 2, sz), 'corten', 0.004))
    for sx, sz, w, d in ((0, D / 2, W + 0.04, 0.05), (0, -D / 2, W + 0.04, 0.05), (W / 2, 0, 0.05, D + 0.04), (-W / 2, 0, 0.05, D + 0.04)):
        o.append(box(gs(w, 0.02, d), g(sx, H + 0.005, sz), 'corten', 0.006))
    o.append(box(gs(W - 0.04, 0.03, D - 0.04), g(0, H - 0.06, 0), 'soil', 0.0))
    rnd = random.Random(4)
    for k in range(5):
        leaf_blob(o, g(-0.72 + k * 0.36, H + 0.12, -0.12), 0.2 + rnd.random() * 0.04, 'leaves', k)
    for k in range(9):   # grass tufts and flowers along the front
        x = -0.8 + k * 0.2
        for j in range(4):
            a = j * math.pi / 2 + rnd.random()
            o.append(tube_path([g(x, H - 0.05, 0.2), g(x + math.cos(a) * 0.08, H + 0.22, 0.2 + math.sin(a) * 0.06)], 0.006, 'leaves', 4))
        if k % 2 == 0:
            o.append(cyl(0.04, 0.03, g(x + 0.05, H + 0.2, 0.24), 'flower_a' if k % 4 == 0 else 'flower_b', 8, bevel=0.01))
    save(P('planter'), o)


def flagpole():
    """8 m flagpole: base with a cover, tapered aluminium pole, gold ball, halyard cleat, and a banner flag in the
    brand amber with a white stripe, caught in a light breeze."""
    reset(); o = []
    o.append(cyl(0.3, 0.12, g(0, 0.06, 0), 'concrete', 24, bevel=0.02))
    o.append(cyl(0.13, 0.25, g(0, 0.24, 0), 'alu', 20, r2=0.08))
    o.append(cyl(0.065, 7.8, g(0, 4.0, 0), 'alu', 16, r2=0.035))
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=8, radius=0.07, location=g(0, 7.95, 0))
    ball = bpy.context.view_layer.objects.active; ball.data.materials.append(mat('accent_power')); shade_smooth(ball); o.append(ball)
    o.append(box(gs(0.03, 0.12, 0.02), g(0.07, 1.3, 0), 'steel', 0.004))                             # cleat
    o.append(tube_path([g(0.04, 1.32, 0), g(0.045, 7.85, 0)], 0.003, 'paint_white', 4))           # halyard
    # flag 1.5 x 1 m: a grid bent by a gentle wave along its length
    bm = bmesh.new()
    nx, ny = 12, 5
    L, Hf, top = 1.2, 0.8, 7.75
    grid = [[bm.verts.new(g(0.05 + L * i / nx, top - Hf * j / ny, 0.12 * math.sin(i / nx * math.pi * 1.6) * (i / nx) - 0.02 * j / ny))
             for j in range(ny + 1)] for i in range(nx + 1)]
    for i in range(nx):
        for j in range(ny):
            bm.faces.new((grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]))
    from common import obj_from_bmesh
    flag = obj_from_bmesh(bm, 'flag', None)
    sol = flag.modifiers.new('s', 'SOLIDIFY'); sol.thickness = 0.008
    apply_all(flag); flag.data.materials.append(mat('flag')); shade_smooth(flag, 60); o.append(flag)
    stripe = []
    for i in range(nx):
        x0 = 0.05 + L * i / nx; x1 = 0.05 + L * (i + 1) / nx
        z0 = 0.12 * math.sin(i / nx * math.pi * 1.6) * (i / nx); z1 = 0.12 * math.sin((i + 1) / nx * math.pi * 1.6) * ((i + 1) / nx)
        s = box(gs(x1 - x0 + 0.002, 0.12, 0.012), g((x0 + x1) / 2, top - 0.5, (z0 + z1) / 2 - 0.012), 'paint_white', 0,
                (0, 0, -math.atan2(z1 - z0, x1 - x0)))
        o.append(s)
    save(P('flagpole'), o)


def smoking_shelter():
    """2 x 2 m smoking shelter: steel frame, a curved polycarbonate roof, glass on three sides, a lean bench, a
    standing ash bin and a small sign."""
    reset(); o = []
    for x in (-0.95, 0.95):
        for z in (-0.9, 0.9):
            o.append(box(gs(0.07, 2.3, 0.07), g(x, 1.15, z), 'dark_steel', 0.01))
            o.append(box(gs(0.14, 0.012, 0.14), g(x, 0.006, z), 'dark_steel', 0.003))
    # curved roof: an arc from front to back along z
    bm = bmesh.new()
    n, R = 10, 2.2
    span = math.asin(1.05 / R)
    rows = []
    for i in range(n + 1):
        a = -span + 2 * span * i / n
        z = R * math.sin(a); y = 2.3 + R * math.cos(a) - R * math.cos(span)
        rows.append((bm.verts.new(g(-1.05, y, z)), bm.verts.new(g(1.05, y, z))))
    for (a0, a1), (b0, b1) in zip(rows, rows[1:]):
        bm.faces.new((a0, a1, b1, b0))
    from common import obj_from_bmesh
    roof = obj_from_bmesh(bm, 'roof', None)
    sol = roof.modifiers.new('s', 'SOLIDIFY'); sol.thickness = 0.015
    apply_all(roof); roof.data.materials.append(mat('polycarb')); shade_smooth(roof, 40); o.append(roof)
    for x in (-1.0, 1.0):   # roof arch beams
        pts = [g(x, 2.3 + R * math.cos(-span + 2 * span * i / 8) - R * math.cos(span) - 0.03, R * math.sin(-span + 2 * span * i / 8)) for i in range(9)]
        o.append(tube_path(pts, 0.03, 'dark_steel', 6))
    o.append(box(gs(2.0, 1.9, 0.015), g(0, 1.15, -0.9), 'glass', 0.003))                      # back glass
    for x in (-0.95, 0.95):
        o.append(box(gs(0.015, 1.9, 1.75), g(x, 1.15, 0), 'glass', 0.003))                  # side glass
        o.append(box(gs(0.05, 0.05, 1.8), g(x, 0.2, 0), 'dark_steel', 0.006))
    o.append(box(gs(1.8, 0.05, 0.05), g(0, 0.2, -0.9), 'dark_steel', 0.006))
    o.append(box(gs(1.6, 0.04, 0.22), g(0, 0.72, -0.76), 'wood_teak', 0.008, (math.radians(-12), 0, 0)))   # lean bench
    for x in (-0.6, 0.6):
        o.append(box(gs(0.04, 0.05, 0.2), g(x, 0.68, -0.82), 'dark_steel', 0.005))
    o.append(cyl(0.12, 0.9, g(0.7, 0.45, 0.6), 'steel', 20, bevel=0.01))                         # ash bin
    o.append(cyl(0.125, 0.03, g(0.7, 0.915, 0.6), 'dark_steel', 20, bevel=0.005))
    o.append(box(gs(0.3, 0.2, 0.012), g(0, 1.7, -0.885), 'sign_dark', 0.003))
    o.append(box(gs(0.22, 0.04, 0.004), g(0, 1.72, -0.877), 'accent_power', 0))
    save(P('smoking_shelter'), o)


def site_sign():
    """Wayfinding totem (1 x 1 cell): a dark aluminium monolith on a plinth with an amber top band and four direction
    panels with arrows and text lines, lit by a small LED strip."""
    reset(); o = []
    o.append(box(gs(0.8, 0.12, 0.4), g(0, 0.06, 0), 'concrete', 0.02))
    o.append(box(gs(0.7, 2.1, 0.18), g(0, 1.17, 0), 'sign_dark', 0.02, segs=3))
    o.append(box(gs(0.71, 0.2, 0.19), g(0, 2.1, 0), 'accent_power', 0.015))
    o.append(box(gs(0.4, 0.06, 0.006), g(0, 2.1, 0.096), 'paint_dark', 0))
    for side in (1, -1):
        for k in range(4):
            y = 1.75 - k * 0.32
            z = side * 0.093
            o.append(box(gs(0.56, 0.24, 0.006), g(0, y, z), 'paint_dark', 0.002))
            ax = -0.2 if k % 2 == 0 else 0.2
            o.append(box(gs(0.1, 0.035, 0.008), g(ax, y, z * 1.02), 'sign_text', 0))
            tip = box(gs(0.05, 0.05, 0.008), g(ax + (-0.05 if k % 2 == 0 else 0.05), y, z * 1.02), 'sign_text', 0, (0, math.radians(45), 0))
            o.append(tip)
            for j, w in enumerate((0.28, 0.2)):
                o.append(box(gs(w, 0.025, 0.008), g(0.06 if k % 2 == 0 else -0.06, y + 0.04 - j * 0.07, z * 1.02),
                             ('glow_power', 'glow_cooling', 'glow_fiber', 'sign_text')[k] if j == 0 else 'sign_text', 0))
        o.append(box(gs(0.6, 0.015, 0.01), g(0, 0.2, side * 0.095), 'lamp', 0))
    save(P('site_sign'), o)


if __name__ == '__main__':
    only = set(os.environ.get('ONLY', '').split(',')) - {''}
    for f in (bench, park_bench, picnic_table, terrace_set, bike_rack, bike_shed, bollard, guard_booth, intercom,
              barrier_post, barrier_arm, waste_bin, planter, flagpole, smoking_shelter, site_sign):
        if not only or f.__name__ in only:
            f()
