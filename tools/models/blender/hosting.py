"""Builds the furniture of the own hosting company (hosting phase C): burn-in shelf, DDoS scrubber, gong and hosting wall.

    python3 tools/models/blender/hosting.py game/assets/models/made

Own models, CC0 like the game. Models face -Y in Blender (+Z, the front, in Godot) and are centred on their footprint:

- burnin_rack (2 x 1 cells): a steel shelving unit with four shelves of three servers each on a 48-hour burn-in test.
  Every server has a test LED with the material led_burnin; its U coordinate is the slot's turn (0..1), so the game's
  shader (World/Leds.cs) turns them from red to green one by one. Power strip, cords, a test switch with port LEDs, a
  clipboard with the test sheet and a box of spare drives.
- ddos_scrubber (1 x 1): a dark appliance cabinet with a glass door: two 2U scrubbing appliances with orange port LEDs,
  a mitigation controller with a small screen, fibre patching in the brand orange and a red "under attack" beacon.
- gong (1 x 1): a dark wooden frame with a brass gong hanging from two cords and a mallet on a hook. The disc is a
  separate model (gong_disc, origin at the hanging point) so the game can swing it when it is struck.
- hosting_wall (3 x 1): the hosting NOC wall: a 4 x 2 video wall (traffic map, node status, ticket queue), a status
  ticker, a row of uptime lamps and a cyan brand trim, on a low cabinet.
"""
import os, sys, math, random
sys.path.insert(0, os.path.dirname(__file__))
from kit import *
from mathutils import Vector as V
import control
from control import screen, video_wall

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

PALETTE.update({
    'brass': ((0.78, 0.58, 0.26, 1), 0.95, 0.32),
    'brass_dark': ((0.45, 0.32, 0.14, 1), 0.9, 0.45),
    'wood_frame': ((0.22, 0.13, 0.08, 1), 0.0, 0.55),
    'rope_red': ((0.62, 0.12, 0.1, 1), 0.0, 0.8),
    'paper': ((0.93, 0.92, 0.88, 1), 0.0, 0.85),
    'cardboard': ((0.62, 0.47, 0.3, 1), 0.0, 0.85),
    'led_burnin': ((1.0, 0.25, 0.2, 1), 0.0, 0.4),
})


def uv_led(size, loc, m, u, v):
    """A small LED whose UVs carry its slot (u) and a random value (v) for the shader."""
    ob = box(size, loc, m, 0)
    uv = ob.data.uv_layers.active or ob.data.uv_layers.new()
    for d in uv.data:
        d.uv = (u, v)
    return ob


def burn_server(o, x, y, z, w, units, colour, slot, rnd):
    """A server lying on a shelf, front at -Y: chassis, front bezel with drive slots, the test LED and two cords at the back."""
    h = 0.0445 * units - 0.003
    d = 0.66
    o.append(box((w, d, h), V((x, y, z + h / 2)), colour, 0.004))
    front = y - d / 2
    o.append(box((w - 0.02, 0.008, h - 0.008), V((x, front - 0.004, z + h / 2)), 'paint_dark', 0.002))
    bays = 8 if units == 1 else 4
    for i in range(bays):
        bx = x - w / 2 + 0.03 + i * (w * 0.62 / bays)
        o.append(box((w * 0.62 / bays - 0.006, 0.004, h * 0.6), V((bx + w * 0.31 / bays, front - 0.01, z + h / 2)), 'rubber', 0))
    o.append(uv_led((0.012, 0.006, 0.008), V((x + w / 2 - 0.04, front - 0.011, z + h * 0.6)), 'led_burnin', slot, rnd.random()))
    o.append(led((0.008, 0.006, 0.006), V((x + w / 2 - 0.065, front - 0.011, z + h * 0.6)), 'led_port', rnd))
    # a numbered test tag hanging off the front
    o.append(box((0.05, 0.002, 0.03), V((x - w / 2 + 0.06, front - 0.014, z - 0.012)), 'paper', 0))
    # power and network cords from the back, down to the strip on the post
    back = y + d / 2
    tube_path([V((x + 0.1, back, z + h / 2)), V((x + 0.12, back + 0.05, z + h / 2 - 0.02)), V((x + 0.2, back + 0.06, z - 0.03))], 0.004, 'cable_dark', 6)
    tube_path([V((x - 0.1, back, z + h / 2)), V((x - 0.08, back + 0.06, z + h / 2 + 0.03)), V((x + 0.4, back + 0.07, z + 0.12))], 0.003, 'fiber_om4', 6)


def burnin_rack():
    reset(); o = []
    rnd = random.Random(48)
    W, D, H = 1.9, 0.78, 1.95
    shelves = (0.08, 0.55, 1.02, 1.49)
    # four corner posts with bolt holes and feet, cross braces at the back and the sides
    for sx in (-1, 1):
        for sy in (-1, 1):
            o.append(box((0.04, 0.04, H), V((sx * (W / 2 - 0.02), sy * (D / 2 - 0.02), H / 2)), 'galvanised', 0.004))
            o.append(box((0.07, 0.07, 0.012), V((sx * (W / 2 - 0.02), sy * (D / 2 - 0.02), 0.006)), 'rubber', 0.002))
    for z in shelves + (H - 0.02,):
        o.append(box((W, D, 0.018), V((0, 0, z)), 'galvanised', 0.004))
        o.append(box((W, 0.03, 0.04), V((0, -D / 2 + 0.015, z - 0.01)), 'hazard' if z == shelves[0] else 'dark_steel', 0.004))
    for sx in (-1, 1):
        o.append(box((0.012, D - 0.06, 0.012), V((sx * (W / 2 - 0.02), 0, H * 0.5)), 'dark_steel', 0.002, (math.radians(38), 0, 0)))
    o.append(box((W - 0.06, 0.012, 0.012), V((0, D / 2 - 0.02, H * 0.5)), 'dark_steel', 0.002, (0, math.radians(26), 0)))
    # three servers per shelf (12 test slots); the order they pass the test goes round the shelf
    colours = ('paint_dark', 'steel', 'paint_grey', 'paint_dark')
    slot = 0
    order = list(range(12)); rnd.shuffle(order)
    for si, z in enumerate(shelves):
        for i in range(3):
            x = -W / 2 + 0.33 + i * 0.62
            units = 1 if (si + i) % 3 else 2
            burn_server(o, x, -0.02, z + 0.009, 0.46, units, colours[(si + i) % 4], (order[slot] + 0.5) / 12, rnd)
            slot += 1
        # a power strip along the back of each shelf
        o.append(box((W - 0.2, 0.05, 0.045), V((0, D / 2 - 0.05, z + 0.035)), 'paint_dark', 0.006))
        for k in range(10):
            o.append(box((0.03, 0.004, 0.02), V((-W / 2 + 0.2 + k * 0.17, D / 2 - 0.076, z + 0.035)), 'rubber', 0))
        o.append(box((0.012, 0.004, 0.008), V((W / 2 - 0.16, D / 2 - 0.077, z + 0.04)), 'glow_power', 0))
    # on top: the test switch with its port LEDs, a clipboard with the test sheet and a box of spare drives
    top = H
    o.append(box((0.44, 0.3, 0.045), V((-0.6, 0.05, top + 0.022)), 'paint_dark', 0.004))
    for k in range(12):
        o.append(led((0.008, 0.004, 0.006), V((-0.78 + k * 0.03, -0.102, top + 0.03)), 'led_port', rnd))
    o.append(box((0.24, 0.33, 0.006), V((0.1, -0.1, top + 0.003)), 'cardboard', 0.002, (0, 0, math.radians(8))))
    o.append(box((0.21, 0.28, 0.002), V((0.1, -0.11, top + 0.0075)), 'paper', 0, (0, 0, math.radians(8))))
    for k in range(6):
        o.append(box((0.15, 0.004, 0.0006), V((0.1 + 0.01 * k * 0.15, -0.2 + k * 0.035, top + 0.009)), 'paint_dark', 0, (0, 0, math.radians(8))))
    o.append(box((0.32, 0.22, 0.14), V((0.65, 0.0, top + 0.07)), 'cardboard', 0.004))
    o.append(box((0.33, 0.012, 0.02), V((0.65, -0.11, top + 0.13)), 'paint_white', 0))
    # a printed sign on the front edge: BURN-IN 48H (amber band)
    o.append(box((0.5, 0.006, 0.07), V((0.0, -D / 2 - 0.004, H - 0.06)), 'accent_power', 0.002))
    save(P('burnin_rack'), o)


def ddos_scrubber():
    reset(); o = []
    rnd = random.Random(80)
    W, D, H = 0.8, 0.95, 2.05
    o.append(box((W, D, H), V((0, 0, H / 2)), 'rack_black' if 'rack_black' in PALETTE else 'paint_dark', 0.01))
    o.append(box((W - 0.08, 0.01, H - 0.2), V((0, -D / 2 - 0.004, H / 2 + 0.02)), 'glass', 0.004))           # glass door
    o.append(box((0.02, 0.03, 0.3), V((W / 2 - 0.06, -D / 2 - 0.02, 1.1)), 'steel', 0.006))                  # handle
    y = -D / 2 + 0.06
    # two 2U scrubbing appliances with orange fibre ports and a status panel
    for k, z in enumerate((1.15, 1.32)):
        o.append(box((0.6, 0.06, 0.085), V((0, y, z)), 'paint_grey', 0.004))
        o.append(box((0.6, 0.004, 0.012), V((0, y - 0.032, z + 0.03)), 'glow_fiber', 0))
        for p in range(12):
            o.append(box((0.016, 0.006, 0.012), V((-0.24 + p * 0.022, y - 0.033, z - 0.01)), 'rubber', 0))
            o.append(led((0.005, 0.004, 0.004), V((-0.24 + p * 0.022, y - 0.036, z - 0.025)), 'led_port_amber' if p % 3 else 'led_port', rnd))
        o.append(box((0.1, 0.004, 0.05), V((0.22, y - 0.033, z - 0.005)), 'screen', 0))
    # the mitigation controller with a little screen showing the attack graph
    o.append(box((0.6, 0.06, 0.04), V((0, y, 0.98)), 'paint_dark', 0.004))
    o.append(screen(0.18, 0.03, V((-0.15, y - 0.032, 0.98)), 'dash'))
    o.append(led((0.006, 0.004, 0.006), V((0.2, y - 0.033, 0.98)), 'led_status', rnd))
    # orange fibre patch cords looping down into the side manager
    for p in range(6):
        x0 = -0.24 + p * 0.022 * 2
        tube_path([V((x0, y - 0.04, 1.14)), V((x0, y - 0.09, 1.0)), V((0.33, y - 0.06, 0.9)), V((0.34, y, 0.4))], 0.003, 'fiber', 6)
    o.append(box((0.04, 0.08, 1.5), V((0.34, y, 0.95)), 'paint_dark', 0.004))
    # blanks below, a label on top and the attack beacon (lights up red when an attack is being cleaned)
    for z in (0.35, 0.55, 0.75):
        o.append(box((0.6, 0.03, 0.17), V((0, y, z)), 'paint_dark', 0.004))
    o.append(box((0.34, 0.004, 0.06), V((0, -D / 2 - 0.01, H - 0.12)), 'accent_power', 0.002))
    o.append(cyl(0.05, 0.03, V((0, 0, H + 0.015)), 'paint_dark', 16))
    o.append(cyl(0.04, 0.08, V((0, 0, H + 0.07)), 'glow_alert', 16, bevel=0.01))
    save(P('ddos_scrubber'), o)


def gong():
    reset(); o = []
    # a frame of two dark wooden posts on wide feet and a crossbar with brass caps
    H, half = 1.75, 0.42
    for s in (-1, 1):
        o.append(box((0.07, 0.07, H), V((s * half, 0, H / 2)), 'wood_frame', 0.012))
        o.append(box((0.1, 0.62, 0.07), V((s * half, 0, 0.035)), 'wood_frame', 0.015))
        o.append(cyl(0.03, 0.03, V((s * half, 0, H + 0.015)), 'brass', 12))
    o.append(box((2 * half + 0.16, 0.08, 0.08), V((0, 0, H - 0.04)), 'wood_frame', 0.015))
    for s in (-1, 1):
        o.append(cyl(0.028, 0.06, V((s * (half + 0.11), 0, H - 0.04)), 'brass', 12, (0, math.radians(90), 0)))
    # the mallet on a brass hook on the right post
    o.append(cyl(0.01, 0.05, V((half + 0.05, -0.02, 1.2)), 'brass', 8, (0, math.radians(90), 0)))
    o.append(cyl(0.012, 0.42, V((half + 0.07, -0.02, 1.0)), 'wood', 8))
    o.append(cyl(0.05, 0.08, V((half + 0.07, -0.02, 0.76)), 'rope_red', 16, (0, math.radians(90), 0), 0.02))
    # a small brass plaque on the foot: "BIG DEAL"
    o.append(box((0.16, 0.006, 0.05), V((0, -0.31, 0.06)), 'brass', 0.002))
    save(P('gong'), o)
    # the disc on its own, origin at the hanging point under the crossbar (the game swings it about X)
    reset(); o = []
    o.append(cyl(0.3, 0.025, V((0, 0, -0.42)), 'brass', 48, (math.radians(90), 0, 0), 0.01))
    o.append(torus(0.3, 0.014, V((0, 0, -0.42)), 'brass_dark', (math.radians(90), 0, 0), 48, 8))
    o.append(cyl(0.08, 0.03, V((0, -0.006, -0.42)), 'brass_dark', 32, (math.radians(90), 0, 0), 0.01))
    for s in (-1, 1):
        o.append(cyl(0.005, 0.15, V((s * 0.12, 0, -0.06)), 'rope_red', 6, (0, s * math.radians(-30), 0), 0))
    save(P('gong_disc'), o)


def hosting_wall():
    reset(); o = []; control._screen_no[0] = 0
    rnd = random.Random(10)
    y = 0.3
    o.append(box((2.92, 0.3, 0.62), V((0, y, 0.31)), 'paint_dark', 0.01))
    o += louvres(0.6, 0.25, V((-0.9, y - 0.155, 0.3)), '-Y', 6)
    o += louvres(0.6, 0.25, V((0.9, y - 0.155, 0.3)), '-Y', 6)
    base = 0.72
    W, H = video_wall(o, 4, 2, 0.68, 0.385, base, y, ['dash', 'map', 'map', 'log', 'log', 'map', 'map', 'dash'])
    # status ticker above, and a row of uptime lamps (one per node rack) on the cabinet
    o.append(box((W, 0.04, 0.09), V((0, y - 0.01, base + H + 0.08)), 'paint_dark', 0.006))
    o.append(screen(W - 0.04, 0.06, V((0, y - 0.032, base + H + 0.08)), 'log'))
    for k in range(16):
        o.append(led((0.03, 0.006, 0.012), V((-0.6 + k * 0.08, y - 0.155, 0.56)), 'led_status' if k != 11 else 'led_port_amber', rnd))
    o.append(box((W + 0.06, 0.012, 0.02), V((0, y - 0.05, base - 0.04)), 'glow_cooling', 0))
    o.append(box((W + 0.06, 0.012, 0.02), V((0, y - 0.05, base + H + 0.14)), 'glow_cooling', 0))
    save(P('hosting_wall'), o)


if __name__ == '__main__':
    burnin_rack(); ddos_scrubber(); gong(); hosting_wall()
