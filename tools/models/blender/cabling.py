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


def ladder(name, full=True, LY=LY, LZ=LZ):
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


# ---------------- routes out of the hall (WorldView.CableRoutes.cs) ----------------
# Runs that leave the rows and carry on to the meet-me room and the UPS/switch rooms. Every piece is centred on its
# own run (y = 0) and runs along X, so the game can turn and shift it onto any cell. Fibre stays at the height of the
# row trays; power climbs to a tier over it (PZ) at the end of each row, so the two never cross at the same height.
PZ = LZ + 0.34                                    # rung height of the power trunk


def sloped(o, x0, z0, x1, z1, y, size_yz, m, bevel=0.0):
    """A straight bar from (x0, z0) to (x1, z1) at y, size_yz = (width across, height)."""
    L = math.hypot(x1 - x0, z1 - z0)
    a = math.atan2(z1 - z0, x1 - x0)
    o.append(box((L, size_yz[0], size_yz[1]), V(((x0 + x1) / 2, y, (z0 + z1) / 2)), m, bevel, (0, -a, 0)))


def ladder_rise(name):
    """The end of a power row: the ladder climbs from the row up to the power trunk that crosses the end of the row."""
    reset(); o = []
    x0, z0, x1, z1 = -0.5, LZ, -0.17, PZ
    for s in (-1, 1):
        yy = s * LW / 2
        sloped(o, x0, z0 + 0.03, x1, z1 + 0.03, yy, (0.004, 0.08), 'galvanised')
        sloped(o, x0, z0 - 0.01, x1, z1 - 0.01, yy - s * 0.012, (0.025, 0.004), 'galvanised')
    for k in range(3):
        t = (k + 0.5) / 3
        o.append(box((0.025, LW, 0.018), V((x0 + (x1 - x0) * t, 0, z0 + (z1 - z0) * t)), 'galvanised', 0))
    for i, (dy, r, m) in enumerate([(-0.12, 0.016, 'cable_dark'), (-0.08, 0.016, 'cable_dark'), (-0.04, 0.016, 'cable_dark'),
                                    (0.0, 0.016, 'cable_dark'), (0.05, 0.011, 'paint_grey'), (0.085, 0.011, 'paint_grey'), (0.12, 0.009, 'rubber')]):
        pts = [V((-0.5, dy, LZ + 0.009 + r)), V((-0.42, dy, LZ + 0.012 + r)), V((-0.25, dy, PZ - 0.05 + r)), V((-0.1, dy, PZ + 0.009 + r)), V((0.0, dy, PZ + 0.009 + r))]
        o.append(tube_path(smooth(pts, 3), r, m, 8))
    save(P(name), o)


def busbar_feed(name, stripe):
    """End-feed unit at the end of a busbar run, with the feeder cables climbing into the power trunk."""
    reset(); o = []
    W, H = 0.1, 0.13
    o.append(box((0.08, W, H), V((-0.46, 0, BUS_Z)), 'busbar_alu', 0.004))                    # last bit of bar
    o.append(box((0.22, 0.2, 0.3), V((-0.31, 0, BUS_Z + 0.02)), 'paint_light', 0.01))         # feed box
    o.append(box((0.006, 0.18, 0.03), V((-0.197, 0, BUS_Z + 0.12)), stripe, 0))               # feed colour band
    o.append(box((0.004, 0.06, 0.04), V((-0.198, 0.04, BUS_Z - 0.02)), 'label', 0))
    o.append(box((0.004, 0.03, 0.03), V((-0.198, -0.05, BUS_Z - 0.04)), 'hazard', 0))
    for i, dy in enumerate((-0.05, 0.0, 0.05)):
        o.append(cyl(0.02, 0.03, V((-0.31, dy, BUS_Z + 0.185)), 'rubber', 10, bevel=0.003))   # glands
        pts = [V((-0.31, dy, BUS_Z + 0.19)), V((-0.31, dy, PZ - 0.05)), V((-0.24, dy, PZ + 0.03)), V((-0.05, dy, PZ + 0.03)), V((0.0, dy, PZ + 0.03))]
        o.append(tube_path(smooth(pts, 3), 0.018, 'cable_dark', 8))
    save(P(name), o)


def tray_node(name, z, mat):
    """Where a tray turns or branches: a square floor with rounded corner guards, open on every side."""
    reset(); o = []
    w = TW + 0.04
    o.append(box((w, w, 0.006), V((0, 0, z + 0.003)), mat, 0))
    for sx in (-1, 1):
        for sy in (-1, 1):
            o.append(box((0.06, 0.006, TH), V((sx * (w / 2 - 0.03), sy * (w / 2 - 0.003), z + TH / 2)), mat, 0))
            o.append(box((0.006, 0.06, TH), V((sx * (w / 2 - 0.003), sy * (w / 2 - 0.03), z + TH / 2)), mat, 0))
    for k in range(3):
        o.append(box((0.012, w - 0.02, 0.012), V((-0.1 + k * 0.1, 0, z - 0.006)), mat, 0))
    o.append(tube_path([V((-w / 2, -0.06, z + 0.02)), V((0, 0, z + 0.025)), V((0.06, w / 2, z + 0.02))], 0.011, 'fiber_jacket', 8))
    save(P(name), o)


def ladder_node(name):
    """Where the power trunk turns or branches: a square ladder frame with a cable bundle crossing it."""
    reset(); o = []
    w = LW + 0.06
    for s in (-1, 1):
        o.append(box((w, 0.004, 0.08), V((0, s * w / 2, PZ + 0.03)), 'galvanised', 0))
        o.append(box((0.004, w, 0.08), V((s * w / 2, 0, PZ + 0.03)), 'galvanised', 0))
    for k in range(3):
        o.append(box((0.025, w, 0.018), V((-0.12 + k * 0.12, 0, PZ)), 'galvanised', 0))
    for dy in (-0.08, -0.03, 0.02):
        o.append(tube_path([V((-w / 2, dy, PZ + 0.03)), V((dy * 0.5, dy * 0.5, PZ + 0.03)), V((dy, w / 2, PZ + 0.03))], 0.016, 'cable_dark', 8))
    save(P(name), o)


def sleeve(name, z, w, h):
    """Fire-stop sleeve where a run passes through a wall: a steel collar packed with red intumescent pillows."""
    reset(); o = []
    t, d = 0.04, 0.16                                   # frame thickness, depth through the wall
    W, Hh = w + 2 * t + 0.04, h + 2 * t + 0.08
    zc = z + h / 2 + 0.03
    o.append(box((d, W, t), V((0, 0, zc + Hh / 2 - t / 2)), 'galvanised', 0.004))
    o.append(box((d, W, t), V((0, 0, zc - Hh / 2 + t / 2)), 'galvanised', 0.004))
    for s in (-1, 1):
        o.append(box((d, t, Hh), V((0, s * (W / 2 - t / 2), zc)), 'galvanised', 0.004))
        o.append(box((0.01, W + 0.04, Hh + 0.04), V((s * d / 2, 0, zc)), 'galvanised', 0.003))   # wall flange
        o.append(box((0.012, w + 0.02, 0.05), V((s * (d / 2 + 0.006), 0, zc + Hh / 2 - t - 0.03)), 'red_paint', 0.006))  # pillows
        o.append(box((0.004, 0.08, 0.03), V((s * (d / 2 + 0.008), W / 2 - 0.09, zc - Hh / 2 + 0.03)), 'label', 0))
    o.append(box((d - 0.02, w + 0.02, 0.05), V((0, 0, zc + Hh / 2 - t - 0.03)), 'red_paint', 0.006))
    save(P(name), o)


def tray_riser(name, mat):
    """1 m of fibre tray standing upright (z 0..1), scaled to the height it climbs."""
    reset(); o = []
    t = 0.006
    o.append(box((t, TW, 1.0), V((0.05, 0, 0.5)), mat, 0))
    for s in (-1, 1):
        o.append(box((TH, t, 1.0), V((0.05 - TH / 2, s * (TW / 2 - t / 2), 0.5)), mat, 0))
    for i in range(10):
        m = FIBRE_MIX[i % len(FIBRE_MIX)]
        o.append(cyl(0.0065, 1.0, V((0.035, -TW / 2 + 0.03 + i * (TW - 0.06) / 9, 0.5)), m, 6, bevel=0))
    for zz in (0.25, 0.75):
        o.append(box((0.03, TW + 0.02, 0.02), V((0.0, 0, zz)), 'fiber_jacket', 0.003))   # straps
    save(P(name), o)


def ladder_riser(name):
    """1 m of cable ladder standing upright (z 0..1) with the power cables strapped to it."""
    reset(); o = []
    for s in (-1, 1):
        o.append(box((0.08, 0.004, 1.0), V((0.04, s * LW / 2, 0.5)), 'galvanised', 0))
    for k in range(4):
        o.append(box((0.018, LW, 0.025), V((0.07, 0, 0.125 + k * 0.25)), 'galvanised', 0))
    for dy, r, m in [(-0.1, 0.016, 'cable_dark'), (-0.05, 0.016, 'cable_dark'), (0.0, 0.016, 'cable_dark'), (0.06, 0.011, 'paint_grey'), (0.1, 0.009, 'rubber')]:
        o.append(cyl(r, 1.0, V((0.07 - 0.009 - r, dy, 0.5)), m, 8, bevel=0))
    save(P(name), o)


def build_routes():
    fibre_tray('route_tray', 'tray_orange', y=0.0)
    far('route_tray_far', [((1.0, TW, TH), (0, 0.0, TZ + TH / 2), 'tray_orange')])
    tray_node('route_tray_node', TZ, 'tray_orange')
    far('route_tray_node_far', [((TW + 0.04, TW + 0.04, TH), (0, 0.0, TZ + TH / 2), 'tray_orange')])
    hanger('route_hanger_tray', TZ, TW, 0.0)
    ladder('route_ladder', True, LY=0.0, LZ=PZ)
    far('route_ladder_far', [((1.0, LW, 0.05), (0, 0.0, PZ + 0.02), 'galvanised')])
    ladder_node('route_ladder_node')
    far('route_ladder_node_far', [((LW + 0.06, LW + 0.06, 0.05), (0, 0.0, PZ + 0.02), 'galvanised')])
    hanger('route_hanger_ladder', PZ - 0.009, LW, 0.0)
    ladder_rise('route_ladder_rise')
    busbar_feed('route_busbar_feed_a', 'accent_power')
    busbar_feed('route_busbar_feed_b', 'paint_light')
    sleeve('route_sleeve_tray', TZ, TW, TH)
    sleeve('route_sleeve_ladder', PZ - 0.02, LW, 0.1)
    tray_riser('route_riser_tray', 'tray_orange')
    ladder_riser('route_riser_ladder')


# ---------------- end caps (playtest 2026-12-05: "it looks like cut-off cables") ----------------
# A run that stops (a row end with no route on, or the open side of a route junction) gets a proper end: a moulded
# end cap on the fibre tray, a bolted end closure on each busbar and a closed end on the cable ladder with capped
# cable tails. Each comes as '_end' (the +X end of the segment of the last rack) and '_start' (its -X end).

def tray_end(name, tray_mat, y=TY, z=TZ, side=1, x=0.5, w=TW):
    """Moulded end cap over the end of a U-channel: a plate with a rolled rim, a strap round the bundle and a label."""
    reset(); o = []
    t = 0.012
    xe = side * (x + t / 2)
    o.append(box((t, w + 0.024, TH + 0.016), V((xe, y, z + (TH + 0.016) / 2 - 0.008)), tray_mat, 0.003))     # end plate
    o.append(cyl(0.011, w + 0.024, V((xe, y, z + TH + 0.006)), tray_mat, 10, (math.radians(90), 0, 0), 0))  # rolled rim
    for s in (-1, 1):                                                                                     # side tabs over the walls
        o.append(box((0.05, 0.006, TH * 0.8), V((side * (x - 0.02), y + s * (w / 2 + 0.006), z + TH * 0.45)), tray_mat, 0.002))
        o.append(cyl(0.006, 0.008, V((side * (x - 0.02), y + s * (w / 2 + 0.011), z + TH * 0.45)), 'dark_steel', 8, (math.radians(90), 0, 0), 0))
    # a Velcro strap round the bundle just before the cap, so the fibres look tied off, not cut
    o.append(box((0.03, w - 0.03, 0.05), V((side * (x - 0.07), y, z + 0.03)), 'fiber_jacket', 0.006))
    o.append(box((0.004, 0.08, 0.03), V((side * (x + t + 0.002), y, z + TH * 0.5)), 'label', 0.0))          # end label
    save(P(name), o)


def busbar_end(name, side=1):
    """End closure on both busbars (A and B): a cast end box with bolts, the feed colour and a warning label."""
    reset(); o = []
    W, H = 0.1, 0.13
    for y, stripe in ((BUS_A, 'accent_power'), (BUS_B, 'paint_light')):
        xe = side * (0.5 + 0.03)
        o.append(box((0.06, W + 0.026, H + 0.026), V((xe, y, BUS_Z)), 'paint_grey', 0.008))                # end box
        o.append(box((0.008, W - 0.01, H - 0.02), V((side * (0.5 + 0.064), y, BUS_Z)), 'paint_grey', 0.003))   # domed lid
        o.append(box((0.062, W + 0.03, 0.018), V((xe, y, BUS_Z + H / 2 - 0.004)), stripe, 0.002))        # feed colour band
        for by in (-0.035, 0.035):
            for bz in (-0.045, 0.035):
                o.append(cyl(0.007, 0.008, V((side * (0.5 + 0.069), y + by, BUS_Z + bz)), 'steel', 6, (0, math.radians(90), 0), 0))
        o.append(box((0.004, 0.035, 0.035), V((side * (0.5 + 0.069), y, BUS_Z - 0.005)), 'hazard', 0.0))   # warning triangle
    save(P(name), o)


def ladder_end(name, side=1):
    """Closed end of a cable ladder: an end rung, heat-shrink end caps over every cable and a cable tie."""
    reset(); o = []
    o.append(box((0.025, LW + 0.01, 0.018), V((side * (0.5 - 0.013), LY, LZ)), 'galvanised', 0))           # end rung
    for s in (-1, 1):                                                                                     # rail end caps
        o.append(box((0.012, 0.012, 0.085), V((side * 0.506, LY + s * LW / 2, LZ + 0.03)), 'rubber', 0.003))
    for dy, r in [(-0.12, 0.016), (-0.08, 0.016), (-0.04, 0.016), (0.0, 0.016), (0.05, 0.011), (0.085, 0.011), (0.12, 0.009)]:
        z0 = LZ + 0.009 + r
        o.append(cyl(r * 1.3, 0.04, V((side * 0.505, LY + dy, z0)), 'rubber', 10, (0, math.radians(90), 0), 0.004))   # heat-shrink cap
    o.append(box((0.008, 0.28, 0.05), V((side * 0.42, LY, LZ + 0.03)), 'rubber', 0.002))                  # cable tie
    save(P(name), o)


def build_caps():
    for side, tag in ((1, 'end'), (-1, 'start')):
        tray_end('cable_tray_fiber_' + tag, 'tray_orange', side=side)
        tray_end('cable_tray_mmr_' + tag, 'tray_yellow', y=0.0, z=2.6, side=side)
        busbar_end('busbar_' + tag, side)
        ladder_end('cable_ladder_' + tag, side)
    # the open side of a route junction (tray_node is TW + 0.04 square)
    tray_end('route_tray_cap', 'tray_orange', y=0.0, side=1, x=(TW + 0.04) / 2, w=TW + 0.04)


if __name__ == '__main__':
    build()
    build_routes()
    build_caps()
