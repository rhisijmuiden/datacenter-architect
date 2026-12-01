"""Builds the game's power rooms in high detail (own models, CC0 like the game).

    python3 tools/models/blender/power.py game/assets/models/made

- transformer: a cast-resin (dry-type) 2.5 MVA transformer (2 x 2 cells) inside a steel enclosure with perforated
  side panels and a coarse mesh guard at the front, so the three coils, the laminated core, the clamping frame, the
  HV delta links, tap links, LV busbars, temperature relay, cooling fans and the HV cable terminations show.
- switchgear: a main switchboard line-up (2 x 1 cells): incomer with an air circuit breaker (ON/OFF buttons, spring
  and position windows, racking hole), metering section with a power analyser and protection relay, two outgoing
  sections with moulded-case breakers on rotary handles, a mimic diagram along the whole board, pilot lamps per
  phase, busbar chamber with vents and lifting eyes, and the incoming cables from the ladder above.
- ups: a modular UPS (2 x 1 cells): bypass/IO cabinet with the manual bypass switch, control cabinet with touch
  screen, status bar and EPO button, and hot-swap power modules with handles, vents and status LEDs.
- battery: an open VRLA battery rack (1 x 1 cell): four tiers of 12 V blocks with terminal covers, interconnect links,
  block numbers and monitoring sensors, spill trays and a DC breaker box on top.
- battery_li: a lithium-ion battery cabinet (1 x 1 cell): rack of modules with SOC LEDs, a master BMS with display,
  DC breaker and string cabling.
- *_far: plain low-poly versions the game shows from further away (Options › Graphics › Detail).
- power_ladder / power_hanger / busduct / busduct_far / power_mat / power_signs / power_signs_out / extinguisher /
  eyewash / sld_board / epo_station: room furniture the game lays out (WorldView.PowerRooms).

Screens use materials screen_meter / screen_ups / screen_bms; each screen's UV square is shifted along U by its
number (like control.py), and the game swaps in the animated shader of World/Screens.cs.
"""
import os, sys, math, random
sys.path.insert(0, os.path.dirname(__file__))
from kit import *
from common import material
from mathutils import Vector as V

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

PALETTE.update({
    'resin': ((0.24, 0.3, 0.36, 1), 0.0, 0.32),          # cast-resin coil, glossy blue-grey
    'resin_dark': ((0.15, 0.18, 0.22, 1), 0.0, 0.4),
    'core': ((0.2, 0.21, 0.22, 1), 0.65, 0.42),           # laminated transformer core
    'battery_case': ((0.14, 0.15, 0.16, 1), 0.0, 0.55),
    'battery_lid': ((0.28, 0.29, 0.3, 1), 0.0, 0.5),
    'term_red': ((0.78, 0.1, 0.08, 1), 0.0, 0.45),
    'term_black': ((0.04, 0.04, 0.045, 1), 0.0, 0.5),
    'busway': ((0.58, 0.6, 0.62, 1), 0.3, 0.45),
    'sign_green': ((0.05, 0.52, 0.3, 1), 0.0, 0.45),
    'paint_ral7035': ((0.8, 0.81, 0.79, 1), 0.0, 0.45),   # switchboard light grey
    'perf': ((0.06, 0.065, 0.07, 1), 0.2, 0.6),           # dark recess behind perforation
})

_screen_no = [0]


def screen(w, h, loc, kind):
    """A lit screen facing -Y; its UV square is shifted along U by a running number (seed for the shader)."""
    bpy.ops.mesh.primitive_plane_add(size=1, location=loc, rotation=(math.radians(90), 0, 0))
    ob = bpy.context.view_layer.objects.active
    ob.scale = (w, h, 1)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    n = _screen_no[0]; _screen_no[0] += 1
    for d in ob.data.uv_layers.active.data:
        d.uv = (d.uv[0] + n, d.uv[1])
    ob.data.materials.append(material('screen_' + kind, (0.05, 0.08, 0.1, 1), 0, 0.2))
    return ob


def warning_sign(o, loc, size=0.08):
    """Yellow 'high voltage' triangle: a yellow plate with a black border and a lightning stroke."""
    o.append(box((size, 0.004, size * 0.87), loc, 'paint_dark', 0))
    o.append(box((size * 0.86, 0.004, size * 0.74), loc + V((0, -0.002, 0)), 'hazard', 0))
    o.append(box((size * 0.1, 0.004, size * 0.5), loc + V((0, -0.004, 0)), 'paint_dark', 0, (0, math.radians(25), 0)))


def round_sign(o, loc, r, m, face_y=-1):
    """A round mandatory (blue) or prohibition (red ring) sign as a flat disc."""
    o.append(cyl(r, 0.004, loc, m, 20, (math.radians(90), 0, 0), 0))
    o.append(cyl(r * 0.55, 0.004, loc + V((0, face_y * 0.002, 0)), 'paint_white', 16, (math.radians(90), 0, 0), 0))


def lamp(o, loc, m):
    """Pilot lamp: chrome ring with a coloured lens."""
    o.append(cyl(0.017, 0.016, loc, 'steel', 14, (math.radians(90), 0, 0), 0.002))
    o.append(cyl(0.012, 0.012, loc + V((0, -0.01, 0)), m, 14, (math.radians(90), 0, 0), 0.003))


def hinge_pins(o, x, y, z0, z1):
    for z in (z0, z1):
        o.append(cyl(0.011, 0.07, V((x, y, z)), 'steel', 8))


def handle(o, x, y, z):
    """Swing handle with lock barrel."""
    o.append(box((0.03, 0.02, 0.16), V((x, y - 0.01, z)), 'dark_steel', 0.006))
    o.append(box((0.022, 0.03, 0.12), V((x, y - 0.03, z - 0.01)), 'steel', 0.006))
    o.append(cyl(0.009, 0.01, V((x, y - 0.046, z + 0.06)), 'steel', 8, (math.radians(90), 0, 0), 0))


def slots(o, x0, x1, z0, z1, y, nx, nz, w=0.006, h=0.03):
    """A field of dark ventilation slots on a door."""
    for i in range(nx):
        for k in range(nz):
            x = x0 + (x1 - x0) * (i + 0.5) / nx
            z = z0 + (z1 - z0) * (k + 0.5) / nz
            o.append(box((w, 0.004, h), V((x, y, z)), 'perf', 0))


def label(o, loc, w=0.12, h=0.035):
    o.append(box((w, 0.003, h), loc, 'label', 0))


def rotary(o, loc, red=False):
    """Rotary handle of a moulded-case breaker or isolator (yellow plate + red handle for an isolator)."""
    plate = 'hazard' if red else 'paint_dark'
    o.append(box((0.09, 0.006, 0.09), loc, plate, 0.004))
    o.append(cyl(0.03, 0.02, loc + V((0, -0.012, 0)), 'paint_dark' if not red else 'red_paint', 16, (math.radians(90), 0, 0), 0.004))
    o.append(box((0.016, 0.03, 0.075), loc + V((0, -0.03, 0)), 'paint_dark' if not red else 'red_paint', 0.005, (0, math.radians(35), 0)))


def cable_up(o, start, top_z, r=0.022, lean=0.0, m='cable_dark'):
    """A thick cable from a gland up to the ladder above, with a soft bend."""
    pts = [start, start + V((0, 0.02, 0.12)), start + V((lean * 0.5, 0.05, (top_z - start.z) * 0.55)), V((start.x + lean, start.y + 0.08, top_z))]
    o.append(tube_path(smooth(pts, 3), r, m, 8))


LADDER_Z = 2.78   # height of the power cable ladders and busduct in the rooms (game: WorldView.PowerRooms)


# ---------------------------------------------------------------- transformer
def transformer():
    reset(); o = []
    rnd = random.Random('trafo')
    W, D, H = 1.96, 1.9, 2.3
    hx, hy = W / 2, D / 2
    # plinth and base channels on anti-vibration pads
    o.append(box((W, D, 0.06), V((0, 0, 0.03)), 'concrete', 0.01))
    # enclosure frame: corner posts, roof, plinth rails
    for x in (-hx + 0.025, hx - 0.025):
        for y in (-hy + 0.025, hy - 0.025):
            o.append(box((0.05, 0.05, H - 0.06), V((x, y, 0.06 + (H - 0.06) / 2)), 'paint_ral7035', 0.006))
    o.append(box((W, D, 0.05), V((0, 0, H + 0.025)), 'paint_ral7035', 0.01))
    for k in range(7):                                                                         # roof vent slats
        o.append(box((W - 0.3, 0.06, 0.03), V((0, -0.6 + k * 0.2, H + 0.065)), 'paint_grey', 0.005))
    for y in (-hy + 0.03, hy - 0.03):
        o.append(box((W, 0.04, 0.08), V((0, y, 0.1)), 'paint_ral7035', 0.005))
    # side and back panels: perforated, with a dark recess so the inside reads as shade
    for sx in (-1, 1):
        o.append(box((0.02, D - 0.1, H - 0.2), V((sx * (hx - 0.02), 0, 0.12 + (H - 0.2) / 2)), 'paint_ral7035', 0.004))
        for i in range(14):
            for k in range(5):
                o.append(box((0.006, 0.08, 0.008), V((sx * (hx - 0.004), -0.72 + i * 0.11, 1.3 + k * 0.08)), 'perf', 0))
                o.append(box((0.006, 0.08, 0.008), V((sx * (hx - 0.004), -0.72 + i * 0.11, 0.35 + k * 0.08)), 'perf', 0))
    o.append(box((W - 0.1, 0.02, H - 0.2), V((0, hy - 0.02, 0.12 + (H - 0.2) / 2)), 'paint_ral7035', 0.004))
    # front mesh guard: a frame with coarse wire mesh, see-through to the coils
    fy = -hy + 0.02
    o.append(box((W - 0.1, 0.03, 0.04), V((0, fy, 0.2)), 'paint_ral7035', 0.004))
    o.append(box((W - 0.1, 0.03, 0.04), V((0, fy, H - 0.08)), 'paint_ral7035', 0.004))
    o.append(box((0.04, 0.03, H - 0.3), V((0, fy, H / 2 + 0.06)), 'paint_ral7035', 0.004))
    for i in range(34):
        x = -hx + 0.08 + i * (W - 0.16) / 33
        o.append(box((0.004, 0.004, H - 0.32), V((x, fy - 0.01, H / 2 + 0.06)), 'dark_steel', 0))
    for k in range(38):
        z = 0.22 + k * (H - 0.32) / 37
        o.append(box((W - 0.14, 0.004, 0.004), V((0, fy - 0.014, z)), 'dark_steel', 0))
    # guard locks, warning sign and rating plate on the guard
    for x in (-0.5, 0.5):
        o.append(box((0.04, 0.03, 0.06), V((x, fy - 0.03, 1.2)), 'hazard', 0.004))
        o.append(cyl(0.008, 0.01, V((x, fy - 0.05, 1.21)), 'steel', 8, (math.radians(90), 0, 0), 0))
    warning_sign(o, V((-0.45, fy - 0.03, 1.6)), 0.22)
    o.append(box((0.24, 0.006, 0.1), V((-0.45, fy - 0.03, 1.4)), 'paint_white', 0.002))
    for k in range(3):
        o.append(box((0.18, 0.003, 0.012), V((-0.45, fy - 0.035, 1.42 - k * 0.025)), 'paint_dark', 0))
    o.append(box((0.2, 0.006, 0.12), V((0.45, fy - 0.03, 1.55)), 'steel', 0.002))                   # rating plate
    for k in range(5):
        o.append(box((0.16, 0.003, 0.008), V((0.45, fy - 0.034, 1.59 - k * 0.018)), 'paint_dark', 0))

    # ---- the transformer itself: base frame on wheels, core, coils, clamping frame
    for x in (-0.6, 0.6):
        o.append(box((0.1, 1.3, 0.12), V((x, 0, 0.2)), 'paint_dark', 0.008))
        for y in (-0.5, 0.5):
            o.append(cyl(0.06, 0.05, V((x, y, 0.12)), 'dark_steel', 16, (0, math.radians(90), 0)))
    o.append(box((1.5, 0.12, 0.14), V((0, -0.22, 0.33)), 'paint_dark', 0.008))
    o.append(box((1.5, 0.12, 0.14), V((0, 0.22, 0.33)), 'paint_dark', 0.008))
    # laminated core: lower and upper yoke with stepped laminations, three legs inside the coils
    for z in (0.47, 1.83):
        for k in range(5):
            o.append(box((1.42, 0.28 - k * 0.04, 0.24), V((0, 0, z)), 'core', 0.002))
    # clamping frames (painted channels with bolts) over the yokes
    for z in (0.47, 1.83):
        for y in (-0.17, 0.17):
            o.append(box((1.52, 0.03, 0.28), V((0, y, z)), 'paint_dark', 0.004))
            for k in range(7):
                o.append(cyl(0.012, 0.03, V((-0.66 + k * 0.22, y - 0.02 * (1 if y < 0 else -1), z)), 'steel', 8, (math.radians(90), 0, 0), 0))
    for x in (-0.68, 0.68):                                                                     # tie rods between the yokes
        o.append(cyl(0.012, 1.36, V((x, -0.2, 1.15)), 'steel', 8))
        o.append(cyl(0.012, 1.36, V((x, 0.2, 1.15)), 'steel', 8))
    for x in (-0.6, 0.6):                                                                       # lifting lugs
        o.append(torus(0.04, 0.012, V((x, 0, 2.03)), 'paint_dark', (math.radians(90), 0, 0), 12, 6))
    # three coils: outer HV winding in cast resin with cooling-duct grooves, inner LV winding showing at top
    for i, x in enumerate((-0.47, 0, 0.47)):
        o.append(cyl(0.215, 1.12, V((x, 0, 1.15)), 'resin', 40, bevel=0.02))
        for k in range(4):
            o.append(torus(0.216, 0.006, V((x, 0, 0.7 + k * 0.3)), 'resin_dark', major=40, minor=4))
        o.append(cyl(0.16, 1.18, V((x, 0, 1.15)), 'resin_dark', 32, bevel=0.01))
        o.append(cyl(0.09, 1.25, V((x, 0, 1.15)), 'core', 16, bevel=0))
        for z in (0.58, 1.72):                                                                  # spacer blocks
            for a in range(6):
                ang = a * math.pi / 3
                o.append(box((0.04, 0.03, 0.04), V((x + math.cos(ang) * 0.19, math.sin(ang) * 0.19, z)), 'paint_dark', 0.004))
        # HV terminals: cast-in bushings at the front top and bottom
        for z in (1.6, 0.72):
            o.append(cyl(0.022, 0.08, V((x, -0.23, z)), 'resin_dark', 12, (math.radians(90), 0, 0)))
            o.append(cyl(0.014, 0.05, V((x, -0.29, z)), 'copper', 8, (math.radians(90), 0, 0), 0))
        # tap links: a small panel of studs in the middle of the coil front with one copper link
        o.append(box((0.1, 0.02, 0.16), V((x, -0.222, 1.15)), 'resin_dark', 0.004))
        for k in range(5):
            o.append(cyl(0.008, 0.02, V((x - 0.03 + (k % 2) * 0.06, -0.235, 1.09 + k * 0.03)), 'copper', 8, (math.radians(90), 0, 0), 0))
        o.append(box((0.07, 0.008, 0.012), V((x, -0.242, 1.15 + (i - 1) * 0.03)), 'copper', 0.002))
        o.append(box((0.08, 0.003, 0.02), V((x, -0.233, 1.25)), 'label', 0))
        # PT100 sensor lead from the top of each LV winding to the relay
        o.append(tube_path(smooth([V((x, -0.12, 1.75)), V((x, -0.12, 1.98)), V((x + 0.2, -0.3, 2.02)), V((0.78, -0.55, 1.92))], 3), 0.004, 'paint_white', 5))
    # HV delta links: copper tubes in insulating sleeves between the coils' terminals
    o.append(tube_path([V((-0.47, -0.3, 1.6)), V((-0.47, -0.36, 1.6)), V((-0.47, -0.36, 0.72)), V((-0.47, -0.3, 0.72))], 0.012, 'term_red', 8))
    o.append(tube_path([V((0, -0.3, 1.6)), V((-0.2, -0.38, 1.6)), V((-0.42, -0.38, 0.76)), V((-0.47, -0.3, 0.72))], 0.012, 'term_red', 8))
    o.append(tube_path([V((0.47, -0.3, 1.6)), V((0.25, -0.4, 1.6)), V((0.05, -0.4, 0.76)), V((0, -0.3, 0.72))], 0.012, 'term_red', 8))
    o.append(tube_path([V((-0.47, -0.3, 1.6)), V((-0.47, -0.42, 1.68)), V((0.47, -0.42, 1.68)), V((0.47, -0.3, 0.72))], 0.012, 'term_red', 8))
    # HV cables from the ceiling, with heat-shrink stress cones down to the top terminals
    for x in (-0.47, 0, 0.47):
        o.append(cyl(0.025, 0.25, V((x, -0.34, 1.78)), 'term_red', 12, bevel=0.005))
        for k in range(3):
            o.append(cyl(0.04, 0.02, V((x, -0.34, 1.86 + k * 0.05)), 'term_red', 14, bevel=0.004))
        o.append(cyl(0.022, H - 1.92 + 1.0, V((x, -0.34, 1.93 + (H - 1.92 + 1.0) / 2)), 'cable_dark', 10, bevel=0))
    # LV busbars: flat copper bars from the back of the coils up through the roof into the busduct
    for i, x in enumerate((-0.47, 0, 0.47)):
        for b in range(2):
            o.append(box((0.08, 0.012, 0.3), V((x, 0.23 + b * 0.02, 1.85)), 'copper', 0.002))
        o.append(box((0.08, 0.012, 0.32), V((x * 0.25, 0.42 + i * 0.03, 2.1)), 'copper', 0.002))
        o.append(box(((abs(x) * 0.75 + 0.08), 0.012, 0.06), V((x * 0.625, 0.25 + i * 0.03 * 0 + 0.17, 1.98)), 'copper', 0.002))
    o.append(box((0.08, 0.012, 0.32), V((0.18, 0.51, 2.1)), 'copper', 0.002))                    # neutral
    o.append(box((0.5, 0.28, 0.5), V((0, 0.47, H + 0.3)), 'busway', 0.01))                        # busduct flange box on the roof
    o.append(box((0.4, 0.22, LADDER_Z - H - 0.3), V((0, 0.47, H + 0.55 + (LADDER_Z - H - 0.3) / 2 - 0.25)), 'busway', 0.01))
    # temperature relay box and earthing
    o.append(box((0.16, 0.08, 0.22), V((0.78, -0.62, 1.75)), 'paint_ral7035', 0.008))
    o.append(screen(0.1, 0.045, V((0.78, -0.665, 1.8)), 'meter'))
    for k, m in enumerate(('glow_ok', 'glow_power', 'paint_dark')):
        lamp(o, V((0.74 + k * 0.04, -0.665, 1.69)), m)
    o.append(box((0.5, 0.025, 0.05), V((0.3, 0.6, 0.14)), 'copper', 0.004))                       # earth bar
    o.append(tube_path([V((0.55, 0.6, 0.14)), V((0.62, 0.4, 0.2)), V((0.6, 0.22, 0.3))], 0.008, 'paint_green', 6))
    # cross-flow cooling fans under the coils
    for x in (-0.47, 0, 0.47):
        o.append(box((0.36, 0.1, 0.09), V((x, -0.3, 0.3)), 'paint_dark', 0.01))
        for k in range(5):
            o.append(box((0.32, 0.004, 0.006), V((x, -0.352, 0.27 + k * 0.014)), 'dark_steel', 0))
    save(P('transformer'), o)


def transformer_far():
    reset(); o = []
    W, D, H = 1.96, 1.9, 2.3
    o.append(box((W, D, H), V((0, 0, H / 2)), 'paint_ral7035', 0.02))
    o.append(box((W - 0.12, 0.01, H - 0.3), V((0, -D / 2 - 0.003, H / 2 + 0.05)), 'paint_dark', 0))
    for x in (-0.47, 0, 0.47):
        o.append(box((0.4, 0.01, 1.1), V((x, -D / 2 - 0.008, 1.15)), 'resin', 0))
    o.append(box((0.22, 0.01, 0.19), V((-0.45, -D / 2 - 0.012, 1.6)), 'hazard', 0))
    o.append(box((0.4, 0.22, LADDER_Z - H), V((0, 0.47, H + (LADDER_Z - H) / 2)), 'busway', 0))
    save(P('transformer_far'), o)


# ---------------------------------------------------------------- switchgear
SG_W, SG_D, SG_H, SG_N = 0.48, 0.8, 2.15, 4


def switchgear():
    reset(); o = []
    rnd = random.Random('msb')
    n, w, d, h = SG_N, SG_W, SG_D, SG_H
    X0 = -n * w / 2
    fy = -d / 2
    base = 0.1
    o.append(box((n * w, d, base), V((0, 0, base / 2)), 'paint_dark', 0.008))                      # base channel
    o.append(box((n * w + 0.02, d + 0.02, 0.06), V((0, 0, base + h + 0.03)), 'paint_ral7035', 0.008))
    # busbar chamber canopy with vents
    o.append(box((n * w, d * 0.5, 0.16), V((0, d * 0.22, base + h + 0.14)), 'paint_ral7035', 0.01))
    for i in range(n):
        o += louvres(w - 0.14, 0.09, V((X0 + w * (i + 0.5), d * 0.22 - d * 0.25 - 0.002, base + h + 0.14)), '-Y', 3, 'paint_ral7035', 'perf', 0.02)
    for x in (X0 + 0.12, -X0 - 0.12):                                                            # lifting eyes
        o.append(torus(0.035, 0.01, V((x, 0, base + h + 0.1)), 'steel', (math.radians(90), 0, 0), 12, 6))
    for i in range(n):
        x = X0 + w * (i + 0.5)
        o.append(box((w - 0.006, d, h), V((x, 0, base + h / 2)), 'paint_ral7035', 0.006))
        # three doors per section: top (instruments), middle (device), bottom (cables)
        doors = [(1.6, 2.1), (0.6, 1.58), (0.06, 0.58)]
        for z0, z1 in doors:
            o.append(box((w - 0.04, 0.014, z1 - z0 - 0.012), V((x, fy - 0.006, base + (z0 + z1) / 2)), 'paint_ral7035', 0.004))
            hinge_pins(o, x - w / 2 + 0.03, fy - 0.014, base + z0 + 0.08, base + z1 - 0.08)
            o.append(cyl(0.011, 0.012, V((x + w / 2 - 0.05, fy - 0.018, base + (z0 + z1) / 2)), 'paint_dark', 10, (math.radians(90), 0, 0), 0))   # quarter-turn lock
        o.append(box((0.14, 0.003, 0.035), V((x, fy - 0.015, base + 2.05)), 'label', 0))           # section label
        o.append(box((0.1, 0.002, 0.008), V((x, fy - 0.017, base + 2.05)), 'paint_dark', 0))
        if i == 0:
            # incomer: power analyser, pilot lamps per phase, and the ACB in its door cut-out
            o.append(box((0.13, 0.02, 0.13), V((x - 0.07, fy - 0.02, base + 1.85)), 'paint_dark', 0.004))
            o.append(screen(0.1, 0.075, V((x - 0.07, fy - 0.031, base + 1.865)), 'meter'))
            for k in range(4):
                o.append(box((0.016, 0.006, 0.01), V((x - 0.106 + k * 0.024, fy - 0.031, base + 1.805)), 'paint_grey', 0))
            for k, m in enumerate(('glow_alert', 'glow_power', 'glow_cooling')):
                lamp(o, V((x + 0.1, fy - 0.02, base + 1.92 - k * 0.06)), m)
            o.append(box((0.34, 0.02, 0.34), V((x, fy - 0.02, base + 1.1)), 'paint_dark', 0.01))      # ACB fascia
            o.append(box((0.3, 0.006, 0.3), V((x, fy - 0.031, base + 1.1)), 'paint_dark', 0.004))
            o.append(box((0.05, 0.012, 0.03), V((x - 0.06, fy - 0.035, base + 1.18)), 'glow_ok', 0.004))      # ON
            o.append(box((0.05, 0.012, 0.03), V((x + 0.06, fy - 0.035, base + 1.18)), 'term_red', 0.004))     # OFF
            o.append(box((0.04, 0.004, 0.022), V((x - 0.06, fy - 0.041, base + 1.18)), 'paint_white', 0))
            o.append(box((0.06, 0.008, 0.03), V((x - 0.07, fy - 0.036, base + 1.09)), 'hazard', 0.002))       # spring charged
            o.append(box((0.06, 0.008, 0.03), V((x + 0.07, fy - 0.036, base + 1.09)), 'glow_ok', 0.002))      # closed
            o.append(box((0.03, 0.04, 0.1), V((x + 0.11, fy - 0.05, base + 1.0)), 'paint_dark', 0.008))       # charging lever
            o.append(cyl(0.018, 0.01, V((x, fy - 0.036, base + 0.98)), 'dark_steel', 12, (math.radians(90), 0, 0), 0))   # racking hole
            o.append(box((0.12, 0.006, 0.02), V((x, fy - 0.036, base + 0.98 - 0.04)), 'paint_white', 0))
            o.append(box((0.2, 0.004, 0.04), V((x, fy - 0.035, base + 1.25)), 'label', 0))
            slots(o, x - 0.15, x + 0.15, base + 0.12, base + 0.5, fy - 0.014, 6, 5)
        elif i == 1:
            # metering and protection: relay with LEDs and a display, selector switches, test block, more meters
            o.append(box((0.2, 0.03, 0.18), V((x, fy - 0.02, base + 1.84)), 'paint_dark', 0.004))
            o.append(screen(0.1, 0.05, V((x - 0.03, fy - 0.036, base + 1.88)), 'meter'))
            for k in range(6):
                o.append(led((0.008, 0.004, 0.008), V((x + 0.06, fy - 0.037, base + 1.92 - k * 0.018)), 'led_status' if k < 2 else 'paint_grey', rnd))
            for k in range(5):
                o.append(box((0.014, 0.006, 0.01), V((x - 0.06 + k * 0.022, fy - 0.037, base + 1.8)), 'paint_grey', 0))
            for k in range(3):
                rotary(o, V((x - 0.13 + k * 0.13, fy - 0.017, base + 1.35)))
                label(o, V((x - 0.13 + k * 0.13, fy - 0.016, base + 1.27)), 0.1, 0.02)
            for k in range(2):
                o.append(box((0.1, 0.02, 0.1), V((x - 0.07 + k * 0.14, fy - 0.02, base + 1.06)), 'paint_dark', 0.004))
                o.append(screen(0.07, 0.05, V((x - 0.07 + k * 0.14, fy - 0.031, base + 1.07)), 'meter'))
            o.append(box((0.14, 0.03, 0.05), V((x, fy - 0.02, base + 0.85)), 'paint_white', 0.004))      # test block
            slots(o, x - 0.15, x + 0.15, base + 0.12, base + 0.5, fy - 0.014, 6, 5)
        else:
            # outgoing feeders: four MCCBs on rotary handles per section, each with its feeder label and lamp
            for k in range(4):
                z = base + 0.72 + k * 0.22
                rotary(o, V((x - 0.06, fy - 0.017, z)))
                label(o, V((x + 0.11, fy - 0.016, z + 0.02)), 0.12, 0.03)
                lamp(o, V((x + 0.11, fy - 0.015, z - 0.04)), 'glow_ok' if rnd.random() > 0.15 else 'paint_dark')
            for k in range(2):
                o.append(box((0.1, 0.02, 0.1), V((x - 0.07 + k * 0.14, fy - 0.02, base + 1.84)), 'paint_dark', 0.004))
                o.append(screen(0.07, 0.05, V((x - 0.07 + k * 0.14, fy - 0.031, base + 1.85)), 'meter'))
            slots(o, x - 0.15, x + 0.15, base + 0.12, base + 0.5, fy - 0.014, 6, 5)
        warning_sign(o, V((x + 0.14, fy - 0.016, base + 0.4)), 0.07)
        o.append(box((w - 0.05, 0.006, 0.045), V((x, fy - 0.004, base + 0.03)), 'dark_steel', 0.002))   # kick plate
    # mimic diagram: the busbar across the whole board, a drop per feeder with its breaker square
    mz = base + 1.66
    o.append(box((n * w - 0.1, 0.004, 0.012), V((0, fy - 0.016, mz)), 'term_red', 0))
    for i in range(n):
        x = X0 + w * (i + 0.5)
        drops = (0,) if i < 2 else (-0.12, 0.0, 0.12)
        for dx in drops:
            o.append(box((0.006, 0.004, 0.05), V((x + dx, fy - 0.016, mz - 0.03)), 'term_red', 0))
            o.append(box((0.018, 0.004, 0.018), V((x + dx, fy - 0.017, mz - 0.065)), 'glow_ok' if rnd.random() > 0.1 else 'glow_alert', 0))
    o.append(box((0.006, 0.004, 0.06), V((X0 + w * 0.5, fy - 0.016, mz + 0.03)), 'term_red', 0))      # incomer up to the transformer
    # side end panels with handles, earth bar
    for sx in (-1, 1):
        o.append(box((0.012, d - 0.06, h - 0.1), V((sx * (n * w / 2 + 0.004), 0, base + h / 2)), 'paint_ral7035', 0.003))
    o.append(box((n * w - 0.2, 0.02, 0.03), V((0, d / 2 - 0.05, base + 0.08)), 'copper', 0.003))
    # incoming cables from the ladder: a bundle into the incomer top, smaller ones into the feeders
    for k in range(4):
        cable_up(o, V((X0 + 0.12 + k * 0.08, -0.05, base + h + 0.22)), LADDER_Z, 0.024, 0.02 * (k - 1.5))
        o.append(cyl(0.035, 0.03, V((X0 + 0.12 + k * 0.08, -0.05, base + h + 0.22)), 'dark_steel', 12))
    for i in range(2, n):
        x = X0 + w * (i + 0.5)
        for k in range(3):
            cable_up(o, V((x - 0.1 + k * 0.1, 0.05, base + h + 0.08)), LADDER_Z, 0.014, 0.0)
    save(P('switchgear'), o)


def switchgear_far():
    reset(); o = []
    n, w, d, h = SG_N, SG_W, SG_D, SG_H
    o.append(box((n * w, d, h + 0.1), V((0, 0, (h + 0.1) / 2)), 'paint_ral7035', 0.01))
    o.append(box((n * w, d * 0.5, 0.16), V((0, d * 0.22, h + 0.18)), 'paint_ral7035', 0))
    for i in range(n):
        x = -n * w / 2 + w * (i + 0.5)
        o.append(box((0.3, 0.01, 0.28), V((x, -d / 2 - 0.004, 1.2)), 'paint_dark', 0))
        o.append(box((0.2, 0.01, 0.1), V((x, -d / 2 - 0.004, 1.95)), 'paint_dark', 0))
    o.append(box((n * w - 0.1, 0.01, 0.012), V((0, -d / 2 - 0.006, 1.76)), 'term_red', 0))
    o.append(box((0.4, 0.2, LADDER_Z - h - 0.2), V((-n * w / 2 + 0.24, -0.02, h + 0.2 + (LADDER_Z - h - 0.2) / 2)), 'cable_dark', 0))
    save(P('switchgear_far'), o)


# ---------------------------------------------------------------- UPS
UPS_W, UPS_D, UPS_H, UPS_N = 0.62, 0.85, 2.0, 3


def power_module(o, x, y, z, w, rnd):
    """A hot-swap power module: face plate with handles, vent grille, two status LEDs and a label."""
    o.append(box((w, 0.02, 0.11), V((x, y, z)), 'paint_dark', 0.004))
    for sx in (-1, 1):
        o.append(tube_path([V((x + sx * (w / 2 - 0.03), y - 0.01, z - 0.035)), V((x + sx * (w / 2 - 0.03), y - 0.035, z - 0.03)),
                            V((x + sx * (w / 2 - 0.03), y - 0.035, z + 0.03)), V((x + sx * (w / 2 - 0.03), y - 0.01, z + 0.035))], 0.005, 'steel', 6))
    for k in range(14):
        o.append(box((0.008, 0.004, 0.07), V((x - w / 2 + 0.09 + k * 0.022, y - 0.011, z)), 'perf', 0))
    o.append(led((0.012, 0.004, 0.008), V((x + w / 2 - 0.08, y - 0.012, z + 0.025)), 'led_status', rnd))
    o.append(led((0.012, 0.004, 0.008), V((x + w / 2 - 0.08, y - 0.012, z + 0.005)), 'led_status', rnd))
    o.append(box((0.05, 0.003, 0.016), V((x + w / 2 - 0.08, y - 0.011, z - 0.025)), 'label', 0))


def ups():
    reset(); o = []
    rnd = random.Random('ups')
    n, w, d, h = UPS_N, UPS_W, UPS_D, UPS_H
    X0 = -n * w / 2
    fy = -d / 2
    base = 0.08
    o.append(box((n * w, d, base), V((0, 0, base / 2)), 'paint_dark', 0.008))
    for i in range(n):
        x = X0 + w * (i + 0.5)
        o.append(box((w - 0.008, d, h), V((x, 0, base + h / 2)), 'paint_dark', 0.012))
        hinge_pins(o, x - w / 2 + 0.03, fy - 0.01, base + 0.3, base + h - 0.3)
        if i == 0:
            # bypass and I/O cabinet: closed door with vents, the manual bypass switch behind a window, labels
            o.append(box((w - 0.04, 0.016, h - 0.06), V((x, fy - 0.006, base + h / 2)), 'paint_dark', 0.006))
            o.append(box((0.3, 0.012, 0.3), V((x, fy - 0.014, base + 1.2)), 'glass', 0.004))
            rotary(o, V((x, fy - 0.02, base + 1.2)), red=True)
            label(o, V((x, fy - 0.016, base + 1.02)), 0.2, 0.03)
            for k, m in enumerate(('glow_ok', 'paint_grey', 'glow_power')):
                lamp(o, V((x - 0.08 + k * 0.08, fy - 0.016, base + 1.45)), m)
            slots(o, x - 0.22, x + 0.22, base + 0.12, base + 0.75, fy - 0.016, 9, 7)
            slots(o, x - 0.22, x + 0.22, base + 1.55, base + 1.88, fy - 0.016, 9, 4)
            warning_sign(o, V((x + 0.17, fy - 0.016, base + 0.92)), 0.08)
            handle(o, x + w / 2 - 0.07, fy - 0.01, base + 1.0)
        elif i == 1:
            # control cabinet: touch screen with the UPS mimic, status bar, EPO under a flap, then power modules
            o.append(box((w - 0.04, 0.016, 0.62), V((x, fy - 0.006, base + h - 0.34)), 'paint_dark', 0.006))
            o.append(box((0.3, 0.02, 0.22), V((x, fy - 0.018, base + 1.72)), 'paint_grey', 0.01))
            o.append(screen(0.27, 0.18, V((x, fy - 0.029, base + 1.72)), 'ups'))
            o.append(box((w - 0.1, 0.01, 0.02), V((x, fy - 0.016, base + h - 0.06)), 'glow_ok', 0.002))
            o.append(box((0.07, 0.03, 0.07), V((x + 0.2, fy - 0.025, base + 1.5)), 'hazard', 0.006))
            o.append(cyl(0.02, 0.02, V((x + 0.2, fy - 0.045, base + 1.5)), 'term_red', 14, (math.radians(90), 0, 0), 0.006))
            o.append(box((0.08, 0.04, 0.08), V((x + 0.2, fy - 0.05, base + 1.5)), 'glass', 0.004))
            for k in range(3):
                o.append(box((0.03, 0.006, 0.014), V((x - 0.12 + k * 0.04, fy - 0.018, base + 1.55)), 'paint_grey', 0))
            for k in range(9):
                power_module(o, x, fy - 0.004, base + 0.12 + k * 0.125, w - 0.08, rnd)
        else:
            # power modules from top to bottom, two blank plates and a battery breaker
            for k in range(12):
                z = base + 0.12 + k * 0.125
                if k in (10,):
                    o.append(box((w - 0.08, 0.02, 0.11), V((x, fy - 0.004, z)), 'paint_grey', 0.004))
                    continue
                if k == 11:
                    o.append(box((w - 0.08, 0.02, 0.11), V((x, fy - 0.004, z)), 'paint_grey', 0.004))
                    rotary(o, V((x - 0.15, fy - 0.016, z)))
                    label(o, V((x + 0.05, fy - 0.016, z)), 0.16, 0.03)
                    continue
                power_module(o, x, fy - 0.004, z, w - 0.08, rnd)
        o.append(box((0.16, 0.003, 0.04), V((x, fy - 0.017, base + h - 0.12)), 'label', 0))
    o.append(box((n * w + 0.02, d + 0.02, 0.04), V((0, 0, base + h + 0.02)), 'paint_dark', 0.006))
    o.append(box((n * w + 0.022, 0.012, 0.04), V((0, fy - 0.006, base + h - 0.02)), 'accent_power', 0.003))   # amber band (power)
    # top vents and cable entry
    for i in range(n):
        o += louvres(w - 0.2, 0.3, V((X0 + w * (i + 0.5), 0.15, base + h + 0.045)), '-Y', 0, 'paint_grey', 'perf', 0.004)[:1]
    for k in range(6):
        x = X0 + 0.15 + k * 0.08
        o.append(cyl(0.03, 0.03, V((x, 0.1, base + h + 0.05)), 'dark_steel', 12))
        cable_up(o, V((x, 0.1, base + h + 0.05)), LADDER_Z, 0.02, 0.01 * (k - 2.5))
    for sx in (-1, 1):
        o.append(box((0.012, d - 0.08, h - 0.1), V((sx * (n * w / 2 + 0.004), 0, base + h / 2)), 'paint_dark', 0.003))
    save(P('ups'), o)


def ups_far():
    reset(); o = []
    n, w, d, h = UPS_N, UPS_W, UPS_D, UPS_H
    o.append(box((n * w, d, h + 0.1), V((0, 0, (h + 0.1) / 2)), 'paint_dark', 0.01))
    o.append(box((n * w + 0.02, 0.01, 0.04), V((0, -d / 2 - 0.004, h + 0.06)), 'accent_power', 0))
    o.append(box((0.26, 0.01, 0.17), V((0, -d / 2 - 0.006, 1.8)), 'glow_cooling', 0))
    for k in range(10):
        o.append(box(((n - 1) * w - 0.1, 0.01, 0.1), V((w / 2, -d / 2 - 0.004, 0.2 + k * 0.125)), 'paint_grey', 0))
    o.append(box((0.5, 0.2, LADDER_Z - h - 0.1), V((-0.5, 0.1, h + 0.1 + (LADDER_Z - h - 0.1) / 2)), 'cable_dark', 0))
    save(P('ups_far'), o)


# ---------------------------------------------------------------- batteries
def vrla_block(o, x, y, z, num, rnd):
    """One 12 V VRLA block: case, lid, two terminals with red/black covers, a number label and a monitoring sensor."""
    bw, bd, bh = 0.165, 0.26, 0.215
    o.append(box((bw, bd, bh), V((x, y, z + bh / 2)), 'battery_case', 0.006))
    o.append(box((bw + 0.004, bd + 0.004, 0.03), V((x, y, z + bh - 0.01)), 'battery_lid', 0.004))
    o.append(box((bw * 0.7, 0.003, 0.05), V((x, y - bd / 2 - 0.002, z + bh * 0.55)), 'label', 0))
    o.append(box((0.04, 0.003, 0.025), V((x - bw * 0.25, y - bd / 2 - 0.003, z + bh * 0.25)), 'paint_white', 0))   # block number
    o.append(box((0.022, 0.003, 0.012), V((x - bw * 0.25, y - bd / 2 - 0.0045, z + bh * 0.25)), 'paint_dark', 0))
    for sx, m in ((-1, 'term_red'), (1, 'term_black')):
        o.append(box((0.04, 0.05, 0.03), V((x + sx * bw * 0.32, y - bd * 0.3, z + bh + 0.015)), m, 0.006))
    # monitoring sensor on the lid with a status LED
    o.append(box((0.05, 0.035, 0.018), V((x, y - bd * 0.25, z + bh + 0.009)), 'paint_white', 0.003))
    o.append(led((0.007, 0.005, 0.005), V((x + 0.015, y - bd * 0.25 - 0.018, z + bh + 0.01)), 'led_status', rnd))


def battery():
    reset(); o = []
    rnd = random.Random('vrla')
    W, D = 0.92, 0.8
    tiers = (0.06, 0.5, 0.94, 1.38)
    # steel rack: four posts, a shelf per tier with an acid-proof tray, side braces
    for x in (-W / 2 + 0.025, W / 2 - 0.025):
        for y in (-D / 2 + 0.025, D / 2 - 0.025):
            o.append(box((0.04, 0.04, 1.72), V((x, y, 0.86)), 'paint_grey', 0.004))
            o.append(box((0.08, 0.08, 0.01), V((x, y, 0.005)), 'dark_steel', 0.002))
    for z in tiers:
        o.append(box((W, D, 0.03), V((0, 0, z)), 'paint_grey', 0.004))
        o.append(box((W - 0.06, D - 0.06, 0.03), V((0, 0, z + 0.03)), 'paint_dark', 0.004))   # spill tray
        o.append(box((W, 0.03, 0.05), V((0, -D / 2 + 0.015, z + 0.01)), 'paint_grey', 0.004))
    for sx in (-1, 1):
        for k in range(3):
            z = tiers[k] + 0.22
            o.append(box((0.01, D - 0.06, 0.02), V((sx * (W / 2 - 0.02), 0, z)), 'paint_grey', 0))
    num = 1
    for t, z in enumerate(tiers):
        for row, y in enumerate((-0.18, 0.18)):
            xs = [-0.34 + k * 0.17 for k in range(5)]
            for x in xs:
                vrla_block(o, x, y, z + 0.045, num, rnd); num += 1
            # interconnect links between neighbouring blocks (insulated, red sleeves)
            if row == 0:
                for k in range(4):
                    a = V((xs[k] + 0.053, y - 0.078, z + 0.045 + 0.215 + 0.04))
                    b = V((xs[k + 1] - 0.053, y - 0.078, z + 0.045 + 0.215 + 0.04))
                    o.append(tube_path(smooth([a, (a + b) / 2 + V((0, 0, 0.025)), b], 3), 0.007, 'term_black', 6))
        # tier jumper to the next tier and the sensor bus cable along the front
        o.append(tube_path([V((W / 2 - 0.06, -0.26, z + 0.3)), V((W / 2 - 0.03, -0.3, z + 0.32)), V((W / 2 - 0.03, -0.3, z + 0.4)), V((W / 2 - 0.03, -0.3, z + 0.48))], 0.009, 'term_red', 6))
        o.append(box((W - 0.12, 0.006, 0.006), V((0, -0.31, z + 0.29)), 'paint_white', 0))
    # top frame, and the DC breaker box standing on it with cables up to the ladder
    o.append(box((W, D, 0.03), V((0, 0, 1.735)), 'paint_grey', 0.004))
    o.append(box((0.4, 0.24, 0.3), V((0, -0.1, 1.92)), 'paint_ral7035', 0.008))
    rotary(o, V((-0.06, -0.225, 1.94)))
    warning_sign(o, V((0.12, -0.223, 1.98)), 0.07)
    label(o, V((0.12, -0.223, 1.86)), 0.1, 0.03)
    o.append(screen(0.08, 0.04, V((-0.06, -0.226, 1.84)), 'bms'))
    o.append(box((0.08, 0.01, 0.05), V((-0.06, -0.222, 1.84)), 'paint_dark', 0.002))
    for k, m in enumerate(('cable_dark', 'term_red')):
        cable_up(o, V((-0.08 + k * 0.16, -0.05, 2.07)), LADDER_Z, 0.018, 0.0, m)
    save(P('battery'), o)


def battery_far():
    reset(); o = []
    W, D = 0.92, 0.8
    for z in (0.06, 0.5, 0.94, 1.38):
        o.append(box((W, D, 0.03), V((0, 0, z)), 'paint_grey', 0))
        o.append(box((W - 0.08, D - 0.1, 0.25), V((0, 0, z + 0.15)), 'battery_case', 0))
        o.append(box((W - 0.08, 0.01, 0.04), V((0, -D / 2 + 0.04, z + 0.27)), 'term_red', 0))
    for x in (-W / 2 + 0.025, W / 2 - 0.025):
        for y in (-D / 2 + 0.025, D / 2 - 0.025):
            o.append(box((0.04, 0.04, 1.72), V((x, y, 0.86)), 'paint_grey', 0))
    o.append(box((0.4, 0.24, 0.3), V((0, -0.1, 1.92)), 'paint_ral7035', 0))
    save(P('battery_far'), o)


def battery_li():
    reset(); o = []
    rnd = random.Random('li')
    W, D, H = 0.9, 0.8, 2.0
    fy = -D / 2
    o.append(box((W, D, 0.08), V((0, 0, 0.04)), 'paint_dark', 0.006))
    o.append(box((W, D, H), V((0, 0, 0.08 + H / 2)), 'paint_white', 0.012))
    o.append(box((W - 0.06, 0.02, H - 0.08), V((0, fy + 0.02, 0.08 + H / 2)), 'perf', 0))       # open front
    for x in (-W / 2 + 0.06, W / 2 - 0.06):                                                     # 19" rails
        o.append(box((0.03, 0.02, H - 0.1), V((x, fy - 0.002, 0.08 + H / 2)), 'dark_steel', 0.002))
    # master BMS with display and breaker at the top
    o.append(box((W - 0.14, 0.03, 0.22), V((0, fy - 0.01, 1.88)), 'paint_white', 0.006))
    o.append(screen(0.18, 0.1, V((-0.16, fy - 0.026, 1.9)), 'bms'))
    rotary(o, V((0.14, fy - 0.026, 1.88)))
    for k in range(3):
        o.append(led((0.012, 0.004, 0.012), V((0.0 + k * 0.03, fy - 0.026, 1.95)), 'led_status' if k < 2 else 'paint_grey', rnd))
    label(o, V((0.0, fy - 0.026, 1.8)), 0.14, 0.03)
    # battery modules: grey fronts with handles, a column of four SOC LEDs, a connector pair and a label
    for k in range(12):
        z = 0.2 + k * 0.13
        o.append(box((W - 0.14, 0.03, 0.12), V((0, fy - 0.01, z)), 'paint_grey', 0.006))
        for sx in (-1, 1):
            o.append(box((0.025, 0.03, 0.08), V((sx * (W / 2 - 0.12), fy - 0.035, z)), 'dark_steel', 0.006))
        for s in range(4):
            o.append(led((0.012, 0.004, 0.006), V((-0.22 + s * 0.022, fy - 0.026, z + 0.02)), 'led_status' if s < 3 else 'paint_dark', rnd))
        label(o, V((-0.2, fy - 0.026, z - 0.025)), 0.08, 0.02)
        for sx, m in ((-1, 'term_red'), (1, 'term_black')):
            o.append(cyl(0.014, 0.025, V((0.17 + sx * 0.035, fy - 0.035, z)), m, 12, (math.radians(90), 0, 0), 0.004))
        # series links between the modules, alternating sides
        if k < 11:
            a = V((0.17 + (0.035 if k % 2 == 0 else -0.035), fy - 0.05, z))
            b = V((0.17 + (-0.035 if k % 2 == 0 else 0.035), fy - 0.05, z + 0.13))
            o.append(tube_path(smooth([a, a + V((0.0, -0.03, 0.04)), b + V((0.0, -0.03, -0.04)), b], 2), 0.008, 'term_red' if k % 2 else 'cable_dark', 6))
        # communication daisy-chain on the left
        o.append(tube_path([V((-0.3, fy - 0.03, z - 0.03)), V((-0.33, fy - 0.05, z + 0.06)), V((-0.3, fy - 0.03, z + 0.1))], 0.003, 'paint_dark', 4))
    o.append(box((W + 0.01, 0.012, 0.04), V((0, fy - 0.004, H + 0.04)), 'accent_power', 0.003))
    warning_sign(o, V((0.3, fy - 0.026, 1.8)), 0.07)
    for k in range(2):
        cable_up(o, V((-0.1 + k * 0.2, 0.0, H + 0.08)), LADDER_Z, 0.018, 0, 'cable_dark' if k == 0 else 'term_red')
    save(P('battery_li'), o)


def battery_li_far():
    reset(); o = []
    W, D, H = 0.9, 0.8, 2.0
    o.append(box((W, D, H + 0.08), V((0, 0, (H + 0.08) / 2)), 'paint_white', 0.01))
    o.append(box((W - 0.14, 0.01, H - 0.4), V((0, -D / 2 - 0.004, 1.0)), 'paint_grey', 0))
    o.append(box((W + 0.01, 0.01, 0.04), V((0, -D / 2 - 0.006, H + 0.04)), 'accent_power', 0))
    save(P('battery_li_far'), o)


# ---------------------------------------------------------------- room furniture
def power_ladder():
    """1 m of heavy-duty cable ladder along X at LADDER_Z with six thick power cables, cleated."""
    reset(); o = []
    w = 0.5
    for y in (-w / 2, w / 2):
        o.append(box((1.0, 0.012, 0.1), V((0, y, LADDER_Z)), 'galvanised', 0.002))
        o.append(box((1.0, 0.03, 0.012), V((0, y - 0.01 * (1 if y < 0 else -1), LADDER_Z + 0.045)), 'galvanised', 0.002))
    for k in range(4):
        o.append(box((0.03, w, 0.015), V((-0.375 + k * 0.25, 0, LADDER_Z - 0.035)), 'galvanised', 0.002))
    for k in range(6):
        y = -0.19 + k * 0.076
        o.append(cyl(0.024, 1.0, V((0, y, LADDER_Z - 0.003)), 'cable_dark' if k % 3 else 'term_red' if k == 0 else 'cable_dark', 10, (0, math.radians(90), 0), 0))
    for x in (-0.25, 0.25):                                                                     # cable cleats
        o.append(box((0.025, w - 0.04, 0.03), V((x, 0, LADDER_Z + 0.03)), 'paint_dark', 0.003))
    save(P('power_ladder'), o)


def power_hanger():
    """Trapeze hanger: two threaded rods from the slab with a strut under the ladder."""
    reset(); o = []
    top = 3.48
    for y in (-0.3, 0.3):
        o.append(cyl(0.006, top - LADDER_Z + 0.07, V((0, y, (top + LADDER_Z - 0.07) / 2)), 'galvanised', 6, bevel=0))
        o.append(cyl(0.012, 0.012, V((0, y, LADDER_Z - 0.055)), 'galvanised', 6, bevel=0))
    o.append(box((0.04, 0.66, 0.04), V((0, 0, LADDER_Z - 0.065)), 'galvanised', 0.003))
    save(P('power_hanger'), o)


def busduct():
    """1 m of sandwich busduct along X at LADDER_Z with a joint pack, phase label and hanger bracket."""
    reset(); o = []
    o.append(box((1.0, 0.18, 0.22), V((0, 0, LADDER_Z)), 'busway', 0.01))
    for z in (-0.08, 0.08):
        o.append(box((1.0, 0.19, 0.012), V((0, 0, LADDER_Z + z)), 'paint_grey', 0.003))
    o.append(box((0.12, 0.2, 0.24), V((0.44, 0, LADDER_Z)), 'paint_grey', 0.008))               # joint pack
    for k in range(3):
        o.append(cyl(0.012, 0.01, V((0.44, -0.105, LADDER_Z - 0.06 + k * 0.06)), 'steel', 8, (math.radians(90), 0, 0), 0))
    o.append(box((0.16, 0.003, 0.05), V((-0.2, -0.091, LADDER_Z)), 'accent_power', 0))
    o.append(box((0.1, 0.002, 0.012), V((-0.2, -0.093, LADDER_Z)), 'paint_dark', 0))
    o.append(cyl(0.006, 3.48 - LADDER_Z - 0.11, V((0, 0, (3.48 + LADDER_Z + 0.11) / 2)), 'galvanised', 6, bevel=0))
    o.append(box((0.04, 0.24, 0.03), V((0, 0, LADDER_Z + 0.125)), 'galvanised', 0.003))
    save(P('busduct'), o)


def busduct_far():
    reset(); o = []
    o.append(box((1.0, 0.18, 0.22), V((0, 0, LADDER_Z)), 'busway', 0))
    save(P('busduct_far'), o)


def power_mat():
    """1 x 1 m insulating rubber mat with a yellow edge stripe (in front of switchboards and UPSs)."""
    reset(); o = []
    o.append(box((0.98, 0.98, 0.008), V((0, 0, 0.004)), 'rubber', 0.002))
    for k in range(12):
        o.append(box((0.94, 0.02, 0.003), V((0, -0.42 + k * 0.077, 0.009)), 'battery_case', 0))
    o.append(box((0.98, 0.04, 0.009), V((0, -0.47, 0.005)), 'hazard', 0.001))
    save(P('power_mat'), o)


def power_signs():
    """Signs beside the door inside a power room, on the wall (the wall plane is y = 0, facing -Y):
    high voltage, authorised persons only, wear PPE (blue), no water to extinguish (red ring)."""
    reset(); o = []
    o.append(box((0.3, 0.006, 0.42), V((0, -0.003, 1.65)), 'paint_white', 0.002))
    warning_sign(o, V((0, -0.008, 1.74)), 0.2)
    for k in range(3):
        o.append(box((0.22, 0.003, 0.014), V((0, -0.008, 1.56 - k * 0.03)), 'paint_dark', 0))
    round_sign(o, V((-0.1, -0.006, 1.27)), 0.07, 'sign_blue')
    round_sign(o, V((0.1, -0.006, 1.27)), 0.07, 'term_red')
    o.append(box((0.12, 0.003, 0.012), V((0.1, -0.01, 1.27)), 'term_red', 0, (0, math.radians(45), 0)))
    save(P('power_signs'), o)


def power_signs_out():
    """Door sign on the corridor side: room name plate and a high-voltage triangle (wall plane y = 0, facing -Y)."""
    reset(); o = []
    o.append(box((0.32, 0.006, 0.1), V((0, -0.003, 1.62)), 'paint_dark', 0.002))
    o.append(box((0.2, 0.003, 0.03), V((-0.03, -0.007, 1.62)), 'paint_white', 0))
    o.append(box((0.04, 0.003, 0.06), V((0.12, -0.007, 1.62)), 'accent_power', 0))
    warning_sign(o, V((0, -0.008, 1.42)), 0.18)
    save(P('power_signs_out'), o)


def extinguisher():
    """CO2 extinguisher on a wall bracket with its sign above (wall plane y = 0, facing -Y)."""
    reset(); o = []
    y = -0.1
    o.append(box((0.08, 0.04, 0.05), V((0, -0.02, 0.85)), 'dark_steel', 0.004))
    o.append(cyl(0.075, 0.62, V((0, y, 0.55)), 'red_paint', 24, bevel=0.03))
    o.append(cyl(0.05, 0.06, V((0, y, 0.89)), 'red_paint', 16, bevel=0.01))
    o.append(box((0.1, 0.003, 0.12), V((0, y - 0.076, 0.55)), 'paint_dark', 0))             # CO2 black band label
    o.append(cyl(0.02, 0.06, V((0, y, 0.95)), 'steel', 10))
    o.append(box((0.1, 0.03, 0.015), V((0.02, y, 0.99)), 'paint_dark', 0.004))               # lever
    o.append(tube_path(smooth([V((0.03, y, 0.95)), V((0.1, y - 0.02, 0.9)), V((0.1, y - 0.05, 0.6)), V((0.08, y - 0.08, 0.4))], 3), 0.01, 'rubber', 6))
    o.append(cyl(0.035, 0.18, V((0.08, y - 0.08, 0.3)), 'rubber', 12, r2=0.06, bevel=0))      # horn
    o.append(box((0.2, 0.006, 0.2), V((0, -0.003, 1.3)), 'term_red', 0.002))
    o.append(box((0.08, 0.003, 0.12), V((0, -0.008, 1.3)), 'paint_white', 0))
    save(P('extinguisher'), o)


def eyewash():
    """Eyewash station (battery room): green sign, white box with two bottles (wall plane y = 0, facing -Y)."""
    reset(); o = []
    o.append(box((0.3, 0.006, 0.2), V((0, -0.003, 1.65)), 'sign_green', 0.002))
    o.append(box((0.06, 0.003, 0.1), V((-0.07, -0.007, 1.65)), 'paint_white', 0))
    o.append(box((0.1, 0.003, 0.03), V((0.06, -0.007, 1.65)), 'paint_white', 0))
    o.append(box((0.32, 0.12, 0.34), V((0, -0.06, 1.3)), 'paint_white', 0.01))
    for x in (-0.07, 0.07):
        o.append(cyl(0.045, 0.2, V((x, -0.12, 1.29)), 'sign_green', 16, bevel=0.01))
        o.append(cyl(0.02, 0.04, V((x, -0.12, 1.41)), 'paint_white', 10))
    save(P('eyewash'), o)


def sld_board():
    """Framed single-line diagram of the site's power on the switch room wall (wall plane y = 0, facing -Y)."""
    reset(); o = []
    W, H, z = 1.2, 0.8, 1.55
    o.append(box((W + 0.04, 0.02, H + 0.04), V((0, -0.01, z)), 'alu', 0.004) if 'alu' in PALETTE else box((W + 0.04, 0.02, H + 0.04), V((0, -0.01, z)), 'steel', 0.004))
    o.append(box((W, 0.004, H), V((0, -0.022, z)), 'paint_white', 0))
    y = -0.026
    rnd = random.Random('sld')
    # two incoming feeds at the top, transformers, the main busbar, then feeders down to UPS and PDUs
    for x in (-0.3, 0.3):
        o.append(box((0.006, 0.003, 0.12), V((x, y, z + 0.3)), 'paint_dark', 0))
        o.append(torus(0.03, 0.003, V((x, y, z + 0.22)), 'paint_dark', (math.radians(90), 0, 0), 16, 4))
        o.append(torus(0.03, 0.003, V((x, y, z + 0.18)), 'paint_dark', (math.radians(90), 0, 0), 16, 4))
        o.append(box((0.006, 0.003, 0.08), V((x, y, z + 0.11)), 'paint_dark', 0))
    o.append(box((0.9, 0.003, 0.012), V((0, y, z + 0.06)), 'term_red', 0))
    o.append(box((0.03, 0.003, 0.03), V((0, y, z + 0.06)), 'glow_ok', 0))
    for i in range(8):
        x = -0.42 + i * 0.12
        o.append(box((0.004, 0.003, 0.16), V((x, y, z - 0.03)), 'paint_dark', 0))
        o.append(box((0.022, 0.003, 0.022), V((x, y, z - 0.02)), 'paint_dark', 0))
        if i % 2 == 0:
            o.append(box((0.05, 0.003, 0.04), V((x, y, z - 0.14)), 'accent_power', 0))
            o.append(box((0.004, 0.003, 0.1), V((x, y, z - 0.21)), 'paint_dark', 0))
            o.append(box((0.04, 0.003, 0.03), V((x, y, z - 0.27)), 'paint_grey', 0))
    o.append(box((0.3, 0.003, 0.03), V((-0.42, y, z - 0.35)), 'paint_dark', 0))
    o.append(box((0.2, 0.003, 0.06), V((0.45, y, z - 0.34)), 'label', 0))
    save(P('sld_board'), o)


def epo_station():
    """Emergency power-off button beside the UPS room door: yellow box, red mushroom under a lift-up cover."""
    reset(); o = []
    o.append(box((0.12, 0.06, 0.12), V((0, -0.03, 1.4)), 'hazard', 0.008))
    o.append(cyl(0.035, 0.03, V((0, -0.075, 1.4)), 'term_red', 18, (math.radians(90), 0, 0), 0.01))
    o.append(box((0.13, 0.05, 0.13), V((0, -0.085, 1.42)), 'glass', 0.006, (math.radians(-12), 0, 0)))
    o.append(box((0.16, 0.003, 0.05), V((0, -0.002, 1.55)), 'term_red', 0))
    o.append(box((0.12, 0.002, 0.012), V((0, -0.004, 1.55)), 'paint_white', 0))
    save(P('epo_station'), o)


if __name__ == '__main__':
    only = set(os.environ.get('ONLY', '').split(',')) - {''}
    for f in (transformer, transformer_far, switchgear, switchgear_far, ups, ups_far, battery, battery_far, battery_li, battery_li_far,
              power_ladder, power_hanger, busduct, busduct_far, power_mat, power_signs, power_signs_out, extinguisher, eyewash, sld_board, epo_station):
        if not only or f.__name__ in only:
            f()
