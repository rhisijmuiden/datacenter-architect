"""Builds the game's datacenter equipment and street furniture as .glb files (own models, CC0 like the game).

    python3 tools/models/blender/infra.py game/assets/models/made

Each model fills its footprint in the game (1 cell = 1 m), stands on the origin and faces -Y in Blender (+Z, the
front, in Godot). Fan rotors are separate nodes named Fan* so the game can spin them. Materials named glow_* and
lamp become the game's glowing brand colours. Transformers, switchgear, UPSs and batteries are built by power.py.
"""
import os, sys, math, random
sys.path.insert(0, os.path.dirname(__file__))
import kit
from kit import *
from mathutils import Vector as V

# fence infill sheets: the game swaps these for wire-pattern shaders (World/FenceLook.cs)
kit.PALETTE.update({
    'chainlink': ((0.66, 0.68, 0.68, 1), 0.7, 0.5),
    'weldmesh': ((0.24, 0.36, 0.3, 1), 0.1, 0.5),
})

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')


def generator():
    """A 1 MW standby diesel genset in a 20 ft sound-attenuated container (6.06 x 2.44 m) on a double-walled base tank.

    Footprint 6 x 3 cells. Front (-Y): three access doors (the middle one carries the control panel window with an
    emergency stop), warning signs, the fuel fill box on the tank. -X end: container double doors with lock rods and
    air intake louvres. +X end: the radiator discharge grille. Back (+Y): intake louvres and the power cable gland box
    with thick cables down into the ground (the game draws the cable trench to the building). Roof: two silencers that
    turn up into two exhaust stacks with rain flaps; the game puts the smoke on WorldView.GeneratorStacks:
    Blender (1.55, -0.5) and (1.55, 0.5), top at z = 5.26.
    """
    reset(); o = []
    L, D = 6.06, 2.44
    T0, T1 = 0.06, 0.6                                                                     # base tank
    E0, H = T1 + 0.02, 2.59                                                                 # container
    E1 = E0 + H
    hx, hy = L / 2, D / 2
    # ---- base tank: feet, ribs, fill box, level gauge, vent, drain ----
    for x in (-2.6, -0.9, 0.9, 2.6):
        o.append(box((0.25, D + 0.04, T0), V((x, 0, T0 / 2)), 'dark_steel', 0.01))
    o.append(box((L, D, T1 - T0), V((0, 0, (T0 + T1) / 2)), 'paint_dark', 0.03, segs=3))
    for x in [-2.5 + k * 0.625 for k in range(9)]:
        for y in (-1, 1):
            o.append(box((0.05, 0.03, T1 - T0 - 0.08), V((x, y * (hy + 0.01), (T0 + T1) / 2)), 'paint_dark', 0.008))
    o.append(box((0.5, 0.2, 0.34), V((-2.2, -hy - 0.1, 0.34)), 'paint_dark', 0.02))       # lockable fill box
    o.append(box((0.48, 0.02, 0.06), V((-2.2, -hy - 0.205, 0.47)), 'hazard', 0.004))
    o.append(box((0.34, 0.012, 0.09), V((-2.2, -hy - 0.205, 0.31)), 'label', 0.002))      # "DIESEL"
    o.append(cyl(0.07, 0.03, V((-1.4, -hy - 0.015, 0.34)), 'steel', 16, (math.radians(90), 0, 0)))  # level gauge
    o.append(cyl(0.052, 0.034, V((-1.4, -hy - 0.02, 0.34)), 'screen', 16, (math.radians(90), 0, 0)))
    o.append(box((0.008, 0.004, 0.04), V((-1.39, -hy - 0.04, 0.35)), 'red_paint', 0, (0, math.radians(30), 0)))
    o.append(tube_path([V((-hx + 0.1, hy - 0.1, T1)), V((-hx - 0.06, hy - 0.1, T1 + 0.1)), V((-hx - 0.06, hy - 0.1, E1 - 0.1))], 0.024, 'galvanised', 8))
    o.append(cyl(0.055, 0.05, V((-hx - 0.06, hy - 0.1, E1 - 0.06)), 'dark_steel', 12, r2=0.02))  # vent with mushroom cap
    # ---- container: frame, corner castings, corrugated walls, roof ----
    o.append(box((L, D, H), V((0, 0, E0 + H / 2)), 'paint_light', 0.03, segs=2))
    for x in (-hx + 0.09, hx - 0.09):
        for y in (-hy + 0.09, hy - 0.09):
            o.append(box((0.18, 0.18, H + 0.02), V((x, y, E0 + H / 2)), 'paint_white', 0.01))  # corner posts
            for z in (E0 + 0.06, E1 - 0.06):
                o.append(box((0.19, 0.19, 0.13), V((x, y, z)), 'dark_steel', 0.01))            # corner castings
    for y in (-1, 1):
        for z in (E0 + 0.08, E1 - 0.08):
            o.append(box((L - 0.3, 0.06, 0.16), V((0, y * (hy + 0.02), z)), 'paint_white', 0.01))  # top and bottom rails
        for k in range(19):
            x = -hx + 0.32 + k * 0.3
            o.append(box((0.13, 0.04, H - 0.32), V((x, y * (hy + 0.015), E0 + H / 2)), 'paint_light', 0.01))  # corrugation
    o.append(box((L - 0.2, D - 0.2, 0.04), V((0, 0, E1 + 0.02)), 'paint_white', 0.01))
    for k in range(9):
        o.append(box((0.1, D - 0.3, 0.025), V((-hx + 0.5 + k * 0.62, 0, E1 + 0.045)), 'paint_white', 0.005))  # roof bows
    o.append(box((L + 0.02, D + 0.06, 0.16), V((0, 0, E0 + H * 0.86)), 'accent_power', 0.01))  # amber band
    # ---- front (-Y): three access doors, control panel window, signs ----
    fy = -hy - 0.04
    for i, x in enumerate((-1.55, -0.35, 0.85)):
        o.append(box((0.92, 0.035, 2.0), V((x, fy - 0.005, E0 + 1.1)), 'paint_white', 0.012))
        o.append(box((0.006, 0.014, 2.02), V((x + 0.465, fy - 0.02, E0 + 1.1)), 'paint_dark', 0))
        o.append(box((0.05, 0.03, 0.22), V((x + 0.36, fy - 0.035, E0 + 1.05)), 'dark_steel', 0.008))
        o.append(box((0.12, 0.035, 0.025), V((x + 0.36, fy - 0.055, E0 + 1.1)), 'steel', 0.006))
        o.append(cyl(0.012, 0.02, V((x + 0.36, fy - 0.055, E0 + 0.99)), 'steel', 10, (math.radians(90), 0, 0)))
        for z in (0.3, 1.1, 1.9):
            o.append(cyl(0.017, 0.11, V((x - 0.44, fy - 0.03, E0 + z)), 'dark_steel', 8))
        if i != 1:
            o += louvres(0.62, 0.5, V((x, fy - 0.03, E0 + 0.5)), '-Y', m='paint_grey')
    cx, cz = -0.35, E0 + 1.4
    o.append(box((0.58, 0.03, 0.46), V((cx, fy - 0.03, cz)), 'paint_dark', 0.01))
    o.append(box((0.52, 0.02, 0.4), V((cx, fy - 0.04, cz)), 'glass', 0.005))
    o.append(box((0.2, 0.01, 0.13), V((cx - 0.08, fy - 0.045, cz + 0.06)), 'screen', 0.003))
    o.append(box((0.17, 0.006, 0.09), V((cx - 0.08, fy - 0.051, cz + 0.06)), 'glow_cooling', 0))
    for k, m in enumerate(('glow_ok', 'glow_power', 'glow_alert')):
        o.append(cyl(0.012, 0.012, V((cx + 0.1 + k * 0.045, fy - 0.05, cz + 0.11)), m, 10, (math.radians(90), 0, 0), 0))
    for k in range(4):
        o.append(cyl(0.016, 0.012, V((cx - 0.15 + k * 0.05, fy - 0.05, cz - 0.1)), 'paint_grey', 10, (math.radians(90), 0, 0), 0))
    o.append(box((0.18, 0.012, 0.18), V((cx + 0.42, fy - 0.035, cz - 0.05)), 'hazard', 0.004))
    o.append(cyl(0.05, 0.05, V((cx + 0.42, fy - 0.065, cz - 0.05)), 'red_paint', 16, (math.radians(90), 0, 0), 0.01))
    o.append(cyl(0.03, 0.03, V((cx + 0.42, fy - 0.045, cz - 0.05)), 'dark_steel', 12, (math.radians(90), 0, 0), 0))
    # signs between the doors: yellow triangle (electricity), blue circle (hearing protection), red circle (no smoking),
    # yellow "starts automatically" plate and the nameplate
    sy = fy - 0.025
    for sx in (-0.95, 0.25):
        o.append(cyl(0.15, 0.008, V((sx, sy, E0 + 1.95)), 'paint_dark', 3, (math.radians(90), 0, math.radians(90)), 0))
        o.append(cyl(0.12, 0.006, V((sx, sy - 0.004, E0 + 1.945)), 'hazard', 3, (math.radians(90), 0, math.radians(90)), 0))
        o.append(box((0.02, 0.004, 0.08), V((sx, sy - 0.008, E0 + 1.95)), 'paint_dark', 0, (0, math.radians(-25), 0)))
    o.append(cyl(0.085, 0.008, V((-0.95, sy, E0 + 1.6)), 'sign_blue', 24, (math.radians(90), 0, 0), 0))
    o.append(torus(0.045, 0.009, V((-0.95, sy - 0.006, E0 + 1.61)), 'label', (math.radians(90), 0, 0), 16, 4))
    o.append(cyl(0.085, 0.008, V((0.25, sy, E0 + 1.6)), 'label', 24, (math.radians(90), 0, 0), 0))
    o.append(torus(0.075, 0.012, V((0.25, sy - 0.006, E0 + 1.6)), 'red_paint', (math.radians(90), 0, 0), 24, 4))
    o.append(box((0.11, 0.004, 0.018), V((0.25, sy - 0.008, E0 + 1.6)), 'red_paint', 0, (0, math.radians(45), 0)))
    o.append(box((0.42, 0.008, 0.14), V((1.75, sy, E0 + 1.7)), 'hazard', 0.003))
    o.append(box((0.36, 0.004, 0.022), V((1.75, sy - 0.006, E0 + 1.72)), 'paint_dark', 0))
    o.append(box((0.26, 0.004, 0.016), V((1.75, sy - 0.006, E0 + 1.67)), 'paint_dark', 0))
    o.append(box((0.3, 0.008, 0.18), V((1.75, sy, E0 + 1.35)), 'steel', 0.003))
    # ---- -X end: container double doors with lock rods, intake louvres in the doors ----
    ex = -hx - 0.03
    for y in (-0.55, 0.55):
        o.append(box((0.03, 1.05, H - 0.3), V((ex, y, E0 + H / 2)), 'paint_light', 0.01))
        o += louvres(0.8, 1.0, V((ex - 0.02, y, E0 + 1.5)), '-X')
        for k in (-0.3, 0.3):
            o.append(cyl(0.022, H - 0.25, V((ex - 0.05, y + k, E0 + H / 2)), 'galvanised', 10))
            o.append(box((0.04, 0.05, 0.16), V((ex - 0.06, y + k, E0 + 0.9)), 'dark_steel', 0.006))
            o.append(box((0.03, 0.14, 0.03), V((ex - 0.09, y + k + 0.05, E0 + 0.9)), 'steel', 0.005))
    o.append(box((0.03, 0.02, H - 0.3), V((ex - 0.01, 0, E0 + H / 2)), 'paint_dark', 0))
    # battery charger box with conduit on the back corner
    o.append(box((0.5, 0.16, 0.4), V((-2.3, hy + 0.12, E0 + 0.5)), 'paint_grey', 0.015))
    o.append(box((0.06, 0.01, 0.03), V((-2.15, hy + 0.205, E0 + 0.6)), 'glow_ok', 0))
    # ---- +X end: radiator discharge grille in a frame, the core behind it ----
    gx = hx + 0.02
    o.append(box((0.04, 2.0, 2.0), V((gx, 0, E0 + 1.3)), 'dark_steel', 0.01))
    o.append(box((0.02, 1.9, 1.9), V((gx - 0.01, 0, E0 + 1.3)), 'coil', 0))
    for k in range(20):
        o.append(box((0.06, 1.92, 0.04), V((gx + 0.03, 0, E0 + 0.4 + k * 0.095)), 'paint_grey', 0.004, (0, math.radians(-30), 0)))
    for y in (-1.02, 1.02):
        o.append(box((0.08, 0.06, 2.08), V((gx + 0.03, y, E0 + 1.3)), 'paint_white', 0.01))
    # ---- back (+Y): intake louvres, power cable gland box and the main cables down into the ground ----
    by = hy + 0.04
    for x in (-1.2, 0.1):
        o += louvres(1.0, 0.9, V((x, by, E0 + 1.5)), '+Y')
    cbx = 1.9
    o.append(box((0.8, 0.22, 0.6), V((cbx, by + 0.11, E0 + 0.5)), 'paint_grey', 0.015))
    o.append(box((0.7, 0.01, 0.07), V((cbx, by + 0.225, E0 + 0.7)), 'accent_power', 0))
    o.append(box((0.16, 0.008, 0.14), V((cbx + 0.25, by + 0.228, E0 + 0.5)), 'hazard', 0))
    for k in range(6):
        x = cbx - 0.3 + k * 0.12
        o.append(cyl(0.038, 0.05, V((x, by + 0.13, E0 + 0.18)), 'dark_steel', 10))
        o.append(tube_path(smooth([V((x, by + 0.13, E0 + 0.16)), V((x, by + 0.2, 0.42)), V((x, by + 0.36, 0.12)), V((x, by + 0.52, -0.06))], 3), 0.036, 'cable_dark', 10))
    o.append(box((0.9, 0.2, 0.03), V((cbx, by + 0.5, 0.008)), 'concrete', 0.01))          # trench mouth
    o.append(tube_path([V((cbx - 0.45, by + 0.02, E0 + 0.1)), V((cbx - 0.47, by + 0.14, 0.25)), V((cbx - 0.49, by + 0.25, 0.02))], 0.012, 'copper', 6))
    # ---- roof: lifting points, hatch, two silencers on saddles, bellows, stacks with heat bands and rain flaps ----
    o.append(box((0.8, 0.7, 0.06), V((-1.8, 0, E1 + 0.06)), 'paint_light', 0.01))
    o.append(tube_path([V((-2.2, -0.35, E1 + 0.04)), V((-2.2, -0.35, E1 + 0.9)), V((-1.4, -0.35, E1 + 0.9)), V((-1.4, -0.35, E1 + 0.04))], 0.02, 'hazard', 6))
    for sy2 in (-0.5, 0.5):
        for x in (-0.3, 0.8):
            o.append(box((0.08, 0.4, 0.24), V((x, sy2, E1 + 0.12)), 'dark_steel', 0.01))
        o.append(cyl(0.26, 1.7, V((0.25, sy2, E1 + 0.46)), 'galvanised', 24, (0, math.radians(90), 0), 0.02))
        for x in (-0.6, 1.1):
            o.append(cyl(0.265, 0.04, V((x, sy2, E1 + 0.46)), 'dark_steel', 24, (0, math.radians(90), 0), 0))
        o.append(tube_path(smooth([V((1.1, sy2, E1 + 0.46)), V((1.45, sy2, E1 + 0.5)), V((1.55, sy2, E1 + 0.8))], 3), 0.13, 'steel', 14))
        o.append(cyl(0.135, 0.24, V((1.55, sy2, E1 + 0.95)), 'dark_steel', 16))          # bellows
        for k in range(4):
            o.append(torus(0.135, 0.014, V((1.55, sy2, E1 + 0.86 + k * 0.06)), 'dark_steel', (0, 0, 0), 16, 4))
        o.append(cyl(0.13, 1.0, V((1.55, sy2, E1 + 1.55)), 'steel', 16))                 # stack
        o.append(cyl(0.15, 0.06, V((1.55, sy2, E1 + 1.25)), 'dark_steel', 16))           # heat band
        o.append(cyl(0.134, 0.22, V((1.55, sy2, E1 + 1.95)), 'soot', 16))               # sooted top
        o.append(cyl(0.14, 0.02, V((1.55, sy2 - 0.04, E1 + 2.1)), 'dark_steel', 16, (math.radians(-35), 0, 0), 0))  # rain flap, open
        o.append(tube_path([V((1.55, sy2, E1 + 1.6)), V((2.6, sy2 * 1.6, E1 + 0.05))], 0.012, 'galvanised', 6))  # stay
    for x in (-hx + 0.09, hx - 0.09):
        for y in (-hy + 0.09, hy - 0.09):
            o.append(torus(0.06, 0.015, V((x, y, E1 + 0.12)), 'dark_steel', (math.radians(90), 0, 0), 12, 6))
    save(P('generator'), o)


def warning_sign(o, loc, size=0.08):
    """Yellow 'high voltage' triangle: a yellow plate with a black border and a lightning stroke."""
    o.append(box((size, 0.004, size * 0.87), loc, 'paint_dark', 0))
    o.append(box((size * 0.86, 0.004, size * 0.74), loc + V((0, -0.002, 0)), 'hazard', 0))
    o.append(box((size * 0.1, 0.004, size * 0.5), loc + V((0, -0.004, 0)), 'paint_dark', 0, (0, math.radians(25), 0)))


def breaker_row(o, x0, y, z, count, rnd, labels=True):
    """A DIN rail of modular breakers: white bodies with dark toggles (a few tripped down), a label strip above."""
    for k in range(count):
        x = x0 + k * 0.036
        o.append(box((0.034, 0.03, 0.085), V((x, y, z)), 'paint_white', 0.002))
        up = rnd.random() > 0.08
        o.append(box((0.012, 0.022, 0.022), V((x, y - 0.02, z + (0.012 if up else -0.012))), 'paint_dark' if k % 4 else 'red_paint', 0))
        o.append(box((0.026, 0.002, 0.012), V((x, y - 0.016, z - 0.03)), 'label', 0))
    if labels:
        o.append(box((count * 0.036, 0.003, 0.014), V((x0 + (count - 1) * 0.018, y - 0.012, z + 0.058)), 'label', 0))


def pdu():
    """Floor PDU: a cabinet with a glass inspection door over four rails of breakers, a power meter with readings,
    indicator lamps, a locking handle, vents, warning signs, a rating plate and cables in through the top."""
    reset(); o = []
    rnd = random.Random('pdu')
    W, D, H = 0.9, 0.85, 1.9
    f = -D / 2
    o.append(box((W, D, 0.1), V((0, 0, 0.05)), 'paint_dark', 0.01))                              # plinth
    o.append(box((W, D, H - 0.1), V((0, 0, 0.1 + (H - 0.1) / 2)), 'paint_light', 0.02))           # body
    o.append(box((W - 0.06, 0.02, H - 0.2), V((0, f - 0.005, 0.1 + (H - 0.1) / 2)), 'paint_white', 0.008))   # door
    # breaker field behind a smoked window
    o.append(box((0.56, 0.012, 0.72), V((-0.04, f - 0.012, 1.08)), 'paint_dark', 0.004))
    for r in range(4):
        breaker_row(o, -0.29, f - 0.03, 0.8 + r * 0.17, 14, rnd)
    # meter: a display with bars and digits, soft keys, and three lamps (supply A, supply B, fault)
    o.append(box((0.3, 0.02, 0.16), V((-0.04, f - 0.016, 1.62)), 'paint_dark', 0.004))
    o.append(box((0.26, 0.006, 0.11), V((-0.04, f - 0.026, 1.63)), 'screen', 0))
    for k in range(3):
        o.append(box((0.07, 0.004, 0.012), V((-0.12, f - 0.03, 1.66 - k * 0.025)), 'glow_power', 0))
        o.append(box((0.02 + 0.06 * rnd.random(), 0.004, 0.012), V((0.0, f - 0.03, 1.66 - k * 0.025)), 'glow_cooling', 0))
    for k in range(4):
        o.append(cyl(0.008, 0.01, V((-0.13 + k * 0.03, f - 0.028, 1.56)), 'paint_grey', 8, (math.radians(90), 0, 0), 0))
    for k, c in enumerate(('glow_ok', 'glow_ok', 'glow_alert')):
        o.append(cyl(0.016, 0.02, V((0.2 + k * 0.05, f - 0.02, 1.62)), 'steel', 12, (math.radians(90), 0, 0), 0))
        o.append(cyl(0.012, 0.01, V((0.2 + k * 0.05, f - 0.031, 1.62)), c if k < 2 else 'paint_dark', 12, (math.radians(90), 0, 0), 0))
        o.append(box((0.04, 0.003, 0.012), V((0.2 + k * 0.05, f - 0.018, 1.58)), 'label', 0))
    o.append(led((0.012, 0.006, 0.012), V((0.2, f - 0.03, 1.69)), 'led_status', rnd))
    # handle with lock, hinges, warning sign, rating plate, circuit chart pocket
    o.append(box((0.03, 0.035, 0.2), V((W / 2 - 0.09, f - 0.03, 1.1)), 'steel', 0.006))
    o.append(cyl(0.014, 0.012, V((W / 2 - 0.09, f - 0.052, 1.24)), 'steel', 10, (math.radians(90), 0, 0), 0))
    for z in (0.35, 1.7):
        o.append(cyl(0.012, 0.08, V((-W / 2 + 0.04, f - 0.015, z)), 'steel', 8))
    warning_sign(o, V((0.3, f - 0.018, 1.4)), 0.09)
    o.append(box((0.14, 0.003, 0.07), V((0.3, f - 0.017, 1.27)), 'label', 0))
    o.append(box((0.2, 0.012, 0.22), V((-0.04, f - 0.02, 0.45)), 'paint_light', 0.003))          # schedule pocket
    o.append(box((0.17, 0.004, 0.18), V((-0.04, f - 0.026, 0.46)), 'label', 0))
    o += louvres(0.6, 0.12, V((0, f - 0.01, 0.22)), '-Y', 5)
    o += louvres(0.4, 0.35, V((W / 2 + 0.003, 0.1, 1.4)), '+X', 7)
    o.append(box((W + 0.02, D + 0.02, 0.06), V((0, 0, H + 0.03)), 'accent_power', 0.01))          # amber top (power)
    for k in (-1, 0, 1):                                                                           # top cable entry
        g = V((k * 0.22, 0.15, H + 0.08))
        o.append(cyl(0.035, 0.05, g, 'dark_steel', 12))
        o.append(tube_path(smooth([g + V((0, 0, 0.02)), g + V((0, 0.04, 0.12)), g + V((0, 0.06, 0.3)), g + V((0, 0.07, 3.3 - H - 0.02))], 3), 0.02, 'cable_dark', 8))
    save(P('pdu'), o)


def diesel_tank():
    """A 20,000 L self-bunded day tank for the generators (3 x 1 cells): a rectangular double-skin steel tank with
    stiffening ribs and forklift pockets on a concrete plinth. On top: a walkway with a handrail, the manway, the vent
    with its gooseneck and an overfill alarm with a beacon. Front (-Y): the contents gauge, DIESEL and flammable
    placards, a no-smoking sign. -X end: the lockable fill cabinet. +X end: the pump and filter set feeding the
    generators, with valves and the supply and return lines going down into the ground."""
    reset(); o = []
    L, D, H = 2.7, 0.86, 1.5
    z0 = 0.14
    o.append(box((2.95, 0.98, z0), V((0, 0, z0 / 2)), 'concrete', 0.03))                     # plinth
    o.append(box((L, D, 0.1), V((0, 0, z0 + 0.05)), 'dark_steel', 0.01))                      # skid with forklift pockets
    for x in (-0.55, 0.55):
        o.append(box((0.24, D + 0.01, 0.07), V((x, 0, z0 + 0.05)), 'soot', 0.004))
    t0 = z0 + 0.1
    o.append(box((L, D, H), V((0, 0, t0 + H / 2)), 'paint_green', 0.035, segs=3))           # outer bund skin
    for x in [-L / 2 + 0.2 + k * (L - 0.4) / 6 for k in range(7)]:                           # vertical stiffeners
        for y in (-1, 1):
            o.append(box((0.06, 0.03, H - 0.1), V((x, y * (D / 2 + 0.012), t0 + H / 2)), 'paint_green', 0.008))
    for y in (-1, 1):
        o.append(box((L - 0.1, 0.035, 0.06), V((0, y * (D / 2 + 0.015), t0 + H - 0.08)), 'paint_green', 0.008))
    for x in (-L / 2 + 0.06, L / 2 - 0.06):                                                  # corner lifting lugs
        for y in (-D / 2 + 0.06, D / 2 - 0.06):
            o.append(box((0.06, 0.06, 0.08), V((x, y, t0 + H + 0.04)), 'dark_steel', 0.008))
    top = t0 + H
    o.append(box((L - 0.04, D - 0.04, 0.012), V((0, 0, top + 0.006)), 'dark_steel', 0.003))   # chequer plate top
    # manway, vent with gooseneck, overfill alarm with beacon, level probe
    o.append(cyl(0.22, 0.06, V((-0.5, 0.05, top + 0.03)), 'paint_green', 24))
    for k in range(10):
        a = 2 * math.pi * k / 10
        o.append(cyl(0.012, 0.03, V((-0.5 + math.cos(a) * 0.19, 0.05 + math.sin(a) * 0.19, top + 0.07)), 'steel', 6))
    o.append(tube_path(smooth([V((0.9, 0.2, top)), V((0.9, 0.2, top + 0.55)), V((0.9, 0.08, top + 0.7)), V((0.9, -0.02, top + 0.6))], 3), 0.03, 'galvanised', 10))
    o.append(cyl(0.05, 0.08, V((0.9, -0.02, top + 0.56)), 'dark_steel', 12))                # flame arrester
    o.append(box((0.16, 0.1, 0.18), V((0.3, 0.25, top + 0.1)), 'paint_light', 0.01))          # overfill alarm
    o.append(cyl(0.035, 0.08, V((0.3, 0.25, top + 0.23)), 'glow_alert', 12))
    o.append(cyl(0.045, 0.02, V((0.3, 0.25, top + 0.2)), 'paint_dark', 12))
    o.append(cyl(0.03, 0.12, V((0.0, 0.2, top + 0.06)), 'steel', 10))
    o.append(tube_path([V((0.0, 0.2, top + 0.12)), V((0.0, 0.25, top + 0.14)), V((0.22, 0.25, top + 0.14))], 0.008, 'cable_dark', 6))
    # walkway handrail on the back edge, ladder at the front left
    for x in (-1.2, -0.2, 0.8, 1.25):
        o.append(cyl(0.02, 0.95, V((x, D / 2 - 0.05, top + 0.48)), 'hazard', 8))
    o.append(tube_path([V((-1.2, D / 2 - 0.05, top + 0.95)), V((1.25, D / 2 - 0.05, top + 0.95))], 0.022, 'hazard', 8))
    o.append(tube_path([V((-1.2, D / 2 - 0.05, top + 0.5)), V((1.25, D / 2 - 0.05, top + 0.5))], 0.018, 'hazard', 8))
    lx = -0.95
    for dx in (-0.2, 0.2):
        o.append(tube_path([V((lx + dx, -D / 2 - 0.16, z0)), V((lx + dx, -D / 2 - 0.12, top)), V((lx + dx, -D / 2 - 0.05, top + 0.9))], 0.018, 'galvanised', 8))
    for k in range(6):
        z = z0 + 0.25 + k * 0.25
        o.append(cyl(0.014, 0.4, V((lx, -D / 2 - 0.15 + 0.03 * k / 6, z)), 'galvanised', 8, (0, math.radians(90), 0)))
    # front: contents gauge, placards, sign
    fy = -D / 2 - 0.03
    o.append(cyl(0.1, 0.04, V((0.15, fy, t0 + 1.05)), 'steel', 24, (math.radians(90), 0, 0)))
    o.append(cyl(0.085, 0.045, V((0.15, fy - 0.003, t0 + 1.05)), 'label', 24, (math.radians(90), 0, 0)))
    o.append(box((0.006, 0.004, 0.07), V((0.17, fy - 0.03, t0 + 1.07)), 'red_paint', 0, (0, math.radians(-35), 0)))
    o.append(box((0.6, 0.008, 0.16), V((0.15, fy, t0 + 0.72)), 'label', 0.003))             # DIESEL plate
    for i in range(6):
        o.append(box((0.05, 0.006, 0.08), V((-0.05 + i * 0.08, fy - 0.006, t0 + 0.72)), 'paint_dark', 0))
    o.append(box((0.22, 0.008, 0.22), V((0.75, fy, t0 + 0.95)), 'red_paint', 0.002, (0, math.radians(45), 0)))  # flammable diamond
    o.append(box((0.12, 0.009, 0.12), V((0.75, fy - 0.002, t0 + 0.95)), 'label', 0, (0, math.radians(45), 0)))
    o.append(box((0.3, 0.008, 0.18), V((0.75, fy, t0 + 0.58)), 'accent_power', 0.002))       # UN plate
    o.append(box((0.28, 0.009, 0.006), V((0.75, fy - 0.002, t0 + 0.58)), 'paint_dark', 0))
    o.append(cyl(0.09, 0.008, V((-0.45, fy, t0 + 1.0)), 'red_paint', 24, (math.radians(90), 0, 0)))  # no smoking
    o.append(cyl(0.07, 0.009, V((-0.45, fy - 0.002, t0 + 1.0)), 'label', 24, (math.radians(90), 0, 0)))
    o.append(box((0.15, 0.01, 0.018), V((-0.45, fy - 0.006, t0 + 1.0)), 'red_paint', 0, (0, math.radians(45), 0)))
    o.append(box((L + 0.02, D + 0.06, 0.1), V((0, 0, t0 + H - 0.3)), 'accent_power', 0.01))  # amber band
    # -X end: lockable fill cabinet with the fill pipe inside the open front
    cx = -L / 2 - 0.08
    o.append(box((0.16, 0.5, 0.5), V((cx, -0.05, t0 + 0.75)), 'paint_green', 0.01))
    o.append(box((0.02, 0.44, 0.44), V((cx - 0.085, -0.05, t0 + 0.75)), 'paint_dark', 0.004))
    o.append(box((0.03, 0.06, 0.06), V((cx - 0.1, 0.12, t0 + 0.75)), 'steel', 0.004))
    o.append(box((0.012, 0.3, 0.05), V((cx - 0.1, -0.08, t0 + 0.92)), 'label', 0))
    # +X end: pump and filter set, valves, supply and return down into the ground
    px = L / 2 + 0.08
    o.append(box((0.14, 0.4, 0.06), V((px, 0, t0 + 0.3)), 'dark_steel', 0.006))
    o.append(cyl(0.06, 0.22, V((px, -0.1, t0 + 0.45)), 'red_paint', 16))                     # filter bowl
    o.append(cyl(0.07, 0.03, V((px, -0.1, t0 + 0.57)), 'steel', 16))
    o.append(cyl(0.05, 0.14, V((px, 0.1, t0 + 0.42)), 'sign_blue', 14, (math.radians(90), 0, 0)))  # pump motor
    for y, z in ((-0.1, 0.62), (0.1, 0.5)):
        o.append(tube_path([V((L / 2 - 0.02, y, t0 + 0.9)), V((px, y, t0 + 0.9)), V((px + 0.02, y, z0 + 0.02)), V((px + 0.02, y, 0.0))], 0.022, 'dark_steel', 8))
        o.append(box((0.08, 0.06, 0.06), V((px, y, t0 + 0.9)), 'steel', 0.006))
        o.append(box((0.14, 0.02, 0.02), V((px + 0.05, y, t0 + 0.97)), 'red_paint', 0.004))   # valve lever
    o.append(box((0.008, 0.06, 0.004), V((L / 2 + 0.02, 0.35, z0 + 0.1)), 'copper', 0))       # earth strap
    save(P('diesel_tank'), o)


def underground_tank():
    reset(); o = []
    o.append(box((2.9, 1.9, 0.1), V((0, 0, 0.05)), 'concrete', 0.03))
    for x in (-0.8, 0.8):
        o.append(cyl(0.32, 0.04, V((x, 0, 0.12)), 'dark_steel', 24))
        o.append(cyl(0.26, 0.02, V((x, 0, 0.145)), 'steel', 24))
    o.append(cyl(0.04, 1.2, V((1.25, 0.75, 0.7)), 'steel', 10))
    o.append(cyl(0.07, 0.1, V((1.25, 0.75, 1.32)), 'dark_steel', 10))
    o.append(box((0.4, 0.3, 0.5), V((-1.15, 0.7, 0.35)), 'paint_white', 0.03))            # fill point
    o.append(box((0.42, 0.32, 0.06), V((-1.15, 0.7, 0.58)), 'accent_power', 0.01))
    save(P('underground_tank'), o)


def cabinet_roof(o, w, d, h=2.1):
    """A dark roof with a brush cable entry and a thin orange (network) trim along the front edge, instead of a glowing slab."""
    o.append(box((w, d, 0.03), V((0, 0, h + 0.015)), 'paint_dark', 0.006))
    o.append(box((w * 0.5, 0.08, 0.008), V((0, 0, h + 0.034)), 'rubber', 0.002))
    o.append(box((w, 0.012, 0.018), V((0, -d / 2 - 0.004, h + 0.012)), 'glow_fiber', 0))


def rack_cabinet(o, w=0.6, d=1.0, h=2.1):
    o.append(box((w, d, h), V((0, 0, h / 2)), 'paint_dark', 0.012))
    # rear door: perforated panels, a handle and hinges, so the back of a frame is not a blank box
    o.append(box((w - 0.06, 0.012, h - 0.16), V((0, d / 2 + 0.004, h / 2)), 'dark_steel', 0.004))
    for k in range(int((h - 0.4) / 0.06)):
        o.append(box((w - 0.16, 0.006, 0.02), V((0, d / 2 + 0.011, 0.25 + k * 0.06)), 'rubber', 0))
    o.append(box((0.025, 0.025, 0.16), V((w / 2 - 0.07, d / 2 + 0.018, h * 0.55)), 'steel', 0.005))
    for z in (0.3, h - 0.3):
        o.append(cyl(0.01, 0.06, V((-w / 2 + 0.035, d / 2 + 0.01, z)), 'steel', 6))
    o.append(box((w - 0.02, 0.01, 0.12), V((0, -d / 2 - 0.004, h - 0.08)), 'paint_dark', 0.003))
    for x in (-w / 2 + 0.03, w / 2 - 0.03):
        o.append(box((0.03, 0.02, h - 0.1), V((x, -d / 2 - 0.006, h / 2)), 'dark_steel', 0.004))


CORD_MIX = ['fiber_os2', 'fiber_os2', 'fiber_om4', 'fiber_om4v', 'fiber_om5', 'fiber_os2', 'fiber_om2', 'fiber_om4']


def side_manager(o, x, h, d):
    """A vertical cable manager with fingers at one side of a frame."""
    o.append(box((0.07, 0.08, h - 0.25), V((x, -d / 2 - 0.03, h / 2)), 'paint_dark', 0.004))
    for k in range(int((h - 0.4) / 0.09)):
        o.append(box((0.008, 0.06, 0.04), V((x + (0.033 if x < 0 else -0.033), -d / 2 - 0.07, 0.3 + k * 0.09)), 'paint_dark', 0.0))


def cord(o, x, y, z, side_x, d, m, rnd, drop=0.35):
    """A patch cord out of a port: forward, bent down, sideways into the cable manager and down it."""
    sx = side_x + rnd.uniform(-0.012, 0.012)
    sag = rnd.uniform(0.04, 0.09)                       # cords hang in a soft loop before they reach the manager
    pts = [V((x, y, z)), V((x, y - 0.03, z - 0.005)), V((x + (sx - x) * 0.45, y - 0.06, z - sag)),
           V((sx, -d / 2 - 0.06, z - sag * 0.8)), V((sx, -d / 2 - 0.06, max(0.25, z - drop)))]
    o.append(tube_path(smooth(pts, 3), 0.0035, m, 5))
    o.append(box((0.008, 0.014, 0.008), V((x, y - 0.012, z)), 'paint_white', 0))        # connector boot


def core_router():
    reset(); o = []
    rnd = random.Random('core_router')
    rack_cabinet(o, 0.9, 0.95, 2.1)
    side_manager(o, -0.41, 2.1, 0.95); side_manager(o, 0.41, 2.1, 0.95)
    o.append(box((0.72, 0.02, 1.4), V((0, -0.48, 1.05)), 'paint_grey', 0.006))             # chassis
    for i in range(9):                                                                       # line cards with ports
        x = -0.32 + i * 0.08
        o.append(box((0.07, 0.02, 1.0), V((x, -0.495, 1.0)), 'dark_steel', 0.003))
        o.append(led((0.012, 0.006, 0.012), V((x - 0.02, -0.508, 1.47)), 'led_status', rnd))   # card status
        o.append(led((0.012, 0.006, 0.012), V((x + 0.0, -0.508, 1.47)), 'led_status', rnd))
        for k in range(10):
            z = 0.58 + k * 0.085
            o.append(box((0.026, 0.01, 0.022), V((x, -0.507, z)), 'paint_dark', 0))         # QSFP cage
            o.append(led((0.008, 0.006, 0.006), V((x - 0.018, -0.509, z + 0.014)), 'led_port' if (i + k) % 4 else 'led_port_amber', rnd))
            if (i * 7 + k * 3) % 5 < 3:                                                      # plugged: a coloured cord
                cord(o, x, -0.512, z, -0.39 if x < 0 else 0.39, 0.95, CORD_MIX[(i + k * 3) % len(CORD_MIX)], rnd)
    o.append(box((0.7, 0.02, 0.16), V((0, -0.497, 1.66)), 'paint_dark', 0.004))            # fan tray
    for k in range(5):
        o.append(box((0.08, 0.01, 0.1), V((-0.26 + k * 0.13, -0.508, 1.66)), 'dark_steel', 0.002))
    for k in range(4):                                                                       # power supplies
        o.append(box((0.15, 0.01, 0.05), V((-0.25 + k * 0.17, -0.508, 0.4)), 'dark_steel', 0.002))
        o.append(led((0.01, 0.006, 0.01), V((-0.19 + k * 0.17, -0.514, 0.4)), 'led_status', rnd))
    o.append(box((0.12, 0.005, 0.03), V((0, -0.506, 1.78)), 'label', 0))
    cabinet_roof(o, 0.92, 0.97)
    save(P('core_router'), o)


def spine():
    reset(); o = []
    rnd = random.Random('spine')
    rack_cabinet(o, 0.9, 0.95, 2.1)
    side_manager(o, -0.41, 2.1, 0.95); side_manager(o, 0.41, 2.1, 0.95)
    for u in range(4):
        z = 0.7 + u * 0.32
        o.append(box((0.72, 0.02, 0.2), V((0, -0.485, z)), 'paint_grey', 0.004))
        o.append(led((0.012, 0.006, 0.012), V((-0.33, -0.497, z + 0.07)), 'led_status', rnd))
        o.append(box((0.06, 0.005, 0.02), V((-0.3, -0.497, z - 0.07)), 'label', 0))
        for k in range(24):
            px = -0.27 + (k % 12) * 0.05; pz = z - 0.035 + (k // 12) * 0.07
            o.append(box((0.03, 0.01, 0.022), V((px, -0.497, pz)), 'paint_dark', 0))
            o.append(led((0.007, 0.006, 0.006), V((px - 0.01, -0.5, pz + 0.014 * (1 if k // 12 else -1))), 'led_port' if k % 5 else 'led_port_amber', rnd))
            if (k * 7 + u) % 3:
                cord(o, px, -0.503, pz, -0.39 if px < 0 else 0.39, 0.95, CORD_MIX[(k + u) % len(CORD_MIX)], rnd, 0.25)
    cabinet_roof(o, 0.92, 0.97)
    save(P('spine'), o)


def odf():
    """Optical distribution frame: 1U patch panels with LC duplex adapters (blue SM, green APC, aqua MM), labelled,
    with patch cords in the colour of their fibre type running into finger managers on both sides."""
    reset(); o = []
    rnd = random.Random('odf')
    rack_cabinet(o, 0.9, 0.5, 2.1)
    side_manager(o, -0.41, 2.1, 0.5); side_manager(o, 0.41, 2.1, 0.5)
    kinds = ['adapter_sm', 'adapter_sm', 'adapter_apc', 'adapter_mm', 'adapter_sm', 'adapter_mm', 'adapter_apc', 'adapter_sm', 'adapter_sm', 'adapter_mm']
    for u in range(10):
        z = 0.42 + u * 0.15
        if u in (3, 7):                                                                     # horizontal manager with D-rings
            o.append(box((0.72, 0.03, 0.04), V((0, -0.265, z + 0.075)), 'paint_dark', 0.003))
            for k in range(5):
                o.append(torus(0.018, 0.004, V((-0.28 + k * 0.14, -0.3, z + 0.075)), 'paint_dark', (math.radians(90), 0, 0), 10, 4))
        o.append(box((0.72, 0.02, 0.044), V((0, -0.26, z)), 'paint_light', 0.002))
        o.append(box((0.68, 0.004, 0.008), V((0, -0.272, z + 0.03)), 'label', 0))           # label strip
        ak = kinds[u]
        cm = {'adapter_sm': 'fiber_os2', 'adapter_apc': 'fiber_os2', 'adapter_mm': 'fiber_om4'}[ak]
        for k in range(12):
            x = -0.3 + k * 0.055
            o.append(box((0.03, 0.01, 0.016), V((x, -0.272, z - 0.004)), ak, 0))           # LC duplex adapter
            if (u * 5 + k * 3) % 7 < 5:
                m = cm if (u + k) % 6 else ('fiber_om5' if ak == 'adapter_mm' else 'fiber_om4v')
                for dx in (-0.006, 0.006):
                    o.append(box((0.008, 0.018, 0.009), V((x + dx, -0.285, z - 0.004)), 'paint_white' if ak != 'adapter_apc' else 'adapter_apc', 0))
                cord(o, x, -0.295, z - 0.004, -0.39 if x < 0 else 0.39, 0.5, m, rnd, 0.3 + rnd.random() * 0.5)
            else:
                o.append(box((0.026, 0.006, 0.012), V((x, -0.279, z - 0.004)), 'paint_dark', 0))   # dust cap
    cabinet_roof(o, 0.92, 0.52)
    save(P('odf'), o)


def battery_container():
    """An outdoor battery energy storage cabinet (3 x 1 cells): a white enclosure on a concrete plinth with three bays of
    double doors (flush swing handles, intake grilles low, an amber band and green status LEDs per bay), a roof with
    overhang and drip edge, cooling units with fans on both ends, a gas-release warning light, horn and E-stop on the
    -X end, battery and high-voltage warning signs, and the DC/AC cables leaving the back through a conduit box into
    the ground."""
    reset(); o = []
    W, D, H = 2.62, 0.86, 2.0
    z0 = 0.14
    o.append(box((2.95, 0.98, z0), V((0, 0, z0 / 2)), 'concrete', 0.03))
    o.append(box((W, D, 0.06), V((0, 0, z0 + 0.03)), 'dark_steel', 0.006))
    b0 = z0 + 0.06
    o.append(box((W, D, H), V((0, 0, b0 + H / 2)), 'paint_white', 0.02))
    # roof with overhang, drip edge and a slight fall to the back
    o.append(box((W + 0.08, D + 0.1, 0.05), V((0, 0.01, b0 + H + 0.03)), 'paint_light', 0.012))
    o.append(box((W + 0.1, 0.02, 0.06), V((0, -D / 2 - 0.06, b0 + H + 0.02)), 'paint_light', 0.004))
    fy = -D / 2 - 0.01
    bay = W / 3
    rnd = random.Random(3)
    for i in range(3):
        cx = -W / 2 + bay * (i + 0.5)
        o.append(box((0.008, 0.012, H - 0.06), V((-W / 2 + bay * i + 0.004, fy, b0 + H / 2)), 'paint_grey', 0))   # bay seam
        for s in (-1, 1):
            dx = cx + s * (bay / 4 - 0.004)
            o.append(box((bay / 2 - 0.03, 0.02, H - 0.12), V((dx, fy - 0.006, b0 + H / 2)), 'paint_white', 0.006))
            o += louvres(bay / 2 - 0.14, 0.32, V((dx, fy - 0.018, b0 + 0.3)), '-Y', 6, m='paint_light', frame='paint_grey', depth=0.025)
        o.append(box((0.006, 0.02, H - 0.12), V((cx, fy - 0.017, b0 + H / 2)), 'paint_grey', 0))             # door gap
        for s in (-1, 1):                                                                       # flush swing handles
            o.append(box((0.04, 0.014, 0.16), V((cx + s * 0.045, fy - 0.02, b0 + 1.05)), 'paint_dark', 0.005))
            o.append(cyl(0.01, 0.01, V((cx + s * 0.045, fy - 0.03, b0 + 1.12)), 'steel', 8, (math.radians(90), 0, 0)))
        o.append(box((0.1, 0.012, 0.03), V((cx, fy - 0.022, b0 + 1.62)), 'paint_dark', 0.003))               # status LEDs
        for k in range(3):
            o.append(led((0.014, 0.006, 0.01), V((cx - 0.03 + k * 0.03, fy - 0.03, b0 + 1.62)), 'led_status', rnd))
        o.append(box((0.16, 0.01, 0.16), V((cx + 0.2, fy - 0.02, b0 + 1.32)), 'hazard', 0.002, (0, math.radians(45), 0)))  # warning triangle-ish
        o.append(box((0.03, 0.012, 0.07), V((cx + 0.2, fy - 0.024, b0 + 1.33)), 'paint_dark', 0))
        o.append(box((0.24, 0.01, 0.07), V((cx - 0.2, fy - 0.02, b0 + 1.82)), 'label', 0.002))               # bay number
    o.append(box((W + 0.01, 0.03, 0.1), V((0, fy - 0.02, b0 + H - 0.14)), 'accent_power', 0.004))           # amber band
    # ends: cooling units with fans
    for s in (-1, 1):
        ex = s * (W / 2 + 0.11)
        o.append(box((0.22, D - 0.1, 1.2), V((ex, 0, b0 + 0.85)), 'paint_light', 0.02))
        o += louvres(D - 0.3, 0.42, V((ex + s * 0.11, 0, b0 + 0.5)), '+X' if s > 0 else '-X', 7, m='paint_grey', frame='paint_dark', depth=0.025)
        fc = V((ex + s * 0.112, 0, b0 + 1.1))
        o.append(cyl(0.2, 0.02, fc, 'paint_dark', 28, (0, math.radians(90), 0)))
        for k in (0.4, 0.75, 1.0):
            o.append(torus(0.19 * k, 0.006, fc + V((s * 0.012, 0, 0)), 'dark_steel', (0, math.radians(90), 0), 28, 4))
        for k in range(4):
            o.append(box((0.006, 0.38, 0.008), fc + V((s * 0.012, 0, 0)), 'dark_steel', 0, (math.radians(45 * k), 0, 0)))
        o.append(box((0.24, D - 0.08, 0.04), V((ex, 0, b0 + 1.47)), 'paint_light', 0.01))
    # -X end above the cooling unit: gas-release light, horn, E-stop
    ex = -W / 2 - 0.02
    o.append(box((0.04, 0.24, 0.12), V((ex, -0.15, b0 + 1.75)), 'paint_dark', 0.006))
    o.append(box((0.045, 0.2, 0.08), V((ex - 0.005, -0.15, b0 + 1.75)), 'glow_alert', 0.004))
    o.append(cyl(0.06, 0.06, V((ex - 0.02, 0.18, b0 + 1.78)), 'red_paint', 16, (0, math.radians(90), 0), r2=0.08))
    o.append(box((0.04, 0.12, 0.12), V((ex, 0.2, b0 + 1.58)), 'hazard', 0.008))
    o.append(cyl(0.035, 0.04, V((ex - 0.03, 0.2, b0 + 1.58)), 'red_paint', 16, (0, math.radians(90), 0)))
    # back: conduit box and cables into the ground, earth bar
    by = D / 2 + 0.05
    o.append(box((0.6, 0.1, 0.36), V((0.6, by, b0 + 0.3)), 'paint_grey', 0.012))
    for k in range(4):
        x = 0.42 + k * 0.12
        o.append(tube_path(smooth([V((x, by, b0 + 0.12)), V((x, by + 0.05, z0)), V((x, by + 0.12, 0.0))], 3), 0.022, 'cable_dark', 8))
    o.append(box((0.3, 0.02, 0.04), V((-0.8, by - 0.03, b0 + 0.15)), 'copper', 0.004))
    o.append(box((0.4, 0.01, 0.12), V((-0.2, by - 0.04, b0 + 1.5)), 'label', 0.002))
    save(P('battery_container'), o)


def lamp_post():
    """Street light, 5 m: concrete footing with a base plate and anchor nuts, a tapered octagonal steel pole with a flush
    access door and a seam, a curved outreach arm and a flat LED luminaire (die-cast body, cooling fins, LED array
    under a clear lens, photocell on top). Head centre at (0, -0.65, 4.98): the game hangs its light cone there."""
    reset(); o = []
    o.append(cyl(0.2, 0.12, V((0, 0, 0.06)), 'concrete', 20, bevel=0.02))
    o.append(box((0.3, 0.3, 0.025), V((0, 0, 0.13)), 'dark_steel', 0.006))                  # base plate
    for x, y in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
        o.append(cyl(0.016, 0.04, V((x * 0.11, y * 0.11, 0.16)), 'galvanised', 6, bevel=0.003))   # anchor nuts
    o.append(cyl(0.1, 0.5, V((0, 0, 0.39)), 'dark_steel', 8, r2=0.085, bevel=0.004))          # base sleeve
    o.append(cyl(0.085, 4.3, V((0, 0, 2.79)), 'dark_steel', 8, r2=0.05, bevel=0.004))         # tapered shaft
    o.append(box((0.08, 0.012, 0.3), V((0, -0.083, 0.9)), 'dark_steel', 0.004))                # access door
    o.append(cyl(0.006, 0.01, V((0, -0.09, 1.0)), 'steel', 6, (math.radians(90), 0, 0), 0))  # door lock
    o.append(cyl(0.072, 0.03, V((0, 0, 2.2)), 'dark_steel', 8, bevel=0.004))                  # shaft joint
    o.append(box((0.1, 0.012, 0.14), V((0, -0.075, 2.5)), 'label', 0.002))                    # pole number tag
    o.append(tube_path(smooth([V((0, 0, 4.85)), V((0, -0.06, 5.0)), V((0, -0.22, 5.06)), V((0, -0.42, 5.06))], 4), 0.032, 'dark_steel', 10))
    o.append(cyl(0.055, 0.06, V((0, 0, 4.94)), 'dark_steel', 10, bevel=0.01))                  # pole cap
    # luminaire: a flat tapered body, fins on top, the LED board under a clear lens
    o.append(box((0.3, 0.66, 0.075), V((0, -0.72, 5.03)), 'paint_grey', 0.03, segs=3))
    o.append(box((0.24, 0.12, 0.06), V((0, -0.42, 5.06)), 'paint_grey', 0.02))                # spigot clamp
    for k in range(7):
        o.append(box((0.008, 0.46, 0.025), V((-0.105 + k * 0.035, -0.74, 5.08)), 'paint_grey', 0))
    o.append(box((0.22, 0.52, 0.012), V((0, -0.74, 4.985)), 'glass', 0.004))
    for i in range(3):
        for j in range(8):
            o.append(box((0.05, 0.045, 0.008), V((-0.065 + i * 0.065, -0.92 + j * 0.055, 4.988)), 'lamp', 0))
    o.append(cyl(0.025, 0.03, V((0, -0.5, 5.085)), 'paint_light', 10, bevel=0.006))             # photocell
    save(P('lamp_post'), o)








def camera_pole():
    """CCTV mast 5 m: concrete foot with an access hatch, tapered galvanised pole, a bullet camera with sun shield and IR
    ring on a wall arm (looking -y, the front), a dome camera under a short arm on the back, a junction box and cable."""
    reset(); o = []
    o.append(cyl(0.2, 0.3, V((0, 0, 0.15)), 'concrete', 20, bevel=0.03))
    o.append(cyl(0.11, 0.06, V((0, 0, 0.33)), 'galvanised', 16))                                         # base flange
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        o.append(cyl(0.018, 0.06, V((math.cos(a) * 0.085, math.sin(a) * 0.085, 0.38)), 'dark_steel', 6))   # anchor nuts
    o.append(cyl(0.075, 4.7, V((0, 0, 2.7)), 'galvanised', 16, r2=0.05))
    o.append(box((0.08, 0.025, 0.25), V((0, -0.072, 0.9)), 'galvanised', 0.006))                         # access hatch
    o.append(cyl(0.065, 0.05, V((0, 0, 5.07)), 'dark_steel', 16))                                          # pole cap
    # bullet camera on a wall arm, looking -y and down
    o.append(box((0.07, 0.07, 0.14), V((0, -0.08, 4.7)), 'paint_white', 0.015))
    o.append(tube_path([V((0, -0.1, 4.72)), V((0, -0.24, 4.76)), V((0, -0.3, 4.72))], 0.022, 'paint_white', 10))
    o.append(cyl(0.035, 0.06, V((0, -0.3, 4.68)), 'paint_white', 12))                                     # swivel
    tilt = (math.radians(-75), 0, 0)
    o.append(cyl(0.065, 0.34, V((0, -0.42, 4.6)), 'paint_white', 20, tilt, 0.02))                        # housing
    o.append(box((0.17, 0.4, 0.015), V((0, -0.42, 4.68)), 'paint_white', 0.006, (math.radians(-15), 0, 0)))  # sun shield
    o.append(cyl(0.058, 0.01, V((0, -0.585, 4.555)), 'paint_dark', 20, tilt, 0))                         # face
    o.append(cyl(0.024, 0.012, V((0, -0.59, 4.553)), 'glass', 16, tilt, 0))                               # lens
    for k in range(6):                                                                                     # IR LEDs
        a = k * math.pi / 3
        o.append(cyl(0.006, 0.006, V((math.cos(a) * 0.042, -0.592, 4.553 + math.sin(a) * 0.042)), 'glow_alert', 6, tilt, 0))
    # dome camera on the back
    o.append(tube_path([V((0, 0.07, 4.35)), V((0, 0.28, 4.38))], 0.02, 'paint_white', 8))
    o.append(cyl(0.09, 0.07, V((0, 0.32, 4.36)), 'paint_white', 24, bevel=0.02))
    bpy.ops.mesh.primitive_uv_sphere_add(segments=20, ring_count=10, radius=0.075, location=(0, 0.32, 4.32))
    dome = bpy.context.view_layer.objects.active; dome.scale = (1, 1, 0.8)
    bpy.ops.object.transform_apply(scale=True)
    dome.data.materials.append(mat('glass')); shade_smooth(dome); o.append(dome)
    # junction box with a status light, conduit up the pole, a warning plate
    o.append(box((0.22, 0.12, 0.3), V((0, 0.12, 1.45)), 'paint_light', 0.02))
    o.append(box((0.02, 0.005, 0.02), V((0.07, 0.182, 1.55)), 'glow_ok', 0.003))
    o.append(cyl(0.012, 3.0, V((0.06, 0.06, 3.0)), 'paint_dark', 8))
    o.append(box((0.16, 0.006, 0.2), V((0, -0.075, 2.0)), 'paint_white', 0.003))
    o.append(box((0.1, 0.007, 0.07), V((0, -0.077, 2.02)), 'paint_dark', 0.0))
    save(P('camera_pole'), o)


# ---- fences: one 1 m panel (along X, centred) and one post per type, at real height ----

def fence_mesh():
    """Chain-link security fence, 1.8 m: the mesh itself is one sheet whose diamond wire pattern the game draws
    (material chainlink), on a top rail, a tension wire with ties, a concrete kerb and three barbed wires on cranked arms."""
    reset(); o = []
    H = 1.8
    o.append(box((1.0, 0.003, H - 0.14), V((0, 0, 0.12 + (H - 0.14) / 2)), 'chainlink', 0))
    o.append(cyl(0.021, 1.0, V((0, 0.03, H - 0.02)), 'galvanised', 10, (0, math.radians(90), 0), 0.003))   # top rail
    o.append(cyl(0.003, 1.0, V((0, 0.006, 0.16)), 'galvanised', 6, (0, math.radians(90), 0), 0))        # tension wire
    o.append(cyl(0.003, 1.0, V((0, 0.006, 0.95)), 'galvanised', 6, (0, math.radians(90), 0), 0))
    for x in (-0.3, 0.0, 0.3):                                                                       # wire ties
        for z in (0.16, 0.95, H - 0.02):
            o.append(cyl(0.006, 0.008, V((x, 0.008, z)), 'galvanised', 6, (math.radians(90), 0, 0), 0))
    o.append(box((1.0, 0.12, 0.08), V((0, 0, 0.04)), 'concrete', 0.012))                     # kerb under the mesh
    for k in range(3):                                                                     # barbed wire on the arms
        y, z = 0.06 + k * 0.07, H + 0.08 + k * 0.08
        o.append(cyl(0.0025, 1.0, V((0, y, z)), 'galvanised', 5, (0, math.radians(90), 0), 0))
        for j in range(8):
            for a in (45, -45):
                o.append(box((0.003, 0.035, 0.003), V((-0.47 + j * 0.125, y, z)), 'galvanised', 0, (math.radians(a), 0, math.radians(30))))
    save(P('fence_mesh_panel'), o)
    reset(); o = [cyl(0.03, H + 0.05, V((0, 0, (H + 0.05) / 2)), 'galvanised', 10, bevel=0)]
    o.append(cyl(0.036, 0.05, V((0, 0, H + 0.06)), 'dark_steel', 12, bevel=0.01))                 # dome cap
    o.append(cyl(0.11, 0.1, V((0, 0, 0.05)), 'concrete', 14, bevel=0.015))                       # footing
    o.append(box((0.04, 0.34, 0.035), V((0, 0.13, H + 0.15)), 'galvanised', 0.006, (math.radians(-40), 0, 0)))  # barb arm
    for z in (0.16, 0.95, H - 0.1):
        o.append(cyl(0.04, 0.035, V((0, 0, z)), 'galvanised', 10, bevel=0))                        # band clamps
        o.append(box((0.016, 0.05, 0.03), V((0, -0.04, z)), 'galvanised', 0))
    save(P('fence_mesh_post'), o)


def fence_welded():
    """358 anti-climb weld mesh, 2.4 m: a weld-mesh sheet (material weldmesh, 76 x 12.7 mm cells drawn by the game) with
    three V-folds for stiffness, on square posts with clamp bars and a concrete plinth."""
    reset(); o = []
    H = 2.4
    o.append(box((1.0, 0.004, H - 0.1), V((0, 0, 0.1 + (H - 0.1) / 2)), 'weldmesh', 0))
    for z in (0.5, 1.3, 2.0):                                                               # V-folds
        for a, dy in ((32, 0.012), (-32, 0.012)):
            o.append(box((1.0, 0.003, 0.06), V((0, dy, z + (0.024 if a > 0 else -0.024))), 'weldmesh', 0, (math.radians(a), 0, 0)))
    o.append(box((1.0, 0.008, 0.008), V((0, 0, H - 0.005)), 'paint_green', 0))               # top wire edge
    o.append(box((1.0, 0.14, 0.1), V((0, 0, 0.05)), 'concrete', 0.012))
    save(P('fence_welded_panel'), o)
    reset(); o = [box((0.06, 0.06, H + 0.05), V((0, 0, (H + 0.05) / 2)), 'paint_green', 0.008),
                  box((0.072, 0.072, 0.025), V((0, 0, H + 0.06)), 'paint_dark', 0.006)]
    o.append(box((0.07, 0.012, H - 0.2), V((0, -0.04, H / 2 + 0.05)), 'paint_green', 0.003))   # clamp bar over the joint
    for z in [0.25 + k * 0.3 for k in range(8)]:
        o.append(cyl(0.007, 0.02, V((0, -0.05, z)), 'steel', 6, (math.radians(90), 0, 0), 0))   # security bolts
    o.append(box((0.18, 0.18, 0.12), V((0, 0, 0.06)), 'concrete', 0.015))
    save(P('fence_welded_post'), o)


def pales(o, H, m):
    for i in range(7):
        x = -0.5 + (i + 0.5) / 7
        # W-section pale: a flat face with two folded flanges
        o.append(box((0.04, 0.006, H - 0.12), V((x, 0.03, (H - 0.12) / 2)), m, 0))
        for dx in (-1, 1):
            o.append(box((0.006, 0.026, H - 0.12), V((x + dx * 0.024, 0.02, (H - 0.12) / 2)), m, 0))
            o.append(box((0.012, 0.006, H - 0.12), V((x + dx * 0.03, 0.008, (H - 0.12) / 2)), m, 0))
        for dx in (-0.022, 0, 0.022):                                                      # triple-pointed top
            o.append(cyl(0.012, 0.12 if dx == 0 else 0.09, V((x + dx, 0.02, H - 0.12 + (0.06 if dx == 0 else 0.045))), m, 4, r2=0.0, bevel=0))
    o.append(box((1.0, 0.1, 0.08), V((0, 0, 0.04)), 'concrete', 0.012))                     # kerb
    for z in (0.35, H - 0.45):
        o.append(box((1.0, 0.004, 0.05), V((0, -0.002, z)), m, 0.002))                       # angle-iron rails
        o.append(box((1.0, 0.045, 0.004), V((0, -0.022, z + 0.023)), m, 0.002))
        for i in range(7):                                                                 # a bolt per pale on each rail
            o.append(cyl(0.007, 0.012, V((-0.5 + (i + 0.5) / 7, 0.038, z)), 'steel', 6, (math.radians(90), 0, 0), 0))


def fence_palisade():
    reset(); o = []
    pales(o, 2.8, 'paint_dark')
    save(P('fence_palisade_panel'), o)
    reset(); o = [box((0.1, 0.06, 2.8), V((0, -0.03, 1.4)), 'paint_dark', 0.01)]
    o.append(box((0.04, 0.008, 2.8), V((0, -0.065, 1.4)), 'paint_dark', 0.002))                # I-section flange
    for z in (0.35, 2.35):
        o.append(box((0.12, 0.05, 0.08), V((0, -0.01, z)), 'paint_dark', 0.006))              # fishplates
        for dx in (-0.035, 0.035):
            o.append(cyl(0.008, 0.02, V((dx, -0.04, z)), 'steel', 6, (math.radians(90), 0, 0), 0))
    o.append(box((0.2, 0.16, 0.1), V((0, -0.03, 0.05)), 'concrete', 0.015))
    save(P('fence_palisade_post'), o)


def fence_wall():
    reset(); o = []
    H = 2.6
    o.append(box((1.0, 0.25, H - 0.08), V((0, 0, (H - 0.08) / 2)), 'concrete', 0.0))
    o.append(box((1.0, 0.32, 0.08), V((0, 0, H - 0.04)), 'paint_light', 0.015))
    o.append(box((1.0, 0.27, 0.12), V((0, 0, 0.06)), 'paint_grey', 0.01))
    for z in (0.9, 1.75):
        o.append(box((1.0, 0.26, 0.012), V((0, 0, z)), 'paint_light', 0.0))
    save(P('fence_wall_panel'), o)
    reset(); o = [box((0.3, 0.34, 2.68), V((0, 0, 1.34)), 'concrete', 0.02)]
    save(P('fence_wall_post'), o)


def fence_electric():
    reset(); o = []
    pales(o, 2.4, 'paint_dark')
    for k in range(6):
        o.append(box((1.0, 0.004, 0.004), V((0, -0.22, 2.45 + k * 0.1)), 'steel', 0))
    o.append(box((0.22, 0.01, 0.15), V((0.2, -0.03, 1.5)), 'hazard', 0.004))
    o.append(box((0.08, 0.012, 0.06), V((0.2, -0.04, 1.5)), 'paint_dark', 0.0))
    save(P('fence_electric_panel'), o)
    reset(); o = [box((0.1, 0.06, 3.0), V((0, -0.03, 1.5)), 'paint_dark', 0.01),
                  box((0.04, 0.25, 0.04), V((0, -0.14, 2.42)), 'paint_dark', 0.005)]
    o.append(box((0.04, 0.04, 0.62), V((0, -0.24, 2.7)), 'paint_dark', 0.005))
    for k in range(6):
        o.append(cyl(0.015, 0.04, V((0, -0.22, 2.45 + k * 0.1)), 'accent_power', 8, (math.radians(90), 0, 0), 0))
    save(P('fence_electric_post'), o)


if __name__ == '__main__':
    only = set(os.environ.get('ONLY', '').split(',')) - {''}
    for f in (generator, pdu, diesel_tank, underground_tank,
              core_router, spine, odf, battery_container, lamp_post, camera_pole,
              fence_mesh, fence_welded, fence_palisade, fence_wall, fence_electric):
        if not only or f.__name__ in only:
            f()
