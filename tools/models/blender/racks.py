"""Builds the customer rack cabinet and the cabling around the servers in it (own models, CC0 like the game).

    python3 tools/models/blender/racks.py game/assets/models/made

The rack is one 1 x 1 m cell: 0.985 m wide, 0.95 m deep and 2.1 m high, its origin at the centre of the floor, the
front facing -Y (+Z in Godot). The game draws the perforated doors (HallLook.Door) and the server faceplates
(World/ServerFill.cs, a shader) itself; this file builds what sits around them:

- rack_cabinet: frame posts, split side panels with lift handles, plinth with levelling feet, a roof with brush
  entries where the fibre waterfall and the power cords come in, 19-inch mounting rails (material rack_rail, the game
  draws the square holes), vertical finger cable managers at the front, two 0U PDUs at the back (A feed amber,
  B feed grey) with outlets and a display, their feed cords up to the roof, a bundle of patch cords at the back,
  door hinges and swing handles with a lock.
- server_cords_a / _b: the cords behind one server (two power cords to the PDUs with plugs, two or three network
  cords to the bundle), in two colour mixes. The game puts one on every live server close to the camera.
- switch_patch: short patch cords from the front ports of a top-of-rack switch into the left cable manager.
- blade_cords: the six power cords and uplinks behind a blade chassis.

Heights match ServerFill: U0 starts 0.11 m above the floor, one U is 44.5 mm, the faceplates sit at y = -0.445.
"""
import os, sys, math, random
sys.path.insert(0, os.path.dirname(__file__))
from kit import *
from mathutils import Vector as V

PALETTE.update({
    'rack_black': ((0.035, 0.038, 0.042, 1), 0.25, 0.55),
    'rack_rail': ((0.11, 0.115, 0.12, 1), 0.6, 0.45),
    'rack_frame': ((0.05, 0.053, 0.058, 1), 0.3, 0.5),
    'cord_black': ((0.025, 0.025, 0.028, 1), 0.0, 0.6),
    'cord_grey': ((0.2, 0.21, 0.22, 1), 0.0, 0.6),
    'patch_blue': ((0.1, 0.32, 0.75, 1), 0.0, 0.45),
    'patch_yellow': ((0.92, 0.75, 0.1, 1), 0.0, 0.45),
    'patch_grey': ((0.55, 0.57, 0.6, 1), 0.0, 0.5),
    'patch_red': ((0.75, 0.14, 0.12, 1), 0.0, 0.45),
    'patch_green': ((0.2, 0.62, 0.3, 1), 0.0, 0.45),
    'brush': ((0.02, 0.02, 0.022, 1), 0.0, 0.95),
})

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

W, D, H = 0.985, 0.95, 2.1
U, BOTTOM = 0.0445, 0.11
FRONT = -0.445          # faceplates
REAR = 0.36             # rear of the servers
RAIL_X = 0.405          # 19-inch rails, under the server ears
PDU_X, PDU_Y = 0.448, 0.405
BUNDLE_X, BUNDLE_Y = 0.385, 0.395
FIBRE_IN, POWER_IN = -0.12, 0.36   # where the cabling drops of WorldView.HallCabling come through the roof


def cord(points, r, m, n=2, segs=4):
    return tube_path(smooth([V(p) for p in points], n), r, m, segs)


def cabinet():
    reset(); o = []
    rnd = random.Random(7)
    # plinth and levelling feet
    o.append(box((W - 0.02, D - 0.02, 0.06), V((0, 0, 0.03)), 'rack_frame', 0))
    for sx in (-1, 1):
        for sy in (-1, 1):
            o.append(cyl(0.022, 0.012, V((sx * (W / 2 - 0.06), sy * (D / 2 - 0.06), 0.006)), 'dark_steel', 10, bevel=0))
    # corner posts
    for sx in (-1, 1):
        for sy in (-1, 1):
            o.append(box((0.03, 0.03, H - 0.06), V((sx * (W / 2 - 0.015), sy * (D / 2 - 0.015), 0.03 + (H - 0.06) / 2)), 'rack_frame', 0))
    # side panels: upper and lower half with a seam, a recessed lift handle on each, and a ground stud
    ph = (H - 0.1) / 2 - 0.002
    for sx in (-1, 1):
        x = sx * (W / 2 - 0.004)
        for k in range(2):
            zc = 0.06 + ph / 2 + k * (ph + 0.004)
            o.append(box((0.008, D - 0.05, ph), V((x, 0, zc)), 'rack_black', 0))
            o.append(box((0.004, 0.12, 0.03), V((x + sx * 0.003, 0, zc + ph * 0.3)), 'rack_frame', 0))
            o.append(box((0.002, 0.1, 0.012), V((x + sx * 0.005, 0, zc + ph * 0.3 + 0.004)), 'dark_steel', 0))
        o.append(cyl(0.006, 0.01, V((x + sx * 0.006, D / 2 - 0.08, 0.12)), 'copper', 8, (0, math.radians(90), 0), 0))
    # top frame rails front and back, roof panel with vent slots and brush entries for the cabling
    for sy in (-1, 1):
        o.append(box((W - 0.03, 0.03, 0.04), V((0, sy * (D / 2 - 0.015), H - 0.02)), 'rack_frame', 0))
    o.append(box((W - 0.03, D - 0.06, 0.012), V((0, 0, H - 0.006)), 'rack_black', 0))
    for k in range(9):
        o.append(box((0.09, 0.008, 0.002), V((-0.36 + k * 0.09, 0.14, H + 0.0005)), 'brush', 0))
        o.append(box((0.09, 0.008, 0.002), V((-0.36 + k * 0.09, 0.2, H + 0.0005)), 'brush', 0))
    for y, w in ((FIBRE_IN, 0.42), (POWER_IN, 0.5)):
        o.append(box((w + 0.02, 0.07, 0.006), V((0, y, H + 0.002)), 'rack_frame', 0))
        o.append(box((w, 0.05, 0.004), V((0, y, H + 0.005)), 'brush', 0))
    # 19-inch rails front and back (the game draws the square holes on rack_rail)
    for sx in (-1, 1):
        for y in (FRONT + 0.012, REAR + 0.02):
            o.append(box((0.03, 0.016, H - 0.18), V((sx * RAIL_X, y, 0.09 + (H - 0.18) / 2)), 'rack_rail', 0))
        # cross members tying the rails to the posts at top and bottom
        for z in (0.08, H - 0.08):
            o.append(box((0.07, D - 0.06, 0.02), V((sx * (RAIL_X + 0.045), 0, z)), 'rack_frame', 0))
    # vertical finger cable managers at the front, one finger every 2U, with patch cords running down the left one
    for sx in (-1, 1):
        x = sx * 0.456
        o.append(box((0.044, 0.012, H - 0.2), V((x, -0.39, 0.1 + (H - 0.2) / 2)), 'rack_frame', 0))
        for k in range(21):
            z = BOTTOM + (2 * k + 1) * U
            o.append(box((0.006, 0.075, 0.012), V((x - sx * 0.019, -0.43, z)), 'rack_frame', 0))
            o.append(box((0.006, 0.075, 0.012), V((x + sx * 0.019, -0.43, z)), 'rack_frame', 0))
    for i, m in enumerate(['patch_blue', 'patch_blue', 'patch_grey', 'patch_yellow', 'patch_blue', 'fiber_om4']):
        dx = -0.462 + (i % 3) * 0.01; dy = -0.425 + (i // 3) * 0.012
        o.append(cord([(dx, dy, H - 0.05), (dx + 0.002, dy, 1.4 - i * 0.05), (dx - 0.002, dy - 0.004, 0.6 + i * 0.07), (dx, dy, 0.16)], 0.0032, m))
    # 0U PDUs at the back: A feed amber, B feed grey; C13 outlets in groups, C19 outlets, breakers and a display
    for sx, stripe in ((-1, 'accent_power'), (1, 'paint_light')):
        x = sx * PDU_X
        z0, z1 = 0.16, 1.98
        o.append(box((0.05, 0.05, z1 - z0), V((x, PDU_Y, (z0 + z1) / 2)), 'paint_dark', 0))
        o.append(box((0.052, 0.006, 0.04), V((x, PDU_Y + 0.025, z1 - 0.04)), stripe, 0))
        o.append(box((0.03, 0.002, 0.02), V((x, PDU_Y + 0.0265, z1 - 0.1)), 'glow_power', 0))
        o.append(box((0.034, 0.003, 0.03), V((x, PDU_Y + 0.0255, z1 - 0.1)), 'screen', 0))
        for g in range(3):
            zb = z1 - 0.22 - g * 0.56
            o.append(box((0.02, 0.008, 0.05), V((x, PDU_Y + 0.028, zb)), 'paint_grey', 0))
            for k in range(8):
                o.append(box((0.026, 0.006, 0.022), V((x, PDU_Y + 0.027, zb - 0.06 - k * 0.042)), 'rubber', 0))
            o.append(box((0.03, 0.006, 0.03), V((x, PDU_Y + 0.027, zb - 0.43)), 'rubber', 0))
        # feed cord up to the roof entry
        o.append(cord([(x, PDU_Y, z1), (x, PDU_Y - 0.005, z1 + 0.06), (x * 0.8, POWER_IN, H - 0.04), (x * 0.75, POWER_IN, H + 0.01)],
                      0.009, 'cord_black', 3, 6))
    # patch cords from the top switches down the back, in a bundle with velcro wraps
    for i, m in enumerate(['patch_blue'] * 4 + ['patch_yellow', 'patch_grey', 'fiber_om4', 'patch_blue']):
        a = i * 2.39
        dx, dy = math.cos(a) * 0.012, math.sin(a) * 0.012
        o.append(cord([(BUNDLE_X + dx, BUNDLE_Y + dy, 1.96), (BUNDLE_X + dx * 1.1, BUNDLE_Y + dy, 1.3), (BUNDLE_X + dx, BUNDLE_Y + dy * 1.2, 0.7),
                       (BUNDLE_X + dx, BUNDLE_Y + dy, 0.2)], 0.0035, m))
    for k in range(6):
        o.append(cyl(0.021, 0.018, V((BUNDLE_X, BUNDLE_Y, 0.35 + k * 0.3)), 'rubber', 10, bevel=0))
    # door hinges (left at the front, right at the back seen from behind) and swing handles with a lock
    for side, y in ((-1, -0.488), (1, 0.475)):
        hx = -0.47 if side < 0 else 0.47
        for z in (0.3, 1.05, 1.8):
            o.append(cyl(0.008, 0.06, V((hx, y, z)), 'dark_steel', 8, bevel=0))
    save(P('rack_cabinet'), o)


def handle():
    """The swing handle with its lock on a door, centred on the door's surface (the game places one on every door)."""
    reset(); o = []
    o.append(box((0.04, 0.012, 0.2), V((0, -0.006, 0)), 'rack_frame', 0.004))
    o.append(box((0.024, 0.02, 0.15), V((0, -0.02, 0.01)), 'dark_steel', 0.006))
    o.append(cyl(0.008, 0.012, V((0, -0.012, -0.065)), 'steel', 10, (math.radians(90), 0, 0), 0))
    save(P('rack_handle'), o)


def server_cords(name, net_mats):
    """Cords behind one server (origin at the bottom of its unit): power to both PDUs, network to the bundle."""
    reset(); o = []
    z = U * 0.5
    for sx in (-1, 1):
        px = sx * 0.33
        o.append(box((0.02, 0.012, 0.016), V((px, REAR + 0.008, z)), 'rubber', 0))     # plug in the PSU
        o.append(cord([(px, REAR + 0.014, z), (px + sx * 0.02, REAR + 0.04, z - 0.01), (sx * (PDU_X - 0.03), PDU_Y + 0.045, z - 0.03),
                       (sx * PDU_X, PDU_Y + 0.035, z - 0.015)], 0.0035, 'cord_black'))
        o.append(box((0.016, 0.012, 0.014), V((sx * PDU_X, PDU_Y + 0.034, z - 0.015)), 'rubber', 0))  # plug in the PDU
    for i, m in enumerate(net_mats):
        nx = -0.02 + i * 0.03
        o.append(box((0.012, 0.012, 0.01), V((nx, REAR + 0.006, z + 0.005)), 'patch_grey', 0))
        o.append(cord([(nx, REAR + 0.012, z + 0.005), (nx + 0.02, REAR + 0.05, z - 0.004 - i * 0.003), (BUNDLE_X - 0.08, BUNDLE_Y + 0.01, z - 0.012),
                       (BUNDLE_X - 0.012, BUNDLE_Y, z + 0.02)], 0.0028, m))
    save(P(name), o)


def blade_cords():
    reset(); o = []
    for k in range(3):
        z = 0.035 + k * 0.012
        for sx in (-1, 1):
            px = sx * (0.12 + k * 0.1)
            o.append(box((0.02, 0.012, 0.016), V((px, REAR + 0.008, z)), 'rubber', 0))
            o.append(cord([(px, REAR + 0.014, z), (px, REAR + 0.045, z - 0.012), (sx * (PDU_X - 0.03), PDU_Y + 0.045, z - 0.02 + k * 0.03),
                           (sx * PDU_X, PDU_Y + 0.035, z + k * 0.04)], 0.0038, 'cord_black'))
    for i, m in enumerate(['fiber_om4', 'fiber_om4', 'patch_blue', 'patch_blue']):
        nx = -0.05 + i * 0.03; z = 0.22
        o.append(cord([(nx, REAR + 0.01, z), (nx + 0.03, REAR + 0.05, z - 0.01), (BUNDLE_X - 0.06, BUNDLE_Y + 0.01, z + 0.02),
                       (BUNDLE_X - 0.012, BUNDLE_Y, z + 0.06)], 0.0028, m))
    save(P('blade_cords'), o)


def switch_patch():
    """Patch cords from the front ports of a 1U switch (ports 6..60 cm across the 84 cm plate) into the left manager."""
    reset(); o = []
    rnd = random.Random(3)
    mats = ['patch_blue'] * 6 + ['patch_grey'] * 2 + ['patch_yellow', 'patch_red', 'patch_green']
    for col in range(24):
        for row in range(2):
            if rnd.random() < 0.3:
                continue
            px = -0.42 + (0.06 + (col + 0.5) * 0.0225) * 1.0
            pz = U * (0.25 + row * 0.5)
            m = rnd.choice(mats)
            o.append(box((0.011, 0.016, 0.008), V((px, FRONT - 0.008, pz)), 'patch_grey', 0))     # RJ45 boot
            drop = 0.012 + (24 - col) * 0.0008 + row * 0.004
            o.append(cord([(px, FRONT - 0.016, pz), (px - 0.004, FRONT - 0.03, pz - drop), (px * 0.5 - 0.23, -0.445 - 0.02 - row * 0.004, pz - drop - 0.006),
                           (-0.44, -0.43, pz - 0.01 - row * 0.004)], 0.0024, m))
    save(P('switch_patch'), o)


def build():
    cabinet()
    handle()
    server_cords('server_cords_a', ['patch_blue', 'patch_blue'])
    server_cords('server_cords_b', ['patch_yellow', 'fiber_om4', 'patch_grey'])
    blade_cords()
    switch_patch()


if __name__ == '__main__':
    build()
