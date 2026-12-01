"""Builds the small office pieces the office zones place by themselves, as .glb files (own models, CC0 like the game).

    python3 tools/models/blender/office.py game/assets/models/made

Multifunction printer, mobile whiteboard (2 cells wide), lounge armchair and a steel locker bank. Like infra.py each
model stands on the origin in the middle of its footprint (1 cell = 1 m) and faces -Y in Blender, which is +Z, the
front, in Godot. Indoor pieces use their own palette names (office_*, fabric_*, locker_*), so the game's outdoor
weathering (grime and rain streaks) leaves them clean.
"""
import os, sys, math, random
sys.path.insert(0, os.path.dirname(__file__))
import kit
from kit import *
from mathutils import Vector as V

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

kit.PALETTE.update({
    'office_white': ((0.9, 0.9, 0.88, 1), 0.0, 0.42),
    'office_grey': ((0.55, 0.57, 0.6, 1), 0.0, 0.5),
    'office_dark': ((0.16, 0.17, 0.19, 1), 0.0, 0.45),
    'office_glass': ((0.2, 0.26, 0.3, 1), 0.3, 0.1),
    'paper': ((0.96, 0.96, 0.94, 1), 0.0, 0.85),
    'whiteboard': ((0.95, 0.96, 0.97, 1), 0.0, 0.12),
    'marker_blue': ((0.1, 0.25, 0.7, 1), 0.0, 0.5),
    'marker_red': ((0.78, 0.15, 0.12, 1), 0.0, 0.5),
    'marker_black': ((0.06, 0.06, 0.07, 1), 0.0, 0.5),
    'marker_green': ((0.1, 0.5, 0.25, 1), 0.0, 0.5),
    'alu_frame': ((0.72, 0.74, 0.76, 1), 0.8, 0.3),
    'fabric_teal': ((0.16, 0.36, 0.38, 1), 0.0, 0.92),
    'fabric_seam': ((0.11, 0.26, 0.28, 1), 0.0, 0.95),
    'oak': ((0.62, 0.45, 0.28, 1), 0.0, 0.55),
    'locker_body': ((0.7, 0.72, 0.73, 1), 0.3, 0.42),
    'locker_door': ((0.3, 0.42, 0.52, 1), 0.3, 0.4),
    'label': ((0.94, 0.94, 0.9, 1), 0.0, 0.6),
})


def printer():
    """A floor-standing multifunction printer: base cabinet on castors with three paper drawers, the print engine, the
    output bay with printed sheets, the scanner with its document feeder and a tilted touch panel at the front right."""
    reset(); o = []
    W, D = 0.62, 0.66
    o.append(box((W - 0.04, D - 0.06, 0.08), V((0, 0.01, 0.07)), 'office_dark', 0.01))          # plinth
    for x in (-0.25, 0.25):
        for y in (-0.25, 0.27):
            o.append(cyl(0.025, 0.025, V((x, y, 0.025)), 'rubber', 10, (math.radians(90), 0, math.radians(90))))
    # base cabinet with three drawers (seams, recessed handles, paper gauge windows)
    o.append(box((W, D, 0.5), V((0, 0, 0.36)), 'office_white', 0.012))
    for k in range(3):
        z = 0.2 + k * 0.155
        o.append(box((W - 0.03, 0.01, 0.006), V((0, -D / 2 - 0.002, z - 0.075)), 'office_grey', 0))
        o.append(box((0.22, 0.02, 0.035), V((0, -D / 2 - 0.006, z + 0.03)), 'office_dark', 0.006))
        o.append(box((0.03, 0.012, 0.06), V((0.24, -D / 2 - 0.002, z)), 'office_dark', 0.003))
        o.append(box((0.022, 0.014, 0.012), V((0.24, -D / 2 - 0.003, z - 0.015)), 'paper', 0))
    # print engine and side bypass tray
    o.append(box((W, D, 0.34), V((0, 0, 0.78)), 'office_white', 0.015))
    o.append(box((W - 0.02, 0.012, 0.006), V((0, -D / 2 - 0.002, 0.61)), 'office_grey', 0))
    o.append(box((0.012, 0.3, 0.2), V((W / 2 + 0.004, -0.05, 0.8)), 'office_grey', 0.004))       # side door seam panel
    o.append(box((0.08, 0.26, 0.012), V((-W / 2 - 0.04, -0.02, 0.74)), 'office_grey', 0.004, (0, math.radians(-12), 0)))
    o.append(box((0.07, 0.2, 0.004), V((-W / 2 - 0.04, -0.02, 0.75)), 'paper', 0, (0, math.radians(-12), 0)))
    # output bay: dark recess with a stack of printed sheets
    o.append(box((W - 0.12, D - 0.14, 0.12), V((0.03, 0.02, 1.01)), 'office_dark', 0.006))
    for k in range(5):
        o.append(box((0.3, 0.21, 0.003), V((0.0 + k * 0.004, -0.02 + k * 0.003, 0.955 + k * 0.004)), 'paper', 0, (0, 0, math.radians(k * 1.5 - 3))))
    o.append(box((W, 0.08, 0.12), V((0, D / 2 - 0.04, 1.01)), 'office_white', 0.01))            # back column
    o.append(box((0.06, D - 0.08, 0.12), V((-W / 2 + 0.03, -0.04, 1.01)), 'office_white', 0.01))
    # scanner, lid and document feeder with a few originals
    o.append(box((W, D, 0.1), V((0, 0, 1.12)), 'office_white', 0.012))
    o.append(box((W - 0.02, D - 0.02, 0.006), V((0, 0, 1.171)), 'office_grey', 0))
    o.append(box((W - 0.06, D - 0.12, 0.06), V((0, 0.03, 1.2)), 'office_white', 0.012))
    o.append(box((0.32, 0.26, 0.012), V((0, 0.02, 1.24)), 'office_grey', 0.004, (math.radians(-6), 0, 0)))
    for k in range(3):
        o.append(box((0.21, 0.29, 0.002), V((0, 0.02, 1.25 + k * 0.003)), 'paper', 0, (math.radians(-6), 0, 0)))
    # control panel: tilted touch screen on an arm at the front right, power LED
    panel = V((0.17, -D / 2 - 0.07, 1.14))
    o.append(box((0.04, 0.12, 0.05), V((0.17, -D / 2 - 0.02, 1.11)), 'office_grey', 0.01))
    o.append(box((0.26, 0.18, 0.025), panel, 'office_dark', 0.008, (math.radians(-30), 0, 0)))
    o.append(box((0.2, 0.13, 0.004), panel + V((0, -0.008, 0.014)), 'screen', 0, (math.radians(-30), 0, 0)))
    o.append(led((0.012, 0.006, 0.006), panel + V((0.115, -0.05, 0.02)), 'led_status'))
    # brand stripe on the front
    o.append(box((W - 0.1, 0.004, 0.014), V((0, -D / 2 - 0.002, 0.92)), 'office_grey', 0))
    save(P('printer'), o)


def whiteboard():
    """A mobile double-sided whiteboard on an aluminium frame (2 cells wide): T-feet with castors, a pen tray with
    markers and an eraser, and a half-finished architecture sketch (boxes, arrows, a few lines of text) on the front."""
    reset(); o = []
    BW, BH, Z0 = 1.6, 1.0, 0.85
    zc = Z0 + BH / 2
    o.append(box((BW, 0.03, BH), V((0, 0, zc)), 'whiteboard', 0.004))
    for x in (-BW / 2, BW / 2):
        o.append(box((0.03, 0.04, BH + 0.03), V((x, 0, zc)), 'alu_frame', 0.006))
    for z in (Z0, Z0 + BH):
        o.append(box((BW + 0.03, 0.04, 0.03), V((0, 0, z)), 'alu_frame', 0.006))
    # legs with pivot knobs and T-feet on castors
    for x in (-BW / 2 - 0.04, BW / 2 + 0.04):
        o.append(box((0.035, 0.035, 1.85), V((x, 0, 0.98)), 'alu_frame', 0.006))
        o.append(cyl(0.03, 0.03, V((x + (0.03 if x > 0 else -0.03), 0, zc)), 'office_dark', 12, (0, math.radians(90), 0)))
        o.append(box((0.05, 0.6, 0.04), V((x, 0, 0.1)), 'alu_frame', 0.008))
        for y in (-0.27, 0.27):
            o.append(box((0.03, 0.04, 0.04), V((x, y, 0.065)), 'office_dark', 0.005))
            o.append(cyl(0.025, 0.02, V((x, y, 0.026)), 'rubber', 10, (0, math.radians(90), 0)))
    # pen tray with markers and an eraser
    ty = -0.06
    o.append(box((0.6, 0.07, 0.012), V((0, ty, Z0 - 0.01)), 'alu_frame', 0.003))
    o.append(box((0.6, 0.008, 0.025), V((0, ty - 0.035, Z0)), 'alu_frame', 0.002))
    for i, m in enumerate(('marker_blue', 'marker_red', 'marker_black', 'marker_green')):
        o.append(cyl(0.008, 0.13, V((-0.2 + i * 0.05, ty, Z0 + 0.003)), m, 8, (0, math.radians(90), math.radians(4 * i - 6))))
    o.append(box((0.12, 0.05, 0.03), V((0.18, ty, Z0 + 0.012)), 'office_dark', 0.006))
    o.append(box((0.12, 0.05, 0.01), V((0.18, ty, Z0 + 0.03)), 'office_grey', 0.002))
    # the sketch on the front (-Y): three boxes joined by arrows, a cloud-ish oval, lines of "text"
    fy = -0.017
    def line(a, b, m, w=0.006):
        d = b - a
        L = d.length
        ang = math.atan2(d.y, d.x)
        o.append(box((L, 0.002, w), V(((a.x + b.x) / 2, fy, (a.y + b.y) / 2)), m, 0, (0, -ang, 0)))
    def rect(x0, z0, x1, z1, m):
        for a, b in (((x0, z0), (x1, z0)), ((x1, z0), (x1, z1)), ((x1, z1), (x0, z1)), ((x0, z1), (x0, z0))):
            line(V(a), V(b), m)
    def arrow(a, b, m):
        a, b = V(a), V(b)
        line(a, b, m)
        d = (b - a).normalized()
        n = V((-d.y, d.x))
        line(b, b - d * 0.04 + n * 0.025, m); line(b, b - d * 0.04 - n * 0.025, m)
    rect(-0.7, Z0 + 0.62, -0.38, Z0 + 0.82, 'marker_blue')
    rect(-0.12, Z0 + 0.62, 0.2, Z0 + 0.82, 'marker_blue')
    rect(-0.12, Z0 + 0.22, 0.2, Z0 + 0.42, 'marker_blue')
    arrow((-0.38, Z0 + 0.72), (-0.13, Z0 + 0.72), 'marker_black')
    arrow((0.04, Z0 + 0.62), (0.04, Z0 + 0.43), 'marker_black')
    pts = [V((0.5 + 0.2 * math.cos(t), Z0 + 0.72 + 0.1 * math.sin(t))) for t in (2 * math.pi * k / 14 for k in range(15))]
    for a, b in zip(pts, pts[1:]):
        line(a, b, 'marker_green')
    arrow((0.21, Z0 + 0.72), (0.3, Z0 + 0.72), 'marker_red')
    rnd = random.Random(5)
    for k in range(4):
        x0 = -0.72 + rnd.uniform(0, 0.04)
        line(V((x0, Z0 + 0.42 - k * 0.07)), V((x0 + rnd.uniform(0.25, 0.48), Z0 + 0.42 - k * 0.07)), 'marker_black', 0.012)
    line(V((0.32, Z0 + 0.32)), V((0.68, Z0 + 0.32)), 'marker_red', 0.012)
    line(V((0.32, Z0 + 0.25)), V((0.58, Z0 + 0.25)), 'marker_red', 0.012)
    save(P('whiteboard'), o)


def armchair():
    """An upholstered lounge armchair: rounded shell with arms, loose seat and back cushions with piping, oak legs."""
    reset(); o = []
    W, D = 0.8, 0.78
    for x in (-0.31, 0.31):
        for y in (-0.28, 0.28):
            o.append(cyl(0.022, 0.18, V((x, y, 0.09)), 'oak', 10, (math.radians(8 if y > 0 else -8), math.radians(-8 if x < 0 else 8), 0), r2=0.016))
    o.append(box((W, D, 0.2), V((0, 0, 0.27)), 'fabric_teal', 0.06, segs=3))                       # base
    for x in (-W / 2 + 0.07, W / 2 - 0.07):
        o.append(box((0.14, D, 0.3), V((x, 0, 0.52)), 'fabric_teal', 0.06, segs=3))              # arms
        o.append(box((0.1, D - 0.04, 0.006), V((x, 0, 0.672)), 'fabric_seam', 0))
    o.append(box((W, 0.16, 0.5), V((0, D / 2 - 0.08, 0.62)), 'fabric_teal', 0.07, (math.radians(8), 0, 0), segs=3))  # back
    o.append(box((W - 0.28, D - 0.22, 0.12), V((0, -0.06, 0.43)), 'fabric_teal', 0.05, segs=3))    # seat cushion
    o.append(box((W - 0.29, 0.006, 0.006), V((0, -D / 2 + 0.05, 0.47)), 'fabric_seam', 0))
    o.append(box((W - 0.3, 0.13, 0.36), V((0, D / 2 - 0.2, 0.66)), 'fabric_teal', 0.05, (math.radians(12), 0, 0), segs=3))  # back cushion
    for x in (-0.12, 0.12):                                                                       # buttons
        o.append(cyl(0.012, 0.01, V((x, D / 2 - 0.28, 0.7)), 'fabric_seam', 8, (math.radians(102), 0, 0)))
    save(P('armchair'), o)


def lockers():
    """A steel locker bank, 1 m wide: two columns of two doors on a plinth, vent slots, number plates, cam locks and a
    sloped top so nothing gets put on it."""
    reset(); o = []
    W, D, H = 0.96, 0.5, 1.8
    o.append(box((W - 0.04, D - 0.04, 0.1), V((0, 0.01, 0.05)), 'office_dark', 0.005))           # plinth
    o.append(box((W, D, H), V((0, 0, 0.1 + H / 2)), 'locker_body', 0.008))
    # sloped top
    o.append(box((W, D, 0.02), V((0, 0, 0.1 + H + 0.01)), 'locker_body', 0.004))
    o.append(box((W, 0.02, 0.18), V((0, D / 2 - 0.01, 0.1 + H + 0.1)), 'locker_body', 0.003))
    o.append(box((W, D * 1.03, 0.012), V((0, 0, 0.1 + H + 0.1)), 'locker_body', 0.002, (math.radians(-19), 0, 0)))
    fy = -D / 2 - 0.006
    dw, dh = W / 2 - 0.02, H / 2 - 0.03
    n = 1
    for col in (-1, 1):
        for row in (1, 0):
            cx, cz = col * W / 4, 0.1 + 0.02 + dh / 2 + row * (dh + 0.02)
            o.append(box((dw, 0.016, dh), V((cx, fy, cz)), 'locker_door', 0.004))
            for k in range(5):                                                                    # vent slots
                o.append(box((dw * 0.55, 0.004, 0.012), V((cx, fy - 0.009, cz + dh / 2 - 0.08 - k * 0.03)), 'office_dark', 0))
                o.append(box((dw * 0.55, 0.004, 0.012), V((cx, fy - 0.009, cz - dh / 2 + 0.08 + k * 0.03)), 'office_dark', 0))
            o.append(box((0.07, 0.004, 0.04), V((cx, fy - 0.01, cz + dh / 2 - 0.26)), 'label', 0))  # number plate
            o.append(box((0.03, 0.004, 0.012), V((cx - 0.012 + 0.006 * n, fy - 0.0125, cz + dh / 2 - 0.26)), 'office_dark', 0))
            hx = cx + col * (dw / 2 - 0.05) * -1
            o.append(cyl(0.016, 0.016, V((hx, fy - 0.014, cz)), 'steel', 12, (math.radians(90), 0, 0)))
            o.append(box((0.004, 0.006, 0.02), V((hx, fy - 0.023, cz)), 'office_dark', 0))
            for z in (cz - dh / 2 + 0.06, cz + dh / 2 - 0.06):                                    # hinges
                o.append(cyl(0.008, 0.06, V((cx + col * dw / 2, fy - 0.004, z)), 'steel', 8))
            n += 1
    o.append(box((0.012, 0.01, H - 0.02), V((0, fy, 0.1 + H / 2)), 'locker_body', 0.002))
    save(P('lockers'), o)


if __name__ == '__main__':
    only = set(os.environ.get('ONLY', '').split(',')) - {''}
    for f in (printer, whiteboard, armchair, lockers):
        if not only or f.__name__ in only:
            f()
