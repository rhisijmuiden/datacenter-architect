"""Builds the disaster and resilience models (multi-site phase M4) as .glb files (own models, CC0 like the game).

    python3 tools/models/blender/disasters.py game/assets/models/made

Godot coordinates through g()/gs() as in vehicles.py: +Y up, the front faces +Z, every item stands on its footprint
centred on the origin (1 cell = 1 m).

- wadi (6 x 3, placeable): a rain garden: a dished bed of wet soil and gravel edged with boulders, reeds and grasses,
  a concrete inflow pipe with a stone splash apron at one end and a cast-iron overflow grate at the other.
- sandbags (1.6 m run): three courses of filled sandbags, laid in bond, the way a crew stacks them in front of a door.
- flood_pump: a trailer-mounted diesel dewatering pump (2.4 x 1.3): drawbar, wheels, yellow acoustic canopy, control
  panel, a blue suction hose coiled beside it and a fire-hose discharge (the game lays the hose to the door).
- fire_engine: a fire engine (8.6 x 2.5) in red with a white roof, crew cab with windscreen and mirrors, locker body
  with roller shutters, a ladder on the roof, a hose reel at the back, a reflective stripe, blue light bars on the cab
  and the rear (material beacon_blue, which the game strobes) and twin rear wheels.
- gas_bank: a row of six red gas-suppression cylinders on a wall bracket with a manifold, pressure gauges, a release
  head and a white instruction sign, as it stands along the wall of a protected hall.
- vesda: an aspirating smoke detector (VESDA) unit: a white box with a bar display, on the wall by the hall door.
- lightning_rod: an air terminal for the roof edge: a weighted base, a tapered copper rod and its clamp.
- assembly_sign: the green assembly point sign on a post, where people gather in an evacuation.
"""
import os, sys, math, random
sys.path.insert(0, os.path.dirname(__file__))
import kit
from kit import *
from vehicles import g, gs, wheel
from outdoor import leaf_blob
from mathutils import Vector as V
import bpy

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

kit.PALETTE.update({
    'soil_wet': ((0.12, 0.09, 0.065, 1), 0.0, 0.55),
    'gravel': ((0.55, 0.53, 0.5, 1), 0.0, 0.95),
    'boulder': ((0.47, 0.45, 0.42, 1), 0.0, 0.85),
    'leaves': ((0.25, 0.42, 0.18, 1), 0.0, 0.7),
    'reed': ((0.42, 0.5, 0.24, 1), 0.0, 0.7),
    'cast_iron': ((0.12, 0.13, 0.13, 1), 0.6, 0.55),
    'sandbag': ((0.62, 0.55, 0.4, 1), 0.0, 0.95),
    'pump_yellow': ((0.95, 0.68, 0.08, 1), 0.1, 0.45),
    'hose_blue': ((0.1, 0.28, 0.62, 1), 0.0, 0.6),
    'hose_white': ((0.9, 0.88, 0.84, 1), 0.0, 0.7),
    'fire_red': ((0.72, 0.06, 0.05, 1), 0.2, 0.3),
    'shutter': ((0.78, 0.8, 0.82, 1), 0.8, 0.35),
    'chrome': ((0.85, 0.86, 0.88, 1), 1.0, 0.15),
    'reflective': ((0.92, 0.93, 0.9, 1), 0.3, 0.25),
    'reflective_yellow': ((0.95, 0.85, 0.1, 1), 0.3, 0.25),
    'beacon_blue': ((0.15, 0.35, 1.0, 1), 0.0, 0.2),
    'gas_red': ((0.78, 0.1, 0.08, 1), 0.3, 0.3),
    'sign_green': ((0.05, 0.55, 0.3, 1), 0.0, 0.45),
    'sign_text': ((0.95, 0.96, 0.96, 1), 0.0, 0.5),
    'alu': ((0.75, 0.77, 0.79, 1), 0.8, 0.3),
    'trim_black': ((0.05, 0.05, 0.055, 1), 0.2, 0.6),
})


def blob(o, c, r, m, seed, squash=(1, 1, 0.7), sub=2):
    """A lumpy stone or sandbag (Blender space centre c)."""
    rnd = random.Random(seed)
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=sub, radius=r, location=c)
    ob = bpy.context.view_layer.objects.active
    for v in ob.data.vertices:
        v.co *= 0.86 + rnd.random() * 0.26
    ob.scale = squash; bpy.ops.object.transform_apply(scale=True)
    ob.data.materials.append(mat(m)); shade_smooth(ob, 60)
    o.append(ob)
    return ob


# ---------------------------------------------------------------- wadi

def wadi():
    reset(); o = []
    rnd = random.Random('wadi')
    W, D = 5.8, 2.8
    # the bed: a shallow oval dish of wet soil, a gravel strip down the middle where the water runs
    bpy.ops.mesh.primitive_grid_add(x_subdivisions=28, y_subdivisions=14, size=1, location=(0, 0, 0))
    bed = bpy.context.view_layer.objects.active
    bed.scale = (W, D, 1); bpy.ops.object.transform_apply(scale=True)
    for v in bed.data.vertices:
        u = (v.co.x / (W / 2)) ** 2 + (v.co.y / (D / 2)) ** 2
        v.co.z = 0.02 + 0.06 * max(0.0, 1 - u) * -1 + 0.005 * rnd.random()
    bed.data.materials.append(mat('soil_wet')); shade_smooth(bed, 60)
    o.append(bed)
    o.append(box(gs(W - 1.4, 0.02, 0.5), g(0, 0.012, 0), 'gravel', 0.01))
    # boulders round the rim
    n = 22
    for k in range(n):
        a = 2 * math.pi * k / n + rnd.random() * 0.1
        x, z = math.cos(a) * (W / 2 - 0.2), math.sin(a) * (D / 2 - 0.18)
        blob(o, g(x, 0.06, z), 0.13 + rnd.random() * 0.1, 'boulder', k, (1.2, 1, 0.65))
    # a few stones in the bed
    for k in range(6):
        blob(o, g(-2 + rnd.random() * 4, 0.03, -0.2 + rnd.random() * 0.4), 0.06 + rnd.random() * 0.05, 'boulder', 40 + k, (1.1, 1, 0.5))
    # reeds and grasses in clumps along the sides
    for k in range(14):
        cx = -2.4 + k * 0.37 + rnd.random() * 0.1
        cz = (0.85 if k % 2 == 0 else -0.8) + rnd.random() * 0.15
        for j in range(7):
            a = rnd.random() * 2 * math.pi
            h = 0.45 + rnd.random() * 0.5
            o.append(tube_path([g(cx, 0.02, cz), g(cx + math.cos(a) * 0.1, h, cz + math.sin(a) * 0.08)], 0.008, 'reed', 4))
        if k % 3 == 0:
            o.append(cyl(0.025, 0.12, g(cx, 0.75, cz), 'soil', 6, bevel=0.01) if 'soil' in kit.PALETTE else cyl(0.025, 0.12, g(cx, 0.75, cz), 'wood', 6, bevel=0.01))   # bulrush head
    for k in range(4):
        leaf_blob(o, g(-2.3 + k * 1.5, 0.18, 1.05 if k % 2 else -1.05), 0.22, 'leaves', 70 + k)
    # inflow: a concrete pipe end with a splash apron of cobbles
    o.append(cyl(0.2, 0.5, g(-W / 2 + 0.25, 0.16, 0), 'concrete', 20, (0, math.radians(90), 0), bevel=0.02))
    o.append(cyl(0.15, 0.52, g(-W / 2 + 0.25, 0.16, 0), 'trim_black', 18, (0, math.radians(90), 0), bevel=0))
    for k in range(8):
        blob(o, g(-W / 2 + 0.7 + (k % 4) * 0.2, 0.03, -0.25 + (k // 4) * 0.5), 0.09, 'boulder', 90 + k, (1, 1, 0.45))
    # overflow: a cast-iron grate on a concrete collar
    o.append(box(gs(0.7, 0.12, 0.7), g(W / 2 - 0.55, 0.06, 0), 'concrete', 0.02))
    o.append(box(gs(0.5, 0.02, 0.5), g(W / 2 - 0.55, 0.125, 0), 'cast_iron', 0.004))
    for k in range(6):
        o.append(box(gs(0.03, 0.025, 0.48), g(W / 2 - 0.75 + k * 0.08, 0.14, 0), 'cast_iron', 0.003))
    save(P('wadi'), o)


# ---------------------------------------------------------------- flood kit

def sandbags():
    reset(); o = []
    L = 1.6
    for row in range(3):
        n = 4 if row % 2 == 0 else 3
        off = 0 if row % 2 == 0 else 0.2
        for k in range(n):
            x = -L / 2 + 0.2 + off + k * 0.4
            y = 0.075 + row * 0.13
            for z in (0.11, -0.11) if row < 2 else (0.0,):
                b = blob(o, g(x, y, z), 0.21, 'sandbag', row * 10 + k + int(z * 100), (0.95, 0.55, 0.36), 3)
    save(P('sandbags'), o)


def flood_pump():
    reset(); o = []
    # chassis, drawbar and jockey wheel
    o.append(box(gs(1.3, 0.08, 2.0), g(0, 0.5, 0), 'dark_steel', 0.01))
    o.append(box(gs(0.08, 0.08, 1.0), g(0.3, 0.48, 1.4), 'dark_steel', 0.01, (0, 0, math.radians(-12))))
    o.append(box(gs(0.08, 0.08, 1.0), g(-0.3, 0.48, 1.4), 'dark_steel', 0.01, (0, 0, math.radians(12))))
    o.append(cyl(0.05, 0.12, g(0, 0.4, 1.9), 'steel', 12, (math.radians(90), 0, 0)))
    o.append(cyl(0.035, 0.35, g(0, 0.22, 1.82), 'steel', 10))
    o.append(cyl(0.08, 0.05, g(0, 0.08, 1.82), 'rubber', 14, (0, math.radians(90), 0)))
    wheel(o, 0.72, -0.1, 0.32, 0.2)
    wheel(o, -0.72, -0.1, 0.32, 0.2)
    # acoustic canopy with louvres, panel and lifting eye
    o.append(box(gs(1.2, 0.9, 1.8), g(0, 1.0, 0), 'pump_yellow', 0.04))
    for k in range(6):
        o.append(box(gs(0.02, 0.05, 0.7), g(0.605, 0.78 + k * 0.08, -0.3), 'dark_steel', 0.003))
    o.append(box(gs(0.5, 0.4, 0.04), g(0, 1.05, 0.92), 'paint_dark', 0.01))
    o.append(box(gs(0.3, 0.12, 0.012), g(0, 1.12, 0.945), 'screen', 0.002))
    o.append(cyl(0.035, 0.02, g(0.15, 0.95, 0.945), 'glow_alert', 10, (math.radians(90), 0, 0), 0))
    o.append(torus(0.08, 0.015, g(0, 1.5, 0), 'steel', (math.radians(90), 0, 0)))
    o.append(cyl(0.04, 0.4, g(0.4, 1.6, -0.6), 'dark_steel', 10))     # exhaust
    # pump end: suction and discharge flanges
    o.append(cyl(0.14, 0.3, g(-0.7, 0.75, -0.6), 'paint_dark', 18, (0, math.radians(90), 0)))
    o.append(cyl(0.11, 0.25, g(0, 0.7, -1.05), 'paint_dark', 18, (math.radians(90), 0, 0)))
    # suction hose coiled beside the trailer
    for k in range(3):
        o.append(torus(0.42 - k * 0.0, 0.06, g(-1.15, 0.08 + k * 0.12, -0.3), 'hose_blue', (0, 0, 0), 28, 10))
    o.append(tube_path([g(-0.85, 0.75, -0.6), g(-1.0, 0.5, -0.6), g(-1.15, 0.38, -0.4)], 0.06, 'hose_blue', 10))
    save(P('flood_pump'), o)


# ---------------------------------------------------------------- fire engine

def fire_engine():
    reset(); o = []
    L, Wd = 8.6, 2.5
    zf, zr = L / 2, -L / 2
    # chassis
    o.append(box(gs(1.0, 0.25, L - 0.6), g(0, 0.72, 0), 'trim_black', 0.02))
    # crew cab (front 2.6 m): tall, sloped front, windscreen and side windows
    cz = zf - 1.35
    o.append(box(gs(Wd, 1.9, 2.6), g(0, 1.85, cz), 'fire_red', 0.08))
    o.append(box(gs(Wd - 0.06, 0.12, 2.5), g(0, 2.84, cz), 'paint_white', 0.04))
    o.append(box(gs(Wd - 0.3, 0.85, 0.05), g(0, 2.2, zf - 0.02), 'glass', 0.02, (math.radians(-8), 0, 0)))
    for sx in (1, -1):
        o.append(box(gs(0.04, 0.7, 1.0), g(sx * (Wd / 2 + 0.005), 2.2, cz + 0.55), 'glass', 0.01))
        o.append(box(gs(0.04, 0.7, 0.9), g(sx * (Wd / 2 + 0.005), 2.2, cz - 0.6), 'glass', 0.01))
        o.append(box(gs(0.05, 0.35, 0.2), g(sx * (Wd / 2 + 0.25), 2.25, zf - 0.3), 'trim_black', 0.02))   # mirror
        o.append(box(gs(0.3, 0.04, 0.04), g(sx * (Wd / 2 + 0.12), 2.25, zf - 0.3), 'trim_black', 0.01))
        o.append(box(gs(0.02, 0.05, 0.05), g(sx * (Wd / 2 + 0.005), 1.6, cz - 0.1), 'chrome', 0.005))       # door handle
    # bumper, grille, headlights, step
    o.append(box(gs(Wd + 0.05, 0.3, 0.2), g(0, 0.75, zf + 0.05), 'paint_white', 0.04))
    o.append(box(gs(1.3, 0.55, 0.03), g(0, 1.3, zf + 0.005), 'trim_black', 0.01))
    for sx in (1, -1):
        o.append(box(gs(0.3, 0.16, 0.04), g(sx * 0.95, 1.2, zf + 0.01), 'lamp', 0.02))
        o.append(box(gs(0.12, 0.08, 0.04), g(sx * 1.0, 0.95, zf + 0.06), 'beacon_blue', 0.01))         # grille flashers
    # blue light bar on the cab roof
    o.append(box(gs(1.6, 0.12, 0.3), g(0, 2.96, zf - 0.4), 'trim_black', 0.02))
    for k in range(6):
        o.append(box(gs(0.22, 0.1, 0.26), g(-0.65 + k * 0.26, 3.04, zf - 0.4), 'beacon_blue', 0.02))
    # locker body with roller shutters
    bz = (zr + (zf - 2.7)) / 2
    bl = (zf - 2.7) - zr
    o.append(box(gs(Wd, 2.1, bl), g(0, 1.95, bz), 'fire_red', 0.05))
    o.append(box(gs(Wd - 0.04, 0.06, bl - 0.04), g(0, 3.02, bz), 'paint_white', 0.02))
    n = 3
    seg = (bl - 0.5) / n
    for sx in (1, -1):
        for k in range(n):
            z = zr + 0.35 + seg * (k + 0.5)
            if k == 1:
                continue    # the pump bay sits behind the rear wheels' arch in the middle
            o.append(box(gs(0.03, 1.4, seg - 0.12), g(sx * (Wd / 2 + 0.005), 2.0, z), 'shutter', 0.01))
            for r in range(12):
                o.append(box(gs(0.035, 0.012, seg - 0.14), g(sx * (Wd / 2 + 0.012), 1.36 + r * 0.115, z), 'alu', 0.002))
            o.append(box(gs(0.04, 0.05, 0.4), g(sx * (Wd / 2 + 0.03), 1.32, z), 'chrome', 0.01))
        # pump panel in the middle bay: gauges and outlets
        z = zr + 0.35 + seg * 1.5
        o.append(box(gs(0.03, 1.2, seg - 0.2), g(sx * (Wd / 2 + 0.005), 1.9, z), 'dark_steel', 0.01))
        for k in range(3):
            o.append(cyl(0.06, 0.02, g(sx * (Wd / 2 + 0.02), 2.25, z - 0.35 + k * 0.35), 'paint_white', 14, (0, math.radians(90), 0), 0))
            o.append(cyl(0.05, 0.12, g(sx * (Wd / 2 + 0.07), 1.5, z - 0.3 + k * 0.3), 'alu', 14, (0, math.radians(90), 0), 0.01))
        # reflective stripe and the chequer band
        o.append(box(gs(0.02, 0.1, L - 0.4), g(sx * (Wd / 2 + 0.02), 1.05, 0), 'reflective_yellow', 0.004))
        o.append(box(gs(0.02, 0.06, L - 0.4), g(sx * (Wd / 2 + 0.02), 1.15, 0), 'reflective', 0.004))
    # ladder on the roof
    for sx in (0.55, -0.55):
        o.append(box(gs(0.06, 0.1, L - 2.0), g(sx, 3.25, -0.5), 'alu', 0.01))
    for k in range(int((L - 2.2) / 0.3)):
        o.append(cyl(0.02, 1.1, g(0, 3.25, -0.5 - (L - 2.2) / 2 + k * 0.3), 'alu', 8, (0, math.radians(90), 0), 0))
    for z in (-3.6, 2.4):
        o.append(box(gs(1.3, 0.15, 0.1), g(0, 3.12, z), 'dark_steel', 0.01))
    # hose reel at the back and rear light bar, rear lamps
    o.append(box(gs(Wd - 0.2, 1.6, 0.04), g(0, 2.0, zr - 0.01), 'shutter', 0.01))
    o.append(cyl(0.35, 0.5, g(0, 1.0, zr - 0.25), 'hose_white', 24, (0, math.radians(90), 0), 0.02))
    o.append(cyl(0.12, 0.6, g(0, 1.0, zr - 0.25), 'fire_red', 16, (0, math.radians(90), 0), 0.01))
    for k in range(4):
        o.append(box(gs(0.2, 0.08, 0.06), g(-0.45 + k * 0.3, 2.98, zr - 0.02), 'beacon_blue', 0.01))
    for sx in (1, -1):
        o.append(box(gs(0.2, 0.3, 0.04), g(sx * 1.05, 0.95, zr - 0.02), 'glow_alert', 0.01))
        o.append(box(gs(0.02, 1.8, 0.12), g(sx * (Wd / 2 - 0.05), 1.9, zr - 0.02), 'reflective_yellow', 0.003))
    # wheels: front single, rear twin
    for sx in (1, -1):
        wheel(o, sx * 1.02, zf - 1.5, 0.52, 0.34)
        wheel(o, sx * 0.98, zr + 2.0, 0.52, 0.34)
        wheel(o, sx * 0.62, zr + 2.0, 0.52, 0.3)
        o.append(box(gs(0.35, 0.05, 1.3), g(sx * 1.05, 1.12, zf - 1.5), 'trim_black', 0.02))
        o.append(box(gs(0.35, 0.05, 1.3), g(sx * 1.05, 1.12, zr + 2.0), 'trim_black', 0.02))
    save(P('fire_engine'), o)


# ---------------------------------------------------------------- in the hall

def gas_bank():
    reset(); o = []
    n = 6
    W = n * 0.32
    o.append(box(gs(W + 0.1, 0.06, 0.1), g(0, 1.25, -0.2), 'paint_dark', 0.01))      # wall bracket
    o.append(box(gs(W + 0.1, 0.06, 0.1), g(0, 0.35, -0.2), 'paint_dark', 0.01))
    for k in range(n):
        x = -W / 2 + 0.16 + k * 0.32
        o.append(cyl(0.135, 1.45, g(x, 0.78, 0), 'gas_red', 24, bevel=0.06))
        bpy.ops.mesh.primitive_uv_sphere_add(segments=20, ring_count=8, radius=0.135, location=g(x, 1.5, 0))
        dome = bpy.context.view_layer.objects.active; dome.scale = (1, 1, 0.45); bpy.ops.object.transform_apply(scale=True)
        dome.data.materials.append(mat('gas_red')); shade_smooth(dome); o.append(dome)
        o.append(cyl(0.04, 0.12, g(x, 1.62, 0), 'chrome', 12))                       # valve
        o.append(cyl(0.035, 0.015, g(x + 0.06, 1.66, 0.04), 'paint_white', 12, (math.radians(90), 0, 0), 0))   # gauge
        o.append(tube_path([g(x, 1.68, 0), g(x, 1.82, -0.05), g(x, 1.88, -0.12)], 0.012, 'steel', 6))
        o.append(box(gs(0.2, 0.1, 0.005), g(x, 0.95, 0.134), 'label', 0.0))
    o.append(cyl(0.035, W, g(0, 1.9, -0.12), 'steel', 12, (0, math.radians(90), 0)))   # manifold
    o.append(cyl(0.04, 1.0, g(W / 2 + 0.1, 2.35, -0.12), 'steel', 12))                 # up to the nozzles
    o.append(box(gs(0.12, 0.12, 0.1), g(-W / 2 + 0.16, 1.72, 0.05), 'paint_dark', 0.01))   # release head
    o.append(box(gs(0.5, 0.35, 0.01), g(-W / 2 - 0.35, 1.5, -0.24), 'paint_white', 0.0))    # instruction sign
    o.append(box(gs(0.46, 0.06, 0.012), g(-W / 2 - 0.35, 1.62, -0.236), 'gas_red', 0.0))
    o.append(box(gs(W + 0.1, 0.04, 0.4), g(0, 0.02, -0.02), 'paint_dark', 0.005))     # floor plinth
    save(P('gas_bank'), o)


def vesda():
    reset(); o = []
    o.append(box(gs(0.36, 0.26, 0.12), g(0, 1.6, -0.06), 'paint_white', 0.02))
    o.append(box(gs(0.24, 0.05, 0.012), g(0, 1.66, 0.003), 'screen', 0.0))
    for k in range(10):
        o.append(box(gs(0.016, 0.03, 0.008), g(-0.1 + k * 0.022, 1.66, 0.01), 'glow_ok' if k < 3 else 'paint_dark', 0.0))
    o.append(cyl(0.012, 0.008, g(0.12, 1.55, 0.004), 'glow_alert', 8, (math.radians(90), 0, 0), 0))
    o.append(cyl(0.012, 0.008, g(0.09, 1.55, 0.004), 'glow_ok', 8, (math.radians(90), 0, 0), 0))
    o.append(box(gs(0.2, 0.03, 0.005), g(0, 1.51, 0.003), 'gas_red', 0.0))
    o.append(cyl(0.013, 1.6, g(0.08, 2.53, -0.08), 'gas_red', 10))                    # sampling pipe up to the ceiling
    save(P('vesda'), o)


# ---------------------------------------------------------------- outdoors

def lightning_rod():
    reset(); o = []
    o.append(cyl(0.16, 0.08, g(0, 0.04, 0), 'concrete', 18, bevel=0.015))
    o.append(cyl(0.035, 0.08, g(0, 0.12, 0), 'galvanised', 12))
    o.append(cyl(0.012, 1.3, g(0, 0.8, 0), 'copper', 10, r2=0.006))
    o.append(cyl(0.02, 0.04, g(0, 0.2, 0), 'copper', 10))
    save(P('lightning_rod'), o)


def assembly_sign():
    reset(); o = []
    o.append(cyl(0.18, 0.1, g(0, 0.05, 0), 'concrete', 16, bevel=0.015))
    o.append(cyl(0.035, 2.3, g(0, 1.2, 0), 'galvanised', 12))
    o.append(box(gs(0.62, 0.62, 0.02), g(0, 2.05, 0.04), 'sign_green', 0.006))
    o.append(box(gs(0.56, 0.56, 0.005), g(0, 2.05, 0.052), 'sign_green', 0.0))
    # four arrows pointing in (white), the people symbol is written by the game as text below
    for a in range(4):
        ang = a * math.pi / 2
        o.append(box(gs(0.14, 0.035, 0.004), g(math.cos(ang) * 0.19, 2.05 + math.sin(ang) * 0.19, 0.056), 'sign_text', 0, (0, ang, 0)))
    for k in range(3):
        o.append(cyl(0.025, 0.004, g(-0.05 + k * 0.05, 2.08, 0.056), 'sign_text', 10, (math.radians(90), 0, 0), 0))
        o.append(box(gs(0.03, 0.06, 0.004), g(-0.05 + k * 0.05, 2.02, 0.056), 'sign_text', 0))
    o.append(box(gs(0.62, 0.14, 0.02), g(0, 1.66, 0.04), 'sign_green', 0.004))
    save(P('assembly_sign'), o)


if __name__ == '__main__':
    wadi(); sandbags(); flood_pump(); fire_engine(); gas_bank(); vesda(); lightning_rod(); assembly_sign()
