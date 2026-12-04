"""Builds the models of round Z2 (waste heat and hardware lifecycle) as .glb files (own models, CC0 like the game).

    python3 tools/models/blender/lifecycle.py game/assets/models/made

Godot coordinates through g()/gs() as in vehicles.py: +Y up, the front faces +Z, every item stands on its footprint
centred on the origin (1 cell = 1 m).

- heat_exchanger (3 x 2): a plate heat exchanger skid under a small canopy on a concrete pad: frame and pressure
  plates with tie bolts, the plate pack, two circulation pumps with motors, a heat meter and a control cabinet with a
  screen, insulated pipes with red (to the buyer) and blue (back) bands. The site side pipes leave the +X end at
  0.35 m like the cooling units (WorldView continues them to the building), the buyer side pipes the -X end.
- greenhouse: one Venlo glasshouse block (24 x 32 m, 6 m to the ridge) with a saw-tooth roof of glass panes, gutters,
  a lower wall of glass, rows of tomato plants and heating pipes inside. The glass uses the material greenhouse_glass,
  which the game swaps for a shader that glows pink from the grow lights at night.
- heat_station: a district heating station: brick hall with a flat roof, steel chimney, insulated buffer tank on a
  ring wall, a pipe bridge and a sign board.
- pool_hall: a swimming pool building: curved roof in segments, a glass front with mullions, entrance canopy and a
  blue sign board, plant room box at the back.
- refurb_bench (2 x 1): an ESD test bench in the refurbish room: an opened server on the mat, a second one waiting, a
  drive wipe dock with LEDs, a test monitor, a label printer and a parts tray.
- ewaste_bin (3 x 2): a yellow roll-off container for e-waste with ribs, the hook bar and rollers, a sign plate,
  long side along X. The heap of scrap inside is its own model ewaste_fill (floor up to 1 m) that the game scales
  with the fill level.
- hooklift: a hook-lift lorry that collects the container: cab, chassis, the hook arm (node "Arm" pivots at the back)
  without the arm; hooklift_arm is the arm with a full container, placed at the pivot so the game can tilt it.
- server_pallet: a pallet of old servers, stacked and wrapped, waiting for the bench.
- tomato_crate: the grower's crate of tomatoes on the canteen counter.
"""
import os, sys, math
sys.path.insert(0, os.path.dirname(__file__))
import kit
from kit import *
from vehicles import g, gs, wheel
from mathutils import Vector as V
import bpy

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

kit.PALETTE.update({
    'insulation': ((0.8, 0.82, 0.84, 1), 0.75, 0.38),
    'pipe_blue': ((0.1, 0.34, 0.8, 1), 0.0, 0.45),
    'pipe_red': ((0.8, 0.15, 0.12, 1), 0.0, 0.45),
    'hx_plate': ((0.66, 0.68, 0.7, 1), 0.85, 0.3),
    'hx_frame': ((0.12, 0.33, 0.55, 1), 0.2, 0.45),
    'pump_green': ((0.2, 0.45, 0.35, 1), 0.2, 0.45),
    'greenhouse_glass': ((0.75, 0.85, 0.88, 1), 0.0, 0.05),
    'alu': ((0.72, 0.74, 0.76, 1), 0.8, 0.32),
    'plant_green': ((0.2, 0.42, 0.16, 1), 0.0, 0.8),
    'tomato': ((0.85, 0.18, 0.1, 1), 0.0, 0.35),
    'brick_red': ((0.55, 0.25, 0.18, 1), 0.0, 0.85),
    'roof_dark': ((0.2, 0.21, 0.22, 1), 0.0, 0.8),
    'pool_blue': ((0.1, 0.45, 0.78, 1), 0.0, 0.4),
    'esd_mat': ((0.12, 0.35, 0.55, 1), 0.0, 0.8),
    'ewaste_yellow': ((0.95, 0.72, 0.1, 1), 0.1, 0.5),
    'scrap': ((0.25, 0.26, 0.28, 1), 0.5, 0.6),
    'cab_white': ((0.9, 0.91, 0.92, 1), 0.1, 0.3),
    'tinted': ((0.06, 0.08, 0.1, 1), 0.3, 0.06),
    'wrap': ((0.85, 0.88, 0.9, 1), 0.0, 0.25),
    'pallet_wood': ((0.62, 0.48, 0.3, 1), 0.0, 0.8),
    'screen_dash': ((0.1, 0.14, 0.2, 1), 0.0, 0.2),
    'sign_dark': ((0.1, 0.12, 0.14, 1), 0.1, 0.4),
    'sign_text': ((0.94, 0.95, 0.93, 1), 0.0, 0.5),
    'tail': ((0.85, 0.1, 0.08, 1), 0.0, 0.35),
})


def pipe_pair(o, x0, x1, y, z0=0.0, gap=0.36, r=0.085):
    """Two insulated pipes along X from x0 to x1 at height y: red (to the buyer) on +z, blue (back) on -z, with bands."""
    for sz, band in ((1, 'pipe_red'), (-1, 'pipe_blue')):
        z = z0 + sz * gap / 2
        L = abs(x1 - x0)
        o.append(cyl(r, L, g((x0 + x1) / 2, y, z), 'insulation', 16, (0, math.radians(90), 0), 0.0))
        for t in (0.2, 0.8):
            o.append(cyl(r * 1.06, 0.12, g(x0 + (x1 - x0) * t, y, z), band, 16, (0, math.radians(90), 0), 0.0))


def heat_exchanger():
    reset(); o = []
    W, D = 3.0, 2.0
    # concrete pad and a galvanised skid frame
    o.append(box(gs(W - 0.1, 0.15, D - 0.1), g(0, 0.075, 0), 'concrete', 0.02))
    for z in (-0.6, 0.6):
        o.append(box(gs(W - 0.4, 0.12, 0.12), g(0, 0.21, z), 'galvanised', 0.01))
    # the plate pack between a fixed frame plate (blue) and the pressure plate, tie bolts above and below
    o.append(box(gs(0.12, 1.55, 0.75), g(-0.55, 1.07, -0.15), 'hx_frame', 0.02))
    o.append(box(gs(0.12, 1.55, 0.75), g(0.45, 1.07, -0.15), 'hx_frame', 0.02))
    for k in range(18):
        o.append(box(gs(0.035, 1.38, 0.62), g(-0.45 + k * 0.05, 1.07, -0.15), 'hx_plate', 0.004))
    for y in (0.32, 1.82):
        for z in (-0.42, 0.12):
            o.append(cyl(0.022, 1.35, g(-0.05, y, z), 'steel', 8, (0, math.radians(90), 0), 0.0))
    o.append(box(gs(1.6, 0.06, 0.1), g(-0.05, 1.9, -0.15), 'galvanised', 0.01))
    # connections on the fixed plate: four nozzles with flanges
    for y in (0.6, 1.55):
        for z, c in ((-0.35, 'pipe_red'), (0.05, 'pipe_blue')):
            o.append(cyl(0.07, 0.22, g(-0.72, y, z), 'insulation', 14, (0, math.radians(90), 0), 0.0))
            o.append(cyl(0.1, 0.03, g(-0.65, y, z), c, 14, (0, math.radians(90), 0), 0.0))
    # two pumps with motors on the front side
    for i, x in enumerate((-0.9, 0.0)):
        o.append(box(gs(0.32, 0.12, 0.3), g(x, 0.33, 0.62), 'dark_steel', 0.01))
        o.append(cyl(0.13, 0.28, g(x, 0.52, 0.62), 'pump_green', 18, (0, 0, 0), 0.02))
        o.append(cyl(0.11, 0.34, g(x, 0.84, 0.62), 'pump_green', 18, (0, 0, 0), 0.03))
        o.append(cyl(0.08, 0.04, g(x, 1.03, 0.62), 'dark_steel', 14, (0, 0, 0), 0.01))
        o.append(box(gs(0.1, 0.1, 0.05), g(x + 0.14, 0.86, 0.62), 'paint_dark', 0.01))
    # control cabinet with screen, status LED and the heat meter
    o.append(box(gs(0.6, 1.2, 0.3), g(1.05, 0.88, 0.55), 'paint_light', 0.02))
    o.append(box(gs(0.3, 0.2, 0.02), g(1.05, 1.15, 0.71), 'screen_dash', 0.004))
    o.append(box(gs(0.05, 0.05, 0.02), g(0.85, 1.35, 0.71), 'glow_ok', 0.005))
    o.append(box(gs(0.42, 0.05, 0.02), g(1.05, 0.62, 0.71), 'label', 0.003))
    o.append(box(gs(0.22, 0.28, 0.14), g(1.05, 1.62, -0.2), 'paint_white', 0.02))
    o.append(box(gs(0.14, 0.08, 0.02), g(1.05, 1.66, -0.12), 'screen_dash', 0.003))
    # pipes: to the site at the +X end (0.35 m, like the cooling units), to the buyer at the -X end
    pipe_pair(o, 0.5, 1.68, 0.35, 0.0)
    pipe_pair(o, -1.68, -0.75, 0.35, 0.0)
    for x in (-0.75, 0.5):
        for z in (-0.18, 0.18):
            o.append(cyl(0.085, 0.9, g(x, 0.8, z), 'insulation', 14, (0, 0, 0), 0.0))
    # a canopy on four posts keeps the rain off
    for x in (-1.4, 1.4):
        for z in (-0.9, 0.9):
            o.append(box(gs(0.08, 2.4, 0.08), g(x, 1.35, z), 'galvanised', 0.01))
    o.append(box(gs(W + 0.1, 0.06, D + 0.2), g(0, 2.58, 0), 'paint_grey', 0.02, (math.radians(4), 0, 0)))
    o.append(box(gs(W + 0.1, 0.12, 0.06), g(0, 2.5, D / 2 + 0.08), 'paint_dark', 0.01))
    # a sign: heat to the neighbours
    o.append(box(gs(0.5, 0.3, 0.02), g(-1.38, 1.6, 0.95), 'pipe_red', 0.004))
    o.append(box(gs(0.36, 0.05, 0.01), g(-1.38, 1.62, 0.965), 'label', 0.002))
    save(P('heat_exchanger'), o)


def greenhouse():
    reset(); o = []
    W, D, H, BAY = 24.0, 32.0, 4.6, 4.0
    # glass walls on a low concrete plinth, aluminium posts every 4 m
    o.append(box(gs(W, 0.4, D), g(0, 0.2, 0), 'concrete', 0.02))
    for sx in (1, -1):
        o.append(box(gs(0.04, H - 0.4, D), g(sx * W / 2, 0.4 + (H - 0.4) / 2, 0), 'greenhouse_glass', 0.0))
    for sz in (1, -1):
        o.append(box(gs(W, H - 0.4, 0.04), g(0, 0.4 + (H - 0.4) / 2, sz * D / 2), 'greenhouse_glass', 0.0))
    for k in range(int(D / BAY) + 1):
        z = -D / 2 + k * BAY
        for sx in (1, -1):
            o.append(box(gs(0.08, H, 0.08), g(sx * W / 2, H / 2, z), 'alu', 0.005))
    for k in range(int(W / BAY) + 1):
        x = -W / 2 + k * BAY
        for sz in (1, -1):
            o.append(box(gs(0.08, H, 0.08), g(x, H / 2, sz * D / 2), 'alu', 0.005))
    # saw-tooth roof: two glass panes per bay, a ridge and a gutter; the ridge runs along Z
    pitch = math.radians(24)
    half = BAY / 2
    rise = half * math.tan(pitch)
    slope = half / math.cos(pitch)
    for k in range(int(W / BAY)):
        xc = -W / 2 + BAY * (k + 0.5)
        for sx in (1, -1):
            # Godot rotation about Z is Blender rotation about -Y
            o.append(box(gs(slope, 0.03, D), g(xc + sx * half / 2, H + rise / 2, 0), 'greenhouse_glass', 0.0, (0, -(-sx) * pitch, 0)))
        o.append(box(gs(0.1, 0.08, D + 0.1), g(xc, H + rise, 0), 'alu', 0.01))
        o.append(box(gs(0.22, 0.12, D + 0.2), g(-W / 2 + BAY * k, H, 0), 'alu', 0.01))
        # roof vents along the ridge
        for j in range(4):
            o.append(box(gs(0.9, 0.02, 1.6), g(xc + 0.5, H + rise - 0.15, -D / 2 + 4 + j * 8), 'greenhouse_glass', 0.0, (0, math.radians(-14), 0)))
    o.append(box(gs(0.22, 0.12, D + 0.2), g(W / 2, H, 0), 'alu', 0.01))
    # inside: rows of tomato plants on gutters with heating pipes between them
    for k in range(10):
        x = -W / 2 + 1.6 + k * 2.3
        o.append(box(gs(0.5, 2.6, D - 3), g(x, 1.7, 0), 'plant_green', 0.1))
        o.append(box(gs(0.3, 0.2, D - 3), g(x, 0.4, 0), 'paint_white', 0.01))
        for j in range(6):
            o.append(box(gs(0.52, 0.18, 0.4), g(x, 1.1 + (j % 3) * 0.5, -D / 2 + 3 + j * 4.5), 'tomato', 0.05))
        o.append(cyl(0.03, D - 3, g(x + 1.1, 0.25, 0), 'steel', 8, (math.radians(90), 0, 0), 0.0))
    # a door on the front gable
    o.append(box(gs(2.2, 2.5, 0.06), g(-W / 2 + 4, 1.25, D / 2 + 0.03), 'alu', 0.01))
    save(P('greenhouse'), o)


def heat_station():
    reset(); o = []
    # the hall: brick with a flat dark roof, a row of high windows and a roller door
    o.append(box(gs(14, 7, 10), g(0, 3.5, 0), 'brick_red', 0.03))
    o.append(box(gs(14.3, 0.3, 10.3), g(0, 7.15, 0), 'roof_dark', 0.02))
    for k in range(5):
        o.append(box(gs(1.6, 1.2, 0.05), g(-5 + k * 2.5, 5.4, 5.02), 'glass', 0.01))
    o.append(box(gs(3.6, 4.2, 0.08), g(4, 2.1, 5.03), 'paint_grey', 0.01))
    for k in range(12):
        o.append(box(gs(3.6, 0.03, 0.1), g(4, 0.3 + k * 0.33, 5.07), 'paint_dark', 0.002))
    o.append(box(gs(1.0, 2.2, 0.06), g(-2, 1.1, 5.03), 'paint_dark', 0.01))
    # the steel chimney with platforms
    o.append(cyl(0.7, 26, g(-5, 13, -3), 'steel', 24, (0, 0, 0), 0.02))
    for y in (8, 17, 25.5):
        o.append(cyl(0.95, 0.12, g(-5, y, -3), 'galvanised', 24, (0, 0, 0), 0.01))
    o.append(cyl(0.72, 0.6, g(-5, 25.8, -3), 'soot', 24, (0, 0, 0), 0.01))
    # the buffer tank: clad, on a ring wall, with a stair band and a top rail
    o.append(cyl(4.2, 0.6, g(12.5, 0.3, 0), 'concrete', 32, (0, 0, 0), 0.02))
    o.append(cyl(4, 15, g(12.5, 8.1, 0), 'insulation', 40, (0, 0, 0), 0.03))
    o.append(cyl(4.05, 0.4, g(12.5, 15.4, 0), 'paint_grey', 40, (0, 0, 0), 0.02))
    for k in range(6):
        o.append(cyl(4.03, 0.08, g(12.5, 2 + k * 2.4, 0), 'alu', 40, (0, 0, 0), 0.0))
    # pipe bridge from the tank to the hall
    for x in (6.5, 8.5):
        o.append(box(gs(0.2, 3.2, 0.2), g(x, 1.6, 0), 'galvanised', 0.01))
    o.append(box(gs(3, 0.15, 1), g(7.5, 3.25, 0), 'galvanised', 0.01))
    for z, c in ((0.25, 'pipe_red'), (-0.25, 'pipe_blue')):
        o.append(cyl(0.18, 4, g(7.2, 3.55, z), 'insulation', 16, (0, math.radians(90), 0), 0.0))
        o.append(cyl(0.19, 0.2, g(7.5, 3.55, z), c, 16, (0, math.radians(90), 0), 0.0))
    # the sign board in front
    o.append(box(gs(4.2, 1.0, 0.12), g(-3, 6.2, 5.1), 'sign_dark', 0.02))
    o.append(box(gs(3.6, 0.3, 0.02), g(-3, 6.2, 5.17), 'pipe_red', 0.004))
    save(P('heat_station'), o)


def pool_hall():
    reset(); o = []
    W, D, H = 30.0, 20.0, 6.0
    o.append(box(gs(W, H, D), g(0, H / 2, 0), 'paint_light', 0.03))
    # a curved roof in segments across the width (the arch runs along X)
    n = 10
    for k in range(n):
        a0 = math.pi * k / n; a1 = math.pi * (k + 1) / n
        z0, y0 = -math.cos(a0) * D / 2, math.sin(a0) * 2.6
        z1, y1 = -math.cos(a1) * D / 2, math.sin(a1) * 2.6
        zc, yc = (z0 + z1) / 2, (y0 + y1) / 2
        L = math.hypot(z1 - z0, y1 - y0)
        ang = math.atan2(y1 - y0, z1 - z0)
        # Godot rotation about X = Blender rotation about X (with Y/Z swapped: tilt sign flips)
        o.append(box(gs(W + 0.6, 0.18, L + 0.05), g(0, H + yc, zc), 'paint_grey', 0.01, (ang, 0, 0)))
    # glass front on the long side with mullions, an entrance canopy, the sign board
    o.append(box(gs(W - 6, H - 1.2, 0.06), g(0, (H - 1.2) / 2 + 0.6, D / 2 + 0.02), 'glass', 0.01))
    for k in range(13):
        o.append(box(gs(0.1, H - 1.2, 0.12), g(-(W - 6) / 2 + k * 2, (H - 1.2) / 2 + 0.6, D / 2 + 0.05), 'alu', 0.005))
    o.append(box(gs(7, 0.25, 3), g(-8, 3.2, D / 2 + 1.5), 'paint_dark', 0.03))
    for x in (-11, -5):
        o.append(box(gs(0.14, 3.2, 0.14), g(x, 1.6, D / 2 + 2.8), 'alu', 0.01))
    o.append(box(gs(8, 1.0, 0.12), g(6, H - 0.5, D / 2 + 0.1), 'pool_blue', 0.02))
    o.append(box(gs(6.8, 0.3, 0.02), g(6, H - 0.5, D / 2 + 0.17), 'paint_white', 0.004))
    # plant room at the back with louvres
    o.append(box(gs(8, 3.5, 4), g(9, 1.75, -D / 2 - 2), 'paint_grey', 0.02))
    o.append(box(gs(3, 1.4, 0.05), g(9, 2.2, -D / 2 - 4.02), 'paint_dark', 0.01))
    save(P('pool_hall'), o)


def refurb_bench():
    reset(); o = []
    # a steel bench with an ESD mat, legs and a lower shelf (2 m along X, 0.8 m deep)
    o.append(box(gs(1.9, 0.05, 0.78), g(0, 0.88, 0), 'paint_grey', 0.01))
    o.append(box(gs(1.86, 0.008, 0.74), g(0, 0.91, 0), 'esd_mat', 0.002))
    for x in (-0.88, 0.88):
        for z in (-0.33, 0.33):
            o.append(box(gs(0.05, 0.86, 0.05), g(x, 0.43, z), 'dark_steel', 0.005))
    o.append(box(gs(1.8, 0.03, 0.7), g(0, 0.2, 0), 'paint_grey', 0.005))
    # an opened server on the mat: chassis, lid beside it, fans, DIMMs
    o.append(box(gs(0.48, 0.09, 0.7), g(-0.45, 0.96, 0.0), 'dark_steel', 0.006))
    o.append(box(gs(0.46, 0.012, 0.66), g(0.1, 0.92, -0.05), 'steel', 0.002, (0, math.radians(8), 0)))
    for k in range(5):
        o.append(box(gs(0.07, 0.06, 0.03), g(-0.62 + k * 0.085, 1.0, 0.1), 'paint_dark', 0.004))
    for k in range(8):
        o.append(box(gs(0.008, 0.035, 0.13), g(-0.6 + k * 0.03, 1.02, -0.12), 'glow_ok', 0.001))
    # the server that waits, on the lower shelf
    o.append(box(gs(0.46, 0.09, 0.68), g(0.5, 0.26, 0), 'dark_steel', 0.006))
    o.append(box(gs(0.44, 0.06, 0.01), g(0.5, 0.26, 0.345), 'paint_dark', 0.002))
    # the drive wipe dock: 8 bays with LEDs
    o.append(box(gs(0.42, 0.14, 0.26), g(0.62, 0.98, -0.18), 'paint_dark', 0.01))
    for k in range(8):
        o.append(box(gs(0.04, 0.09, 0.01), g(0.46 + k * 0.045, 0.98, -0.045), 'paint_grey', 0.002))
        o.append(led(gs(0.012, 0.012, 0.006), g(0.46 + k * 0.045, 1.04, -0.042), 'led_status' if k % 3 else 'led_port_amber'))
    # test monitor on an arm, keyboard, label printer, parts tray
    o.append(box(gs(0.05, 0.4, 0.05), g(-0.85, 1.12, -0.3), 'dark_steel', 0.005))
    o.append(box(gs(0.52, 0.32, 0.03), g(-0.7, 1.42, -0.3), 'paint_dark', 0.008))
    o.append(box(gs(0.48, 0.28, 0.005), g(-0.7, 1.42, -0.284), 'screen_dash', 0.002))
    o.append(box(gs(0.42, 0.02, 0.14), g(-0.2, 0.92, 0.25), 'paint_dark', 0.004))
    o.append(box(gs(0.16, 0.12, 0.2), g(0.85, 0.97, 0.2), 'paint_white', 0.01))
    o.append(box(gs(0.06, 0.004, 0.08), g(0.85, 1.035, 0.29), 'label', 0.001))
    o.append(box(gs(0.3, 0.05, 0.2), g(0.3, 0.935, 0.24), 'accent_cooling', 0.01))
    save(P('refurb_bench'), o)


def save_turned(path, o):
    """Joins and exports like kit.save, turned 90 degrees so the long side of the container runs along X (3 x 2 cells)."""
    body = join(o, 'Body') if len(o) > 1 else o[0]
    body.rotation_euler = (0, 0, math.radians(90))
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    export(path, [body])
    print(path.split('/')[-1], tris(body), 'tris (turned)')


def ewaste_bin():
    reset(); o = []
    L, Wd, H = 2.9, 1.9, 1.45
    # the open container: floor, walls with vertical ribs, a top rail, the hook bar at the front, rollers at the back
    o.append(box(gs(Wd, 0.1, L), g(0, 0.2, 0), 'ewaste_yellow', 0.02))
    for sx in (1, -1):
        o.append(box(gs(0.06, H, L), g(sx * (Wd / 2 - 0.03), 0.2 + H / 2, 0), 'ewaste_yellow', 0.01))
        for k in range(7):
            o.append(box(gs(0.06, H - 0.1, 0.08), g(sx * (Wd / 2 + 0.02), 0.2 + H / 2, -L / 2 + 0.2 + k * 0.42), 'ewaste_yellow', 0.01))
        o.append(box(gs(0.1, 0.1, L + 0.04), g(sx * (Wd / 2), 0.2 + H, 0), 'ewaste_yellow', 0.01))
    for sz in (1, -1):
        o.append(box(gs(Wd, H, 0.06), g(0, 0.2 + H / 2, sz * (L / 2 - 0.03)), 'ewaste_yellow', 0.01))
    o.append(box(gs(0.14, 0.14, L - 0.1), g(-0.55, 0.12, 0), 'dark_steel', 0.01))
    o.append(box(gs(0.14, 0.14, L - 0.1), g(0.55, 0.12, 0), 'dark_steel', 0.01))
    o.append(box(gs(0.5, 0.5, 0.12), g(0, 1.55, L / 2 + 0.06), 'dark_steel', 0.02))
    o.append(cyl(0.04, 0.5, g(0, 1.78, L / 2 + 0.16), 'steel', 10, (0, math.radians(90), 0), 0.0))
    for sx in (1, -1):
        o.append(cyl(0.11, 0.12, g(sx * 0.55, 0.11, -L / 2 + 0.05), 'dark_steel', 14, (0, math.radians(90), 0), 0.01))
    # the sign plate on the side
    o.append(box(gs(0.02, 0.45, 0.9), g(Wd / 2 + 0.07, 0.95, 0), 'paint_white', 0.004))
    o.append(box(gs(0.01, 0.12, 0.7), g(Wd / 2 + 0.085, 1.05, 0), 'sign_dark', 0.002))
    o.append(box(gs(0.01, 0.06, 0.7), g(Wd / 2 + 0.085, 0.84, 0), 'pipe_red', 0.002))
    save_turned(P('ewaste_bin'), o)


def ewaste_fill():
    """The heap of scrap in the container, from its floor up to 1 m: the game scales it with the fill level."""
    reset(); o = []
    import random
    rnd = random.Random(4)
    for k in range(30):
        x = rnd.uniform(-0.62, 0.62); z = rnd.uniform(-1.15, 1.15); y = rnd.uniform(0.05, 0.85)
        o.append(box(gs(rnd.uniform(0.25, 0.45), rnd.uniform(0.06, 0.15), rnd.uniform(0.3, 0.55)), g(x, y, z),
                     'scrap' if k % 3 else 'paint_dark', 0.01, (rnd.uniform(-0.25, 0.25), rnd.uniform(-0.25, 0.25), rnd.uniform(-0.4, 0.4))))
    o.append(box(gs(1.7, 0.1, 2.7), g(0, 0.05, 0), 'scrap', 0.01))
    save_turned(P('ewaste_fill'), o)


def hooklift():
    reset(); o = []
    # chassis, cab and the hook-lift frame (8 m lorry, cab towards +Z)
    o.append(box(gs(0.9, 0.3, 7.2), g(0, 0.85, -0.3), 'dark_steel', 0.02))
    o.append(box(gs(2.45, 2.3, 1.9), g(0, 2.1, 2.55), 'cab_white', 0.12))
    o.append(box(gs(2.3, 0.9, 0.06), g(0, 2.6, 3.52), 'tinted', 0.02))
    o.append(box(gs(2.45, 0.35, 0.18), g(0, 0.9, 3.5), 'paint_dark', 0.03))
    for sx in (1, -1):
        o.append(box(gs(0.3, 0.12, 0.04), g(sx * 0.9, 1.15, 3.52), 'lamp', 0.01))
        o.append(box(gs(0.06, 0.4, 0.12), g(sx * 1.32, 2.6, 3.3), 'paint_dark', 0.01))
        o.append(box(gs(0.12, 0.25, 0.05), g(sx * 0.95, 1.0, -3.9), 'tail', 0.01))
    o.append(box(gs(2.0, 0.18, 0.4), g(0, 3.3, 2.2), 'hazard', 0.02))
    for x in (1.05, -1.05):
        wheel(o, x, 2.3, 0.5, 0.32)
        wheel(o, x, -1.6, 0.5, 0.32)
        wheel(o, x, -2.9, 0.5, 0.32)
    save(P('hooklift'), o)


def hooklift_arm():
    """The hook arm with a full container on it; origin = the pivot at the back end of the lorry's frame (Godot z -3.9, y 1.1)."""
    reset()
    arm = []
    arm.append(box(gs(0.5, 0.25, 5.6), g(0, 0.15, 2.8), 'paint_dark', 0.02))
    arm.append(box(gs(0.4, 1.3, 0.3), g(0, 0.8, 5.5), 'paint_dark', 0.02))
    arm.append(cyl(0.06, 0.5, g(0, 1.4, 5.6), 'steel', 10, (0, math.radians(90), 0), 0.0))
    arm.append(box(gs(1.9, 1.45, 4.6), g(0, 1.0, 2.6), 'ewaste_yellow', 0.03))
    for k in range(9):
        for sx in (1, -1):
            arm.append(box(gs(0.06, 1.3, 0.08), g(sx * 0.98, 1.0, 0.6 + k * 0.5), 'ewaste_yellow', 0.01))
    arm.append(box(gs(1.6, 0.25, 4.2), g(0, 1.8, 2.6), 'scrap', 0.05))
    save(P('hooklift_arm'), arm)


def server_pallet():
    reset(); o = []
    o.append(box(gs(1.2, 0.14, 0.8), g(0, 0.07, 0), 'pallet_wood', 0.01))
    for k in range(6):
        o.append(box(gs(0.44, 0.088, 0.7), g(-0.25, 0.19 + k * 0.09, 0), 'dark_steel', 0.004))
        o.append(box(gs(0.44, 0.088, 0.7), g(0.25, 0.19 + k * 0.09, 0), 'paint_dark', 0.004))
    o.append(box(gs(1.02, 0.6, 0.76), g(0, 0.44, 0), 'wrap', 0.03))
    o.append(box(gs(0.2, 0.14, 0.005), g(0.3, 0.5, 0.385), 'label', 0.001))
    save(P('server_pallet'), o)


def tomato_crate():
    reset(); o = []
    o.append(box(gs(0.5, 0.02, 0.36), g(0, 0.01, 0), 'pallet_wood', 0.004))
    for sx in (1, -1):
        o.append(box(gs(0.02, 0.18, 0.36), g(sx * 0.24, 0.1, 0), 'pallet_wood', 0.004))
        o.append(box(gs(0.5, 0.12, 0.02), g(0, 0.1, sx * 0.17), 'pallet_wood', 0.004))
    for k in range(20):
        x = -0.18 + (k % 5) * 0.09; z = -0.12 + (k // 5) * 0.08
        o.append(cyl(0.04, 0.06, g(x, 0.14 + (k % 2) * 0.015, z), 'tomato', 12, (0, 0, 0), 0.02))
    save(P('tomato_crate'), o)


if __name__ == '__main__':
    heat_exchanger()
    greenhouse()
    heat_station()
    pool_hall()
    refurb_bench()
    ewaste_bin()
    ewaste_fill()
    hooklift()
    hooklift_arm()
    server_pallet()
    tomato_crate()
