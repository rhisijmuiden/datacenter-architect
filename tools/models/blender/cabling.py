"""Builds the overhead cabling of a data hall as 1 m segments (own models, CC0 like the game).

    python3 tools/models/blender/cabling.py game/assets/models/made

Every segment belongs to one rack cell: the origin is the centre of the rack on the floor, the rack front faces -Y
(+Z in Godot) and the row runs along X, so segments of neighbouring racks join up into one long run. The rack is
2.1 m high and the ceiling of a hall is at 3.3 m. Heights match WorldView.HallDecor:

- fibre tray over the rack front (orange in halls, yellow FiberRunner in the meet-me room), with a bundle of fibres
  in it and a waterfall that drops the fibres into the rack through a brush grommet;
- galvanised power cable ladder over the rack back with black power cables, and a drop into the rack;
- busbar trunking A (amber) and B (grey) over the rack back, with joint packs and tap-off boxes that feed the rack;
- trapeze hangers on threaded rods from the ceiling;
- a cheap far version of each run for the level of detail switch.
"""
import os, sys, math, random
sys.path.insert(0, os.path.dirname(__file__))
from kit import *
from mathutils import Vector as V

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

CEILING = 3.3
RACK_TOP = 2.1
# fibre tray (front)
TY, TZ, TW, TH = -0.22, 2.56, 0.30, 0.10          # centre across, bottom height, width, wall height
# power ladder (back)
LY, LZ, LW = 0.3, 2.66, 0.34                     # centre across, rung height, width
# busbars (back)
BUS_A, BUS_B, BUS_Z = 0.22, 0.38, 2.64            # centre across of A and B, centre height


def wobble_line(x0, x1, y, z, amp_y, amp_z, phase, n=7):
    """Points of a cable along X that starts and ends at the same y/z (so segments join), with a gentle wave between."""
    pts = []
    for i in range(n):
        t = i / (n - 1)
        s = math.sin(math.pi * t)
        pts.append(V((x0 + (x1 - x0) * t, y + amp_y * s * math.sin(phase + t * 3), z + amp_z * s)))
    return pts


FIBRE_MIX = ['fiber_os2'] * 6 + ['fiber_om4'] * 3 + ['fiber_om4v'] * 2 + ['fiber_om5'] * 2 + ['fiber_os2']


def fibre_tray(name, tray_mat, y=TY, z=TZ, full=True):
    """A plastic U-channel with rolled lips, ribs under the floor, a coupler at the joint and a bundle of fibre in it."""
    reset(); o = []
    t = 0.006
    o.append(box((1.0, TW, t), V((0, y, z + t / 2)), tray_mat, 0))                       # floor
    for s in (-1, 1):
        o.append(box((1.0, t, TH), V((0, y + s * (TW / 2 - t / 2), z + TH / 2)), tray_mat, 0))   # walls
        o.append(cyl(0.009, 1.0, V((0, y + s * (TW / 2 - 0.002), z + TH)), tray_mat, 10, (0, math.radians(90), 0), 0))  # rolled lip
        o.append(box((1.0, 0.004, 0.012), V((0, y + s * (TW / 2 + 0.002), z + 0.03)), tray_mat, 0))  # stiffening bead
    for k in range(10):                                                                     # ribs under the floor
        o.append(box((0.012, TW - 0.02, 0.012), V((-0.45 + k * 0.1, y, z - 0.006)), tray_mat, 0))
    # coupler sleeve over the joint, with its snap clips
    o.append(box((0.09, TW + 0.02, 0.012), V((0.5 - 0.045, y, z - 0.004)), tray_mat, 0))
    for s in (-1, 1):
        o.append(box((0.09, 0.012, TH + 0.012), V((0.5 - 0.045, y + s * (TW / 2 + 0.006), z + TH / 2)), tray_mat, 0))
        o.append(box((0.03, 0.008, 0.03), V((0.5 - 0.045, y + s * (TW / 2 + 0.014), z + TH * 0.6)), 'dark_steel', 0.002))
    if full:
        # the fibre bundle: two loose layers of jacketed fibre in mixed types, joined up with the next segment
        rnd = random.Random(name)
        for i in range(16):
            layer = i // 8
            yy = y - TW / 2 + 0.03 + (i % 8) * (TW - 0.06) / 7 + (0.012 if layer else 0)
            zz = z + t + 0.007 + layer * 0.012
            m = FIBRE_MIX[i % len(FIBRE_MIX)]
            o.append(tube_path(wobble_line(-0.5, 0.5, yy, zz, 0.006, 0.002, rnd.random() * 6, 5), 0.0065, m, 5))
        # two black trunk cables (MPO trunks) on top
        for yy in (y - 0.05, y + 0.06):
            o.append(tube_path(wobble_line(-0.5, 0.5, yy, z + t + 0.033, 0.01, 0.004, rnd.random() * 6), 0.011, 'fiber_jacket', 8))
        # a label clip every metre
        o.append(box((0.05, 0.003, 0.025), V((-0.2, y - TW / 2 - 0.006, z + 0.05)), 'label', 0.001))
    save(P(name), o)


def fibre_drop(name, tray_mat, y=TY, z=TZ, into=-0.12):
    """The waterfall: a curved spout on the rack-side wall and fibres that fall into the rack through a brush grommet."""
    reset(); o = []
    edge = y + TW / 2                                     # rack-side wall of the tray
    R = 0.07
    # curved spout (a quarter round chute) over the wall
    for k in range(7):
        a = math.radians(k * 15)
        cy = edge + R * math.sin(a); cz = z + TH - R + R * math.cos(a)
        o.append(box((0.16, 0.024, 0.006), V((0, cy, cz)), tray_mat, 0.001, (-a, 0, 0)))
    for s in (-1, 1):
        o.append(box((0.006, 0.08, 0.08), V((s * 0.08, edge + 0.035, z + TH - 0.03)), tray_mat, 0.001))
    # grommet in the rack roof
    gz = RACK_TOP
    o.append(box((0.2, 0.07, 0.012), V((0, into, gz + 0.006)), 'rubber', 0.003))
    o.append(box((0.17, 0.012, 0.006), V((0, into, gz + 0.014)), 'paint_dark', 0.0))
    # fibres: out of the bundle, over the spout, down into the grommet
    rnd = random.Random(name)
    for i in range(9):
        x = -0.06 + i * 0.015
        m = FIBRE_MIX[(i * 5) % len(FIBRE_MIX)]
        pts = [V((x, y + 0.02, z + 0.02)), V((x, edge - 0.03, z + TH - 0.02)), V((x, edge + 0.02, z + TH + 0.012)),
               V((x, edge + 0.07, z + TH - 0.06)), V((x * 0.9, edge + 0.07 + rnd.uniform(-0.01, 0.01), z - 0.05)),
               V((x * 0.7, (edge + into) / 2 + 0.03, gz + 0.1)), V((x * 0.6, into + 0.005 * (i % 3), gz - 0.02))]
        o.append(tube_path(smooth(pts, 3), 0.0045, m, 6))
    # a Velcro strap round the drop
    o.append(box((0.16, 0.03, 0.02), V((0, edge + 0.075, z - 0.02)), 'fiber_jacket', 0.004))
    save(P(name), o)


def ladder(name, full=True):
    """Galvanised cable ladder with C-rails, rungs every 25 cm and black power cables tied to it."""
    reset(); o = []
    for s in (-1, 1):
        yy = LY + s * LW / 2
        o.append(box((1.0, 0.003, 0.08), V((0, yy, LZ + 0.03)), 'galvanised', 0.0))
        for dz in (-0.01, 0.07):
            o.append(box((1.0, 0.025, 0.003), V((0, yy - s * 0.012, LZ + dz)), 'galvanised', 0.0))
        o.append(box((0.08, 0.006, 0.06), V((0.5 - 0.04, yy + s * 0.004, LZ + 0.03)), 'galvanised', 0.001))   # splice plate
        for dx in (-0.025, 0.025):
            o.append(cyl(0.006, 0.012, V((0.46 + dx, yy + s * 0.01, LZ + 0.03)), 'steel', 8, (math.radians(90), 0, 0), 0))
    for k in range(4):
        o.append(box((0.025, LW, 0.018), V((-0.375 + k * 0.25, LY, LZ)), 'galvanised', 0))
    if full:
        rnd = random.Random(name)
        for i, (dy, r, m) in enumerate([(-0.12, 0.016, 'cable_dark'), (-0.08, 0.016, 'cable_dark'), (-0.04, 0.016, 'cable_dark'),
                                        (0.0, 0.016, 'cable_dark'), (0.05, 0.011, 'paint_grey'), (0.085, 0.011, 'paint_grey'), (0.12, 0.009, 'rubber')]):
            o.append(tube_path(wobble_line(-0.5, 0.5, LY + dy, LZ + 0.009 + r, 0.003, 0.0, rnd.random() * 6, 5), r, m, 8))
        for k in (0, 2):
            o.append(box((0.008, 0.18, 0.045), V((-0.375 + k * 0.25, LY - 0.06, LZ + 0.03)), 'rubber', 0.002))   # cable ties
    save(P(name), o)


def ladder_drop(name):
    """Two power cords that drop from the ladder into the back of the rack."""
    reset(); o = []
    for x, m in ((-0.12, 'cable_dark'), (0.12, 'paint_grey')):
        pts = [V((x - 0.1, LY - 0.04, LZ + 0.03)), V((x, LY - 0.08, LZ + 0.02)), V((x, LY - 0.12, LZ - 0.08)),
               V((x, 0.36, RACK_TOP + 0.12)), V((x, 0.36, RACK_TOP - 0.02))]
        o.append(tube_path(smooth(pts, 3), 0.013, m, 8))
        o.append(cyl(0.024, 0.03, V((x, 0.36, RACK_TOP + 0.015)), 'rubber', 12, bevel=0.004))
    save(P(name), o)


def busbar(name, stripe):
    """Busbar trunking: a ribbed aluminium housing, plug-in outlets underneath, a joint pack and a hanger to the ceiling."""
    reset(); o = []
    y, z = (BUS_A if stripe == 'accent_power' else BUS_B), BUS_Z
    W, H = 0.1, 0.13
    o.append(box((1.0, W, H), V((0, y, z)), 'busbar_alu', 0.006))
    for s in (-1, 1):
        for dz in (-0.035, 0.0, 0.035):                                                     # extrusion ribs
            o.append(box((1.0, 0.006, 0.008), V((0, y + s * (W / 2 + 0.002), z + dz)), 'busbar_alu', 0))
        o.append(box((1.0, 0.003, 0.018), V((0, y + s * (W / 2 + 0.003), z + 0.055)), stripe, 0.0))   # feed colour band
    for dx in (-0.25, 0.25):                                                                # plug-in outlet covers
        o.append(box((0.16, W - 0.02, 0.012), V((dx, y, z - H / 2 - 0.005)), 'paint_grey', 0.003))
        o.append(box((0.03, 0.03, 0.006), V((dx + 0.05, y, z - H / 2 - 0.012)), 'hazard', 0.001))
    # joint pack with bolts
    jx = 0.5 - 0.06
    o.append(box((0.12, W + 0.03, H + 0.03), V((jx, y, z)), 'paint_grey', 0.006))
    for s in (-1, 1):
        for bx in (-0.03, 0.03):
            for bz in (-0.04, 0.04):
                o.append(cyl(0.008, 0.012, V((jx + bx, y + s * (W / 2 + 0.018), z + bz)), 'steel', 6, (math.radians(90), 0, 0), 0))
    o.append(box((0.06, 0.004, 0.03), V((jx, y + W / 2 + 0.017, z - 0.0)), 'label', 0.0))
    # hanger: clamp bracket and threaded rod up to the ceiling
    hx = -0.1
    o.append(box((0.04, W + 0.04, 0.008), V((hx, y, z + H / 2 + 0.004)), 'galvanised', 0.002))
    for s in (-1, 1):
        o.append(box((0.04, 0.006, H * 0.7), V((hx, y + s * (W / 2 + 0.02), z + H / 2 - H * 0.35)), 'galvanised', 0.001))
    o.append(cyl(0.0055, CEILING - (z + H / 2), V((hx, y, (CEILING + z + H / 2) / 2)), 'steel', 6, bevel=0))
    o.append(cyl(0.025, 0.006, V((hx, y, CEILING - 0.003)), 'galvanised', 10, bevel=0))
    save(P(name), o)


def tap_offs(name):
    """A tap-off box under each busbar (A amber, B grey) with breakers, a meter and a status LED; cords drop into the rack."""
    reset(); o = []
    rnd = random.Random(name)
    for x, y, accent in ((-0.2, BUS_A, 'accent_power'), (0.2, BUS_B, 'paint_light')):
        bz = BUS_Z - 0.065                                                                  # bottom of the busbar
        cz = bz - 0.11                                                                      # box centre
        o.append(box((0.1, 0.06, 0.04), V((x, y, bz - 0.02)), 'paint_dark', 0.004))         # plug head
        o.append(box((0.24, 0.13, 0.15), V((x, y, cz)), 'paint_light', 0.008))              # box
        face = y + 0.065
        o.append(box((0.22, 0.004, 0.03), V((x, face + 0.002, cz + 0.05)), accent, 0.0))   # feed band
        for k in range(3):                                                                  # breakers with toggles
            bx = x - 0.07 + k * 0.035
            o.append(box((0.03, 0.012, 0.06), V((bx, face + 0.004, cz - 0.01)), 'paint_white', 0.002))
            o.append(box((0.012, 0.016, 0.02), V((bx, face + 0.012, cz - 0.005)), 'paint_dark', 0.002))
        o.append(box((0.05, 0.004, 0.03), V((x + 0.065, face + 0.002, cz + 0.0)), 'screen', 0.0))   # meter
        o.append(led((0.012, 0.006, 0.012), V((x + 0.065, face + 0.004, cz - 0.04)), 'led_status', rnd))
        o.append(box((0.04, 0.004, 0.02), V((x + 0.065, face + 0.002, cz + 0.04)), 'label', 0.0))
        o.append(cyl(0.018, 0.03, V((x, y, cz - 0.09)), 'rubber', 10, bevel=0.003))          # gland
        # the cord curls down to the back of the rack
        pts = [V((x, y, cz - 0.09)), V((x, y + 0.02, cz - 0.17)), V((x * 0.9, 0.36, RACK_TOP + 0.08)), V((x * 0.9, 0.38, RACK_TOP - 0.02))]
        o.append(tube_path(smooth(pts, 3), 0.012, "cable_dark", 8))
    save(P(name), o)


def hanger(name, top, width, y):
    """Trapeze hanger: a slotted strut channel under a run, on two threaded rods with nuts, up to the ceiling."""
    reset(); o = []
    w = width + 0.1
    o.append(box((0.041, w, 0.041), V((0, y, top - 0.0205)), 'galvanised', 0.003))
    o.append(box((0.02, w - 0.02, 0.004), V((0, y, top - 0.041)), 'dark_steel', 0.0))     # slot
    for s in (-1, 1):
        yy = y + s * (w / 2 - 0.03)
        o.append(cyl(0.005, CEILING - top + 0.05, V((0, yy, (CEILING + top - 0.05) / 2)), 'steel', 6, bevel=0))
        for zz in (top + 0.006, top - 0.047):
            o.append(cyl(0.011, 0.01, V((0, yy, zz)), 'galvanised', 6, bevel=0))
        o.append(cyl(0.022, 0.006, V((0, yy, CEILING - 0.003)), 'galvanised', 10, bevel=0))
    save(P(name), o)


def far(name, parts):
    """Cheap far version: plain boxes for a run."""
    reset(); o = [box(s, V(c), m, 0) for s, c, m in parts]
    save(P(name), o)


def build():
    fibre_tray('cable_tray_fiber', 'tray_orange')
    fibre_drop('cable_tray_fiber_drop', 'tray_orange')
    # meet-me room: a yellow FiberRunner right over the cabinets, dropping into the top of every frame
    fibre_tray('cable_tray_mmr', 'tray_yellow', y=0.0, z=2.6)
    fibre_drop('cable_tray_mmr_drop', 'tray_yellow', y=0.0, z=2.6, into=0.0)
    hanger('cable_hanger_fiber', TZ, TW, TY)
    hanger('cable_hanger_mmr', 2.6, TW, 0.0)
    ladder('cable_ladder')
    ladder_drop('cable_ladder_drop')
    hanger('cable_hanger_ladder', LZ - 0.009, LW, LY)
    busbar('busbar_a', 'accent_power')
    busbar('busbar_b', 'paint_light')
    tap_offs('busbar_tap')
    far('cable_tray_fiber_far', [((1.0, TW, TH), (0, TY, TZ + TH / 2), 'tray_orange')])
    far('cable_tray_mmr_far', [((1.0, TW, TH), (0, 0.0, 2.6 + TH / 2), 'tray_yellow')])
    far('cable_ladder_far', [((1.0, LW, 0.05), (0, LY, LZ + 0.02), 'galvanised')])
    far('busbar_far', [((1.0, 0.1, 0.13), (0, BUS_A, BUS_Z), 'busbar_alu'), ((1.0, 0.1, 0.13), (0, BUS_B, BUS_Z), 'busbar_alu'),
                       ((1.0, 0.004, 0.02), (0, BUS_A + 0.054, BUS_Z + 0.055), 'accent_power')])


if __name__ == '__main__':
    build()
