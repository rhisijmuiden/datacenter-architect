"""Builds the grid station (the 'stroomhuisje' at the street, one model per connection level) and its line gantry.

    python3 tools/models/blender/environment.py game/assets/models/made

The station plot is 4 x 3 m with the front (doors, signs) facing +z (the street). Godot coordinates through g()/gs().
  substation_0     prefab concrete kiosk (small connection): ribbed panels, louvred steel doors, warning signs
  substation_1     brick station with a flat roof edge, two double doors, high vents and a lit amber band
  switch_house     the switch room of the big connections (level 2 and up), 2 x 2.8 m, the game adds the
                   transformer, the yard fence and the gantry beside it
  line_gantry      a portal for the incoming overhead lines: lattice legs, cross beam, insulator strings
"""
import os, sys, math
sys.path.insert(0, os.path.dirname(__file__))
import kit
from kit import *
from vehicles import g, gs
from mathutils import Vector as V

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

kit.PALETTE.update({
    'brick_red': ((0.71, 0.4, 0.29, 1), 0.0, 0.9),
    'door_green': ((0.29, 0.39, 0.33, 1), 0.3, 0.45),
    'sign_yellow': ((0.97, 0.78, 0.12, 1), 0.0, 0.5),
    'sign_black': ((0.06, 0.06, 0.07, 1), 0.0, 0.5),
    'cast_iron': ((0.2, 0.2, 0.21, 1), 0.6, 0.55),
})


def danger_sign(o, x, y, z, s=0.22):
    """Yellow triangle with a black border and a lightning bolt, on a face looking +z."""
    o.append(box(gs(s * 1.1, s, 0.012), g(x, y, z), 'sign_black', 0.002))
    o.append(box(gs(s * 0.95, s * 0.86, 0.012), g(x, y, z + 0.003), 'sign_yellow', 0.002))
    o.append(box(gs(0.025, s * 0.5, 0.012), g(x, y, z + 0.006), 'sign_black', 0, (0, 0, math.radians(20))))


def door(o, x, w, h, z, m='door_green', double=True):
    """A steel door (or a pair) with louvres at the foot and top, a handle and hinges, in a frame on the +z face."""
    o.append(box(gs(w + 0.12, h + 0.06, 0.06), g(x, (h + 0.06) / 2, z - 0.01), 'paint_dark', 0.01))
    leaves = (-w / 4, w / 4) if double else (0,)
    lw = w / 2 - 0.02 if double else w - 0.04
    for dx in leaves:
        o.append(box(gs(lw, h - 0.03, 0.05), g(x + dx, h / 2, z + 0.02), m, 0.008))
        for vy in (0.3, h - 0.35):
            o += louvres(lw * 0.7, 0.32, g(x + dx, vy, z + 0.048), '-Y', 6, m, 'paint_dark', 0.02)
        for hy in (0.25, h - 0.25):
            hx = x + dx + (lw / 2 - 0.02) * (1 if dx >= 0 else -1)
            o.append(cyl(0.018, 0.12, g(hx, hy, z + 0.035), 'dark_steel', 8))
    o.append(box(gs(0.03, 0.2, 0.04), g(x + (0.06 if double else lw / 2 - 0.1), h * 0.5, z + 0.06), 'steel', 0.008))


def substation_0():
    reset(); o = []
    W, D, H = 3.6, 2.5, 2.5
    o.append(box(gs(W + 0.3, 0.12, D + 0.3), g(0, 0.06, 0), 'concrete', 0.02))                         # foundation
    o.append(box(gs(W, H, D), g(0, 0.12 + H / 2, 0), 'concrete', 0.02))
    # vertical ribs of the prefab panels on all sides
    for i in range(1, 9):
        x = -W / 2 + i * W / 9
        for z in (D / 2, -D / 2):
            o.append(box(gs(0.06, H - 0.1, 0.03), g(x, 0.12 + H / 2, z + (0.012 if z > 0 else -0.012)), 'concrete', 0.008))
    for i in range(1, 6):
        z = -D / 2 + i * D / 6
        for x in (W / 2, -W / 2):
            o.append(box(gs(0.03, H - 0.1, 0.06), g(x + (0.012 if x > 0 else -0.012), 0.12 + H / 2, z), 'concrete', 0.008))
    # roof with a drip edge and a low slope
    o.append(box(gs(W + 0.24, 0.14, D + 0.24), g(0, 0.12 + H + 0.07, 0), 'concrete', 0.03))
    o.append(box(gs(W + 0.1, 0.08, D + 0.1), g(0, 0.12 + H + 0.18, 0), 'paint_grey', 0.03))
    # front: doors for medium voltage, transformer and low voltage
    for x in (-1.15, 0.1):
        door(o, x, 1.0, 2.1, D / 2 + 0.02)
    door(o, 1.3, 0.7, 2.1, D / 2 + 0.02, double=False)
    for x in (-1.15, 0.1, 1.3):
        danger_sign(o, x, 1.62, D / 2 + 0.08)
    o.append(box(gs(0.6, 0.12, 0.012), g(1.3, 2.27, D / 2 + 0.03), 'paint_white', 0.002))              # station number plate
    # side vents for the transformer room
    o += louvres(0.8, 0.5, g(W / 2 + 0.015, 1.9, 0), '+X', 7, 'concrete', 'paint_dark')
    o += louvres(0.8, 0.5, g(-W / 2 - 0.015, 1.9, 0), '-X', 7, 'concrete', 'paint_dark')
    # earth bar and cable ducts at the foot
    o.append(box(gs(0.5, 0.04, 0.02), g(-W / 2 + 0.6, 0.3, -D / 2 - 0.02), 'copper', 0.004))
    o.append(box(gs(W * 0.85, 0.06, 0.02), g(0, 0.16, D / 2 + 0.02), 'paint_dark', 0.004))
    save(P('substation_0'), o)


def substation_1():
    reset(); o = []
    W, D, H = 3.9, 2.9, 3.2
    o.append(box(gs(W + 0.2, 0.2, D + 0.2), g(0, 0.1, 0), 'concrete', 0.02))
    o.append(box(gs(W, H, D), g(0, 0.2 + H / 2, 0), 'brick_red', 0.0))
    # soldier course over the doors, concrete coping, roof trim with the amber band
    o.append(box(gs(W + 0.06, 0.12, D + 0.06), g(0, 0.2 + H - 0.3, 0), 'brick_red', 0.01))
    o.append(box(gs(W + 0.3, 0.22, D + 0.3), g(0, 0.2 + H + 0.11, 0), 'paint_dark', 0.02))
    o.append(box(gs(W + 0.32, 0.07, D + 0.32), g(0, 0.2 + H + 0.05, 0), 'accent_power', 0.01))
    # pilasters at the corners
    for x in (-W / 2, W / 2):
        for z in (-D / 2, D / 2):
            o.append(box(gs(0.24, H, 0.24), g(x, 0.2 + H / 2, z), 'brick_red', 0.01))
    for x in (-1.0, 0.75):
        door(o, x, 1.2, 2.3, D / 2 + 0.02, 'paint_grey')
        danger_sign(o, x, 2.05, D / 2 + 0.08, 0.2)
        o.append(box(gs(1.4, 0.06, 0.1), g(x, 2.56, D / 2 + 0.06), 'concrete', 0.01))                 # lintel
    # high vents on the sides and the back
    for x in (-1.0, 1.0):
        o += louvres(0.9, 0.45, g(x, 2.85, -D / 2 - 0.02), '+Y', 6, 'paint_grey', 'paint_dark')
    for s in (1, -1):
        o += louvres(0.9, 0.45, g(s * (W / 2 + 0.02), 2.85, 0), '+X' if s > 0 else '-X', 6, 'paint_grey', 'paint_dark')
    o.append(box(gs(0.7, 0.16, 0.012), g(1.55, 2.6, D / 2 + 0.02), 'paint_white', 0.002))
    # downpipe and a wall lamp
    o.append(cyl(0.04, H + 0.1, g(W / 2 + 0.1, 0.2 + H / 2, D / 2 - 0.3), 'paint_grey', 10))
    o.append(box(gs(0.16, 0.1, 0.12), g(-0.1, 2.75, D / 2 + 0.08), 'dark_steel', 0.02))
    o.append(box(gs(0.12, 0.03, 0.08), g(-0.1, 2.69, D / 2 + 0.1), 'lamp', 0.005))
    save(P('substation_1'), o)


def switch_house():
    reset(); o = []
    W, D, H = 1.9, 2.7, 3.0
    o.append(box(gs(W, H, D), g(0, H / 2 + 0.1, 0), 'concrete', 0.02))
    for i in range(1, 6):
        z = -D / 2 + i * D / 6
        o.append(box(gs(0.03, H - 0.1, 0.06), g(-W / 2 - 0.012, H / 2 + 0.1, z), 'concrete', 0.008))
    o.append(box(gs(W + 0.2, 0.14, D + 0.2), g(0, H + 0.17, 0), 'paint_dark', 0.02))
    o.append(box(gs(W + 0.22, 0.06, D + 0.22), g(0, H + 0.1, 0), 'accent_power', 0.01))
    door(o, 0, 1.2, 2.2, D / 2 + 0.02, 'paint_grey')
    danger_sign(o, 0, 2.5, D / 2 + 0.03)
    o += louvres(0.8, 0.5, g(-W / 2 - 0.02, 2.4, -0.6), '-X', 6, 'paint_grey', 'paint_dark')
    # cable trench cover to the yard and wall bushings for the cables
    o.append(box(gs(0.6, 0.06, D - 0.2), g(W / 2 + 0.35, 0.03, 0), 'galvanised', 0.005))
    for z in (-0.6, 0, 0.6):
        o.append(cyl(0.06, 0.2, g(W / 2 + 0.05, 0.4, z), 'porcelain', 12, (0, math.radians(90), 0)))
    save(P('switch_house'), o)


def lattice_leg(o, x, z, h, m='galvanised'):
    """A square lattice mast: four corner angles with zig-zag bracing."""
    s = 0.22
    corners = [(-s, -s), (s, -s), (s, s), (-s, s)]
    for cx, cz in corners:
        o.append(box(gs(0.04, h, 0.04), g(x + cx * (1 - 0.0), h / 2, z + cz), m, 0.004))
    n = int(h / 0.45)
    for i in range(n):
        y0, y1 = i * h / n, (i + 1) * h / n
        for a, b in zip(corners, corners[1:] + corners[:1]):
            p0 = g(x + a[0], y0 if i % 2 == 0 else y1, z + a[1])
            p1 = g(x + b[0], y1 if i % 2 == 0 else y0, z + b[1])
            o.append(tube_path([p0, p1], 0.012, m, 4))


def line_gantry():
    """Portal 6.5 m high, 2.6 m wide (along z), for three incoming conductors."""
    reset(); o = []
    H, Wd = 6.5, 2.6
    for z in (-Wd / 2, Wd / 2):
        o.append(box(gs(0.7, 0.25, 0.7), g(0, 0.12, z), 'concrete', 0.02))
        lattice_leg(o, 0, z, H)
    o.append(box(gs(0.35, 0.35, Wd + 0.5), g(0, H + 0.1, 0), 'galvanised', 0.01))
    for k in range(6):
        z = -Wd / 2 - 0.25 + (k + 0.5) * (Wd + 0.5) / 6
        o.append(tube_path([g(0, H - 0.07, z - 0.2), g(0, H + 0.27, z + 0.2)], 0.012, 'galvanised', 4))
    for z in (-0.9, 0, 0.9):
        # insulator string: a stack of discs hanging from the beam, and a short drop to the yard
        for i in range(7):
            o.append(cyl(0.11, 0.035, g(0, H - 0.1 - i * 0.09, z), 'porcelain', 14, bevel=0.01))
        o.append(cyl(0.012, 0.8, g(0, H - 0.4, z), 'steel', 6))
        o.append(tube_path([g(0, H - 0.75, z), g(0.6, H - 1.6, z), g(1.2, 3.2, z)], 0.02, 'steel', 6))
    save(P('line_gantry'), o)


def fiber_handhole():
    """A large fiber handhole, 1.2 x 1.2 m, flush with the ground: concrete collar, a cast-iron frame and two heavy lids
    with a raised diamond pattern, lifting keyholes, a cast 'FIBER' panel in the middle and an orange marking band."""
    reset(); o = []
    o.append(box(gs(1.2, 0.06, 1.2), g(0, 0.0, 0), 'concrete', 0.02))
    o.append(box(gs(1.0, 0.05, 1.0), g(0, 0.025, 0), 'cast_iron', 0.008))
    for x in (-0.24, 0.24):                                                                     # two lids
        o.append(box(gs(0.45, 0.03, 0.9), g(x, 0.052, 0), 'cast_iron', 0.006))
        for i in range(6):
            for k in range(12):
                o.append(box(gs(0.035, 0.012, 0.035), g(x - 0.19 + i * 0.076, 0.07, -0.42 + k * 0.076), 'cast_iron', 0, (0, math.radians(45), 0)))
        for z in (-0.36, 0.36):                                                                 # keyholes
            o.append(box(gs(0.07, 0.012, 0.025), g(x + (0.15 if x > 0 else -0.15), 0.068, z), 'paint_dark', 0.004))
    o.append(box(gs(0.04, 0.03, 0.9), g(0, 0.054, 0), 'paint_dark', 0.004))                     # joint between the lids
    o.append(box(gs(0.5, 0.02, 0.14), g(0, 0.078, 0), 'cast_iron', 0.006))                      # cast name panel
    for i in range(5):                                                                          # raised letters (bars)
        o.append(box(gs(0.04, 0.01, 0.08), g(-0.16 + i * 0.08, 0.09, 0), 'galvanised', 0.002))
    o.append(box(gs(1.2, 0.012, 0.08), g(0, 0.034, 0.56), 'fiber', 0.004))                      # orange band on the collar
    save(P('fiber_handhole'), o)


def duct_marker():
    """Route marker post for a fiber duct: orange post with a white cap, reflector and a warning plate."""
    reset(); o = []
    o.append(cyl(0.05, 0.9, g(0, 0.45, 0), 'fiber', 14))
    o.append(cyl(0.055, 0.12, g(0, 0.92, 0), 'paint_white', 14, r2=0.03))
    o.append(box(gs(0.07, 0.04, 0.012), g(0, 0.78, 0.05), 'glow_fiber', 0.003))
    o.append(box(gs(0.09, 0.14, 0.008), g(0, 0.55, 0.052), 'paint_white', 0.003))
    o.append(box(gs(0.06, 0.02, 0.006), g(0, 0.58, 0.058), 'paint_dark', 0.0))
    o.append(box(gs(0.06, 0.02, 0.006), g(0, 0.53, 0.058), 'paint_dark', 0.0))
    save(P('duct_marker'), o)


if __name__ == '__main__':
    only = set(os.environ.get('ONLY', '').split(',')) - {''}
    for f in (substation_0, substation_1, switch_house, line_gantry, fiber_handhole, duct_marker):
        if not only or f.__name__ in only:
            f()
