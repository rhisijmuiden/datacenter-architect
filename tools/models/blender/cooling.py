"""Builds the game's cooling equipment in high detail (own models, CC0 like the game).

    python3 tools/models/blender/cooling.py game/assets/models/made

- crah: a downflow computer-room air handler (1 x 2 cells): panelled doors with quarter-turn latches, a controller
  with display and status LEDs, mains isolator, EC fan section with perforated grilles, filtered top return.
- chiller: an air-cooled chiller (3 x 2 cells): base frame on anti-vibration mounts, compressor bay with louvres and
  an electrical cabinet, V-shaped condenser coils behind wire guards, six EC fans, insulated chilled-water pipes
  with butterfly valves, flanges, gauges, thermometers and blue (supply) / red (return) bands.
- dry_cooler: a flat-bed dry cooler (2 x 1 cells) on braced legs with two fans, finned coil, headers with vent
  valves, isolator and pipes with valves.
- cooling_tower: an induced-draught cooling tower (2 x 2 cells): ribbed FRP casing, inlet louvres, access door,
  concrete basin with sump, fan stack, handrail and a caged ladder, hot-water riser and basin outlet.
- pipe_*: pieces for the chilled-water pipe runs the game lays from units to the building (WorldView.CoolPipes):
  concrete sleeper with pipe shoes, colour bands with flow arrows, butterfly valve, wall sleeve.
- cdu: a coolant distribution unit (1 x 2 cells) for liquid-cooled GPU racks: twin pumps behind side doors, touch
  screen, primary and secondary pipe stubs with flanges, valves and blue/red bands on top.
- aisle_roof / aisle_door: cold-corridor roof panel (aluminium frame, tinted glass) and sliding end doors.

Every unit's chilled-water pipes leave its +X end (Blender) horizontally at PIPE_Z, supply at y = -PIPE_DY (blue),
return at y = +PIPE_DY (red), and end at x = half width + PIPE_OUT; WorldView.CoolPipes continues them from there.
"""
import os, sys, math, random
sys.path.insert(0, os.path.dirname(__file__))
from kit import *
from mathutils import Vector as V

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

PALETTE.update({
    'insulation': ((0.8, 0.82, 0.84, 1), 0.75, 0.38),   # aluminium cladding over pipe insulation
    'pipe_blue': ((0.1, 0.34, 0.8, 1), 0.0, 0.45),       # chilled water supply (CHWS)
    'pipe_red': ((0.8, 0.15, 0.12, 1), 0.0, 0.45),       # chilled water return (CHWR)
    'frp': ((0.8, 0.82, 0.8, 1), 0.0, 0.55),             # glass-fibre cooling tower casing
    'alu': ((0.72, 0.74, 0.76, 1), 0.8, 0.32),
    'aisle_glass': ((0.62, 0.86, 0.95, 1), 0.0, 0.05),   # the game swaps in a see-through material
    'filter': ((0.86, 0.84, 0.76, 1), 0.0, 0.9),
})

PIPE_Z, PIPE_DY, PIPE_OUT, PIPE_R = 0.35, 0.18, 0.18, 0.085
RX, RY = math.radians(90), math.radians(90)      # cylinder along Y (rot x) / along X (rot y)
rnd = random.Random(7)


# ------------------------------------------------------------------ small parts
def latch(loc, face='-Y'):
    """Quarter-turn latch: a dark knob with a steel slot."""
    rot = {'-Y': (RX, 0, 0), '+Y': (RX, 0, 0), '-X': (0, RY, 0), '+X': (0, RY, 0)}[face]
    n = {'-Y': V((0, -1, 0)), '+Y': V((0, 1, 0)), '-X': V((-1, 0, 0)), '+X': V((1, 0, 0))}[face]
    out = [cyl(0.018, 0.012, loc + n * 0.006, 'paint_dark', 12, rot, 0.003)]
    s = (0.026, 0.004, 0.005) if face in ('-Y', '+Y') else (0.004, 0.026, 0.005)
    out.append(box(s, loc + n * 0.013, 'steel', 0))
    return out


def flange(loc, r, axis='x', m='dark_steel', bolts=6):
    rot = (0, RY, 0) if axis == 'x' else (RX, 0, 0) if axis == 'y' else (0, 0, 0)
    o = [cyl(r * 1.55, 0.03, loc, m, 20, rot, 0.004)]
    for k in range(bolts):
        a = 2 * math.pi * (k + 0.5) / bolts
        if axis == 'x':
            p = loc + V((0, math.cos(a), math.sin(a))) * r * 1.3
        elif axis == 'y':
            p = loc + V((math.cos(a), 0, math.sin(a))) * r * 1.3
        else:
            p = loc + V((math.cos(a), math.sin(a), 0)) * r * 1.3
        o.append(cyl(r * 0.12, 0.05, p, 'steel', 6, rot, 0))
    return o


def band(loc, r, axis, m, arrow=1):
    """A coloured band round an insulated pipe with a flow arrow (arrow = +1/-1 along the axis, 0 = none)."""
    rot = (0, RY, 0) if axis == 'x' else (RX, 0, 0) if axis == 'y' else (0, 0, 0)
    o = [cyl(r * 1.04, 0.16, loc, m, 20, rot, 0)]
    if arrow:
        d = V((1, 0, 0)) if axis == 'x' else V((0, 1, 0)) if axis == 'y' else V((0, 0, 1))
        up = V((0, 0, 1)) if axis != 'z' else V((1, 0, 0))
        tip = loc + d * (0.2 * arrow) + up * r * 1.0
        o.append(box((0.12, 0.012, 0.012) if axis == 'x' else (0.012, 0.12, 0.012) if axis == 'y' else (0.012, 0.012, 0.12),
                     loc + d * (0.1 * arrow) + up * r * 1.0, m, 0))
        cr = (0, RY * arrow, 0) if axis == 'x' else (-RX * arrow, 0, 0) if axis == 'y' else ((0, 0, 0) if arrow > 0 else (math.pi, 0, 0))
        o.append(cyl(0.03, 0.06, tip, m, 8, cr, 0, r2=0.0))
    return o


def butterfly(loc, r, axis='x', lever=True):
    """Butterfly valve between two flanges, with a lever handle or a gearbox and handwheel."""
    o = flange(loc - _ax(axis) * 0.04, r, axis) + flange(loc + _ax(axis) * 0.04, r, axis)
    rot = (0, RY, 0) if axis == 'x' else (RX, 0, 0) if axis == 'y' else (0, 0, 0)
    o.append(cyl(r * 1.35, 0.06, loc, 'paint_dark', 20, rot, 0.004))
    stem_up = V((0, 0, 1)) if axis != 'z' else V((1, 0, 0))
    top = loc + stem_up * (r * 1.4)
    o.append(box((0.05, 0.05, 0.08) if axis != 'z' else (0.08, 0.05, 0.05), top + stem_up * 0.04, 'dark_steel', 0.006))
    if lever:
        side = V((0, 1, 0)) if axis == 'x' else V((1, 0, 0))
        o.append(box((0.03, 0.22, 0.02) if axis == 'x' else (0.22, 0.03, 0.02), top + stem_up * 0.09 + side * 0.09, 'red_paint', 0.006))
    else:
        g = top + stem_up * 0.1
        o.append(box((0.12, 0.1, 0.1), g, 'pipe_blue', 0.01))
        hw = g + (V((0, -0.1, 0)) if axis == 'x' else stem_up * 0.08)
        o.append(torus(0.08, 0.008, hw, 'red_paint', (RX, 0, 0) if axis == 'x' else (0, RY, 0), 20, 6))
        for k in range(3):
            a = k * 2 * math.pi / 3
            o.append(box((0.16, 0.006, 0.006) if axis == 'x' else (0.006, 0.16, 0.006), hw, 'red_paint', 0,
                         (0, a, 0) if axis == 'x' else (a, 0, 0)))
    return o


def gauge(loc, face='-Y'):
    """Pressure gauge on a short stem: white dial, black rim, needle."""
    n = {'-Y': V((0, -1, 0)), '+Y': V((0, 1, 0)), '-X': V((-1, 0, 0)), '+X': V((1, 0, 0)), '+Z': V((0, 0, 1))}[face]
    rot = (RX, 0, 0) if face in ('-Y', '+Y') else (0, RY, 0) if face in ('-X', '+X') else (0, 0, 0)
    o = [cyl(0.008, 0.06, loc - n * 0.03 + V((0, 0, -0.04)), 'steel', 6)]
    o.append(cyl(0.04, 0.025, loc, 'dark_steel', 16, rot, 0.004))
    o.append(cyl(0.034, 0.004, loc + n * 0.013, 'label', 16, rot, 0))
    o.append(box((0.026, 0.004, 0.003) if face in ('-Y', '+Y') else (0.004, 0.026, 0.003), loc + n * 0.016, 'red_paint', 0, (0, math.radians(30), 0) if face in ('-Y', '+Y') else (math.radians(30), 0, 0)))
    return o


def _ax(axis):
    return V((1, 0, 0)) if axis == 'x' else V((0, 1, 0)) if axis == 'y' else V((0, 0, 1))


def wire_guard(corners, nu, nv, r=0.004, m='dark_steel'):
    """A wire mesh over a quad (corners a, b, c, d in order): nu wires along a-b, nv across."""
    a, b, c, d = corners
    o = []
    for i in range(nu):
        t = (i + 0.5) / nu
        o.append(tube_path([a.lerp(d, t), b.lerp(c, t)], r, m, 4))
    for i in range(nv):
        t = (i + 0.5) / nv
        o.append(tube_path([a.lerp(b, t), d.lerp(c, t)], r, m, 4))
    return o


def pipe_pair_out(o, x_wall, z_from, xv, X1, lever=True):
    """The insulated supply (blue, -Y) and return (red, +Y) pipes leaving a unit at its +X end: out of the unit at
    height z_from, along +X to xv, down to PIPE_Z and out to X1 = half width + PIPE_OUT (the run's start),
    with a butterfly valve, a gauge and a colour band with flow arrow on the drop, and a support stool."""
    x1 = xv + 0.1 if xv + 0.1 > X1 else X1
    for sgn, col in ((-1, 'pipe_blue'), (1, 'pipe_red')):
        y = sgn * PIPE_DY
        pts = [V((x_wall, y, z_from)), V((xv - 0.08, y, z_from)), V((xv, y, z_from - 0.08)),
               V((xv, y, PIPE_Z + 0.08)), V((xv + 0.08, y, PIPE_Z)), V((x1, y, PIPE_Z))]
        o.append(tube_path(pts, PIPE_R, 'insulation', 14))
        drop = z_from - PIPE_Z - 0.16
        zv = PIPE_Z + 0.08 + drop * 0.62
        o += butterfly(V((xv, y, zv)), PIPE_R * 0.72, 'z', lever)
        o += band(V((xv, y, PIPE_Z + 0.08 + drop * 0.24)), PIPE_R, 'z', col, -1 if sgn < 0 else 1)
        o += gauge(V((xv + 0.13, y, min(zv + 0.2, z_from - 0.12))), '+X')
        o.append(cyl(PIPE_R * 1.03, 0.012, V((xv, y, z_from - 0.12)), 'alu', 20, (0, 0, 0), 0))
        o.append(box((0.1, 0.1, PIPE_Z - PIPE_R), V((xv + 0.06, y, (PIPE_Z - PIPE_R) / 2)), 'galvanised', 0.004))
        o.append(box((0.16, 0.16, 0.012), V((xv + 0.06, y, 0.006)), 'galvanised', 0.002))


def hmi(o, loc, face='-Y', w=0.2, h=0.13):
    """A controller with display, three status LEDs and four buttons on a face."""
    n = V((0, -1, 0)) if face == '-Y' else V((1, 0, 0)) if face == '+X' else V((-1, 0, 0))
    along = V((1, 0, 0)) if face == '-Y' else V((0, -1, 0)) if face == '+X' else V((0, 1, 0))
    sz = lambda a, b, c: (a, c, b) if face == '-Y' else (c, a, b)
    o.append(box(sz(w + 0.05, h + 0.12, 0.02), loc + n * 0.01 - V((0, 0, 0.03)), 'paint_dark', 0.004))
    o.append(box(sz(w, h, 0.006), loc + n * 0.022, 'screen', 0.002))
    o.append(box(sz(w * 0.86, h * 0.78, 0.004), loc + n * 0.026, 'glow_cooling', 0))
    for k, m in enumerate(('glow_ok', 'glow_ok', 'glow_power')):
        o.append(led((0.012, 0.012, 0.012), loc + n * 0.024 + along * (-w / 2 + 0.02 + k * 0.03) - V((0, 0, h / 2 + 0.03)),
                     'led_status' if m == 'glow_ok' else 'led_port_amber', rnd))
    for k in range(4):
        o.append(box(sz(0.022, 0.016, 0.01), loc + n * 0.024 + along * (w / 2 - 0.1 + k * 0.03) - V((0, 0, h / 2 + 0.03)), 'paint_grey', 0.002))


def isolator(o, loc, face='-Y'):
    """Mains isolator: yellow plate with a red rotary handle."""
    n = V((0, -1, 0)) if face == '-Y' else V((1, 0, 0)) if face == '+X' else V((-1, 0, 0)) if face == '-X' else V((0, 1, 0))
    sz = (0.12, 0.012, 0.12) if face in ('-Y', '+Y') else (0.012, 0.12, 0.12)
    o.append(box(sz, loc + n * 0.006, 'hazard', 0.004))
    rot = (RX, 0, 0) if face in ('-Y', '+Y') else (0, RY, 0)
    o.append(cyl(0.035, 0.02, loc + n * 0.02, 'red_paint', 14, rot, 0.004))
    o.append(box((0.09, 0.02, 0.022) if face in ('-Y', '+Y') else (0.02, 0.09, 0.022), loc + n * 0.035, 'red_paint', 0.005))


# ------------------------------------------------------------------ CRAH
def crah():
    """Downflow CRAH, 0.95 x 1.9 x 2.0 m. Front = -Y short end (the controller); long sides ±X carry the doors."""
    reset(); o = []
    W, D, H = 0.95, 1.9, 2.0
    hx, hy = W / 2, D / 2
    P0, F1 = 0.1, 0.62          # plinth top, top of the fan section
    # floor stand / plinth with adjustable feet
    o.append(box((W - 0.04, D - 0.04, P0), V((0, 0, P0 / 2)), 'paint_dark', 0.01))
    for x in (-hx + 0.06, hx - 0.06):
        for y in (-hy + 0.06, hy - 0.06):
            o.append(cyl(0.03, 0.04, V((x, y, 0.02)), 'steel', 10))
    # cabinet carcass (inset a little so door panels stand proud)
    o.append(box((W - 0.03, D - 0.03, H - P0 - 0.04), V((0, 0, P0 + (H - P0 - 0.04) / 2)), 'paint_light', 0.01))
    o.append(box((W, D, 0.05), V((0, 0, H - 0.025)), 'paint_light', 0.012))                 # top rim
    # long sides: fan section (perforated) below, three door panels above, latches and hinges
    for sx in (-1, 1):
        face = '-X' if sx < 0 else '+X'
        n = V((sx, 0, 0))
        x = sx * (hx - 0.005)
        # EC fan section: perforated panels (dark recess behind a grid of bars)
        for yc in (-0.5, 0.0, 0.5):
            o.append(box((0.012, 0.56, F1 - P0 - 0.06), V((x, yc, (P0 + F1) / 2)), 'paint_light', 0.004))
            o.append(box((0.014, 0.48, F1 - P0 - 0.14), V((x + sx * 0.002, yc, (P0 + F1) / 2)), 'paint_dark', 0))
            for k in range(9):
                z = P0 + 0.07 + k * (F1 - P0 - 0.14) / 8
                o.append(box((0.008, 0.48, 0.012), V((x + sx * 0.008, yc, z)), 'paint_light', 0))
            for k in range(11):
                o.append(box((0.008, 0.01, F1 - P0 - 0.14), V((x + sx * 0.009, yc - 0.24 + k * 0.048, (P0 + F1) / 2)), 'paint_light', 0))
        # door panels
        for yc in (-0.6, 0.0, 0.6):
            o.append(box((0.016, 0.585, H - F1 - 0.1), V((x, yc, (F1 + H - 0.06) / 2)), 'paint_white', 0.006))
            for z in (F1 + 0.35, H - 0.4):
                o += latch(V((x + sx * 0.008, yc + 0.22, z)), face)
            for z in (F1 + 0.15, H - 0.2):
                o.append(cyl(0.011, 0.07, V((x + sx * 0.006, yc - 0.29, z)), 'dark_steel', 8))
        # service label on the middle door
        o.append(box((0.004, 0.16, 0.08), V((x + sx * 0.01, 0.0, H - 0.3)), 'label', 0))
    # front (-Y): controller, isolator, nameplate, thin cooling accent
    fy = -hy + 0.005
    o.append(box((W - 0.06, 0.016, H - P0 - 0.1), V((0, fy, (P0 + H - 0.06) / 2)), 'paint_white', 0.006))
    hmi(o, V((0, -hy, 1.45)))
    isolator(o, V((0.28, -hy, 1.0)))
    o.append(box((0.18, 0.004, 0.07), V((-0.22, -hy - 0.004, 1.0)), 'steel', 0))           # nameplate
    o.append(box((0.12, 0.004, 0.012), V((-0.22, -hy - 0.007, 1.01)), 'paint_dark', 0))
    o += latch(V((0.36, -hy, 1.25)))
    o += louvres(0.6, 0.3, V((0, -hy - 0.005, 0.36)), '-Y', 6, 'paint_light', 'paint_dark', 0.03)
    o.append(box((W - 0.06, 0.006, 0.03), V((0, -hy - 0.004, H - 0.12)), 'accent_cooling', 0))
    # back (+Y): plain panel with latches and a pipe/cable gland plate at the bottom
    o.append(box((W - 0.06, 0.016, H - P0 - 0.1), V((0, hy - 0.005, (P0 + H - 0.06) / 2)), 'paint_white', 0.006))
    for z in (0.9, 1.6):
        o += latch(V((0.36, hy, z)), '+Y')
    # top: filtered return air in three grilles
    for yc in (-0.6, 0.0, 0.6):
        o.append(box((W - 0.12, 0.55, 0.02), V((0, yc, H + 0.005)), 'paint_dark', 0.003))
        o.append(box((W - 0.16, 0.5, 0.01), V((0, yc, H + 0.012)), 'filter', 0))
        for k in range(12):
            o.append(box((W - 0.16, 0.012, 0.018), V((0, yc - 0.24 + k * 0.044, H + 0.02)), 'paint_light', 0))
    # lifting eyes
    for y in (-hy + 0.15, hy - 0.15):
        o.append(torus(0.025, 0.006, V((0, y, H + 0.03)), 'steel', (RX, 0, 0), 12, 4))
    save(P('crah'), o)


# ------------------------------------------------------------------ chiller
def chiller():
    """Air-cooled chiller, 2.9 x 1.9 m, 2.4 m to the fan guards."""
    reset(); o = []
    W, D = 2.9, 1.9
    hx, hy = W / 2, D / 2
    B, C0, C1, TOP = 0.16, 0.18, 0.98, 2.16      # base frame, compressor bay bottom/top, coil top
    # base frame: two long channels on rubber mounts, cross members
    for y in (-hy + 0.1, hy - 0.1):
        o.append(box((W, 0.14, B - 0.04), V((0, y, 0.04 + (B - 0.04) / 2)), 'dark_steel', 0.008))
        for x in (-hx + 0.25, 0, hx - 0.25):
            o.append(cyl(0.06, 0.04, V((x, y, 0.02)), 'rubber', 12))
            o.append(cyl(0.035, 0.02, V((x, y, 0.05)), 'steel', 10))
    for x in (-hx + 0.08, -0.5, 0.5, hx - 0.08):
        o.append(box((0.1, D - 0.1, 0.08), V((x, 0, B - 0.04)), 'dark_steel', 0.006))
    # compressor bay (the last half metre at +X is an open niche with the evaporator and the water connections)
    NX = hx - 0.52
    o.append(box((NX + hx - 0.02, D - 0.04, C1 - C0), V(((NX - hx + 0.02) / 2, 0, (C0 + C1) / 2)), 'paint_light', 0.01))
    for sy, face in ((-1, '-Y'), (1, '+Y')):
        y = sy * (hy - 0.01)
        for xc, w in ((-1.03, 0.76), (-0.3, 0.64)) + (((0.47, 0.8),) if sy > 0 else ()):
            o.append(box((w, 0.016, C1 - C0 - 0.06), V((xc, y, (C0 + C1) / 2)), 'paint_white', 0.006))
            o += louvres(w - 0.16, 0.42, V((xc, y + sy * 0.012, (C0 + C1) / 2 - 0.02)), face, 8, 'paint_light', 'paint_dark', 0.03)
            for zz in (C0 + 0.15, C1 - 0.15):
                o += latch(V((xc + w / 2 - 0.06, y + sy * 0.01, zz)), face)
    o.append(box((0.016, D - 0.1, C1 - C0 - 0.06), V((NX + 0.005, 0, (C0 + C1) / 2)), 'paint_white', 0.006))
    for y in (-hy + 0.05, hy - 0.05):
        o.append(box((0.08, 0.08, C1 - B), V((hx - 0.05, y, (B + C1) / 2)), 'paint_white', 0.008))
    o.append(box((0.08, D, 0.08), V((hx - 0.05, 0, C1 - 0.04)), 'paint_white', 0.008))
    # shell-and-tube evaporator in the niche: insulated barrel on saddles, nameplate, flow switch
    o.append(cyl(0.17, D - 0.36, V((NX + 0.2, 0, 0.7)), 'insulation', 24, (RX, 0, 0), 0.02))
    for y in (-0.55, 0.55):
        o.append(cyl(0.175, 0.012, V((NX + 0.2, y, 0.7)), 'alu', 24, (RX, 0, 0), 0))
        o.append(box((0.24, 0.08, 0.36), V((NX + 0.2, y, 0.36)), 'dark_steel', 0.006))
    o.append(box((0.004, 0.2, 0.1), V((NX + 0.2 + 0.172, 0.42, 0.78)), 'label', 0))
    o.append(box((0.06, 0.05, 0.05), V((NX + 0.42, 0, 0.66)), 'paint_grey', 0.004))
    # electrical cabinet at the front right, with controller, isolator, warning label and nameplate
    ex = 0.47
    o.append(box((0.82, 0.05, C1 - C0 - 0.04), V((ex, -hy - 0.015, (C0 + C1) / 2)), 'paint_white', 0.008))
    o.append(box((0.006, 0.01, C1 - C0 - 0.08), V((ex, -hy - 0.045, (C0 + C1) / 2)), 'paint_dark', 0))
    for xx in (ex - 0.35, ex + 0.35):
        for zz in (C0 + 0.12, C1 - 0.12):
            o.append(cyl(0.011, 0.06, V((xx + (0.04 if xx > ex else -0.04), -hy - 0.04, zz)), 'dark_steel', 8))
    hmi(o, V((ex - 0.18, -hy - 0.04, 0.72)))
    isolator(o, V((ex + 0.2, -hy - 0.04, 0.7)))
    o.append(box((0.1, 0.004, 0.09), V((ex + 0.2, -hy - 0.047, 0.5)), 'hazard', 0))          # lightning-flash label
    o.append(box((0.2, 0.004, 0.07), V((ex - 0.18, -hy - 0.047, 0.33)), 'steel', 0))         # nameplate
    o.append(tube_path([V((ex + 0.3, -hy - 0.05, C0 + 0.04)), V((ex + 0.3, -hy - 0.1, 0.12)), V((ex + 0.3, -hy - 0.12, 0.0))], 0.022, 'cable_dark', 8))
    o.append(box((W - 0.04, 0.008, 0.035), V((0, -hy - 0.012, C1 - 0.03)), 'accent_cooling', 0))
    # coil section: end frames, centre posts, V coils with fins behind a wire guard
    for x in (-hx + 0.04, hx - 0.04):
        o.append(box((0.08, D, TOP - C1), V((x, 0, (C1 + TOP) / 2)), 'paint_white', 0.01))
        for y in (-0.45, 0.45):
            o.append(box((0.012, 0.6, TOP - C1 - 0.2), V((x + (0.04 if x > 0 else -0.04), y, (C1 + TOP) / 2)), 'paint_light', 0.004))
    for x in (-0.48, 0.48):
        o.append(box((0.06, D - 0.1, 0.06), V((x, 0, TOP - 0.05)), 'paint_white', 0.006))
        o.append(box((0.06, 0.06, TOP - C1), V((x, -hy + 0.25, (C1 + TOP) / 2)), 'paint_white', 0.006))
        o.append(box((0.06, 0.06, TOP - C1), V((x, hy - 0.25, (C1 + TOP) / 2)), 'paint_white', 0.006))
    tilt = math.radians(16)
    coil_h = (TOP - C1) / math.cos(tilt) - 0.08
    for sy in (-1, 1):
        cy = sy * 0.7
        rot = (sy * -tilt, 0, 0)
        o.append(box((W - 0.16, 0.09, coil_h), V((0, cy, (C1 + TOP) / 2)), 'coil', 0.004, rot))
        for i in range(40):
            x = -hx + 0.1 + i * (W - 0.2) / 39
            o.append(box((0.006, 0.1, coil_h - 0.02), V((x, cy, (C1 + TOP) / 2)), 'galvanised', 0, rot))
        # wire guard just outside the coil face
        up = V((0, sy * math.sin(tilt), math.cos(tilt))); n = V((0, sy * math.cos(tilt), -math.sin(tilt)))
        c0 = V((0, cy, (C1 + TOP) / 2)) + n * 0.075
        s0 = coil_h / 2 - 0.04
        a, b = c0 + up * -s0 + V((-hx + 0.1, 0, 0)), c0 + up * -s0 + V((hx - 0.1, 0, 0))
        c, d = c0 + up * s0 + V((hx - 0.1, 0, 0)), c0 + up * s0 + V((-hx + 0.1, 0, 0))
        o += wire_guard([a, b, c, d], 9, 18)
    # fan deck: six fans with shrouds, motor and terminal box
    o.append(box((W, D, 0.06), V((0, 0, TOP + 0.03)), 'paint_white', 0.01))
    for x in (-0.95, 0.0, 0.95):
        for y in (-0.47, 0.47):
            o += fan_shroud(0.42, V((x, y, TOP + 0.17)), 0.22)
            o.append(cyl(0.11, 0.14, V((x, y, TOP + 0.12)), 'dark_steel', 16))               # EC motor
            o.append(fan(0.4, V((x, y, TOP + 0.2)), 'Fan', 6))
            o.append(box((0.06, 0.05, 0.04), V((x + 0.36, y, TOP + 0.08)), 'paint_grey', 0.004))
    # chilled water: insulated pipes out of the +X end with valves, gauges and colour bands
    pipe_pair_out(o, NX + 0.2, 0.74, hx - 0.1, hx + PIPE_OUT, lever=False)
    # refrigerant sight glass and service valves on the bay end
    o.append(cyl(0.03, 0.02, V((-hx - 0.005, 0.3, 0.6)), 'glass', 12, (0, RY, 0), 0.003))
    o.append(cyl(0.035, 0.012, V((-hx - 0.01, 0.3, 0.6)), 'steel', 12, (0, RY, 0), 0.003))
    o.append(box((0.004, 0.26, 0.12), V((-hx - 0.005, -0.3, 0.75)), 'label', 0))
    save(P('chiller'), o)


# ------------------------------------------------------------------ dry cooler
def dry_cooler():
    """Flat-bed dry cooler, 1.9 x 0.9 m, on braced legs."""
    reset(); o = []
    W, D = 1.9, 0.9
    hx, hy = W / 2, D / 2
    L1, C1 = 0.72, 1.08         # top of the legs, top of the casing
    for x in (-hx + 0.08, 0, hx - 0.08):
        for y in (-hy + 0.08, hy - 0.08):
            o.append(box((0.07, 0.07, L1), V((x, y, L1 / 2)), 'galvanised', 0.008))
            o.append(box((0.16, 0.16, 0.012), V((x, y, 0.006)), 'galvanised', 0.002))
            for k in (-1, 1):
                o.append(cyl(0.008, 0.02, V((x + k * 0.05, y + k * 0.05, 0.015)), 'steel', 6))
    for y in (-hy + 0.08, hy - 0.08):
        for x0 in (-hx + 0.08, 0):
            o.append(tube_path([V((x0, y, 0.12)), V((x0 + hx - 0.08, y, L1 - 0.06))], 0.012, 'galvanised', 6))
        o.append(box((W - 0.1, 0.05, 0.05), V((0, y, 0.18)), 'galvanised', 0.005))
    # casing with fins along the long sides and the finned coil underneath
    o.append(box((W, D, C1 - L1), V((0, 0, (L1 + C1) / 2)), 'paint_white', 0.015))
    o.append(box((W - 0.12, D - 0.12, 0.04), V((0, 0, L1 - 0.015)), 'coil', 0.004))
    for i in range(38):
        x = -hx + 0.07 + i * (W - 0.14) / 37
        o.append(box((0.005, D - 0.14, 0.05), V((x, 0, L1 - 0.03)), 'galvanised', 0))
    for sy in (-1, 1):
        o.append(box((W - 0.08, 0.02, C1 - L1 - 0.1), V((0, sy * (hy + 0.004), (L1 + C1) / 2)), 'coil', 0.004))
        for i in range(36):
            x = -hx + 0.06 + i * (W - 0.12) / 35
            o.append(box((0.005, 0.026, C1 - L1 - 0.12), V((x, sy * (hy + 0.01), (L1 + C1) / 2)), 'galvanised', 0))
        o.append(box((W + 0.01, 0.024, 0.03), V((0, sy * (hy + 0.012), C1 - 0.03)), 'paint_white', 0.004))
    o.append(box((W + 0.01, 0.006, 0.03), V((0, -hy - 0.026, C1 - 0.03)), 'accent_cooling', 0))
    # fans on top with motors, terminal boxes and a cable tray between them
    for x in (-0.47, 0.47):
        o += fan_shroud(0.4, V((x, 0, C1 + 0.12)), 0.22)
        o.append(cyl(0.1, 0.12, V((x, 0, C1 + 0.08)), 'dark_steel', 16))
        o.append(fan(0.38, V((x, 0, C1 + 0.16)), 'Fan', 6))
        o.append(box((0.07, 0.05, 0.045), V((x + 0.32, -0.32, C1 + 0.03)), 'paint_grey', 0.004))
    o.append(box((W - 0.4, 0.06, 0.03), V((0, -0.37, C1 + 0.015)), 'galvanised', 0.003))
    # isolator on a leg with conduit up to the fans
    isolator(o, V((-hx + 0.08, -hy + 0.03, 0.55)), '-Y')
    o.append(box((0.16, 0.08, 0.2), V((-hx + 0.08, -hy + 0.005, 0.55)), 'paint_grey', 0.008))
    o.append(tube_path([V((-hx + 0.12, -hy + 0.04, 0.66)), V((-hx + 0.12, -hy + 0.04, C1 + 0.02)), V((-hx + 0.3, -0.37, C1 + 0.03))], 0.012, 'cable_dark', 6))
    # header boxes on the +X end with air vents on top
    for sy in (-1, 1):
        o.append(box((0.06, 0.12, C1 - L1 - 0.04), V((hx + 0.01, sy * PIPE_DY, (L1 + C1) / 2)), 'copper', 0.008))
        o.append(cyl(0.012, 0.06, V((hx + 0.01, sy * PIPE_DY, C1 + 0.01)), 'steel', 8))
        o.append(cyl(0.02, 0.02, V((hx + 0.01, sy * PIPE_DY, C1 + 0.05)), 'red_paint', 8))
    pipe_pair_out(o, hx - 0.05, 0.9, hx + 0.05, hx + PIPE_OUT, lever=True)
    o.append(box((0.004, 0.22, 0.1), V((-hx - 0.004, 0, 0.9)), 'label', 0))
    save(P('dry_cooler'), o)


# ------------------------------------------------------------------ cooling tower
def cooling_tower():
    """Induced-draught cooling tower, 1.95 m square, about 3.1 m to the fan guard."""
    reset(); o = []
    S = 1.95
    h = S / 2
    BZ, DK = 0.3, 2.35             # basin top, deck
    # concrete basin with a sump at the front
    o.append(box((S + 0.05, S + 0.05, BZ), V((0, 0, BZ / 2)), 'concrete', 0.03))
    o.append(box((0.5, 0.35, 0.22), V((-0.45, -h - 0.15, 0.11)), 'concrete', 0.02))
    o.append(box((0.42, 0.28, 0.02), V((-0.45, -h - 0.15, 0.225)), 'galvanised', 0.003))
    for k in range(8):
        o.append(box((0.4, 0.008, 0.012), V((-0.45, -h - 0.28 + k * 0.035, 0.24)), 'galvanised', 0))
    # FRP casing with vertical ribs
    o.append(box((S - 0.08, S - 0.08, DK - BZ), V((0, 0, (BZ + DK) / 2)), 'frp', 0.04))
    for face in ('-Y', '+Y', '-X', '+X'):
        n = {'-Y': V((0, -1, 0)), '+Y': V((0, 1, 0)), '-X': V((-1, 0, 0)), '+X': V((1, 0, 0))}[face]
        along_x = face in ('-Y', '+Y')
        lou = face in ('-Y', '+Y')
        z0 = BZ + 0.95 if lou else BZ + 0.05
        for k in range(12):
            t = -h + 0.12 + k * (S - 0.24) / 11
            c = n * (h - 0.03) + (V((t, 0, 0)) if along_x else V((0, t, 0))) + V((0, 0, (z0 + DK) / 2))
            o.append(box((0.05, 0.03, DK - z0) if along_x else (0.03, 0.05, DK - z0), c, 'frp', 0.01))
        # corner and mid-height rails
        c = n * (h - 0.02) + V((0, 0, DK - 0.05))
        o.append(box((S, 0.04, 0.08) if along_x else (0.04, S, 0.08), c, 'frp', 0.01))
        if lou:
            o += louvres(S - 0.2, 0.85, n * (h - 0.02) + V((0, 0, BZ + 0.48)), face, 12, 'frp', 'paint_dark', 0.05)
            # drift-proof louvre frame
            o.append(box((S - 0.1, 0.05, 0.05) if along_x else (0.05, S - 0.1, 0.05), n * (h - 0.01) + V((0, 0, BZ + 0.93)), 'frp', 0.01))
    # access door on -X with hinges and a handle
    o.append(box((0.03, 0.62, 0.95), V((-h - 0.005, 0.25, BZ + 0.6)), 'frp', 0.01))
    for z in (BZ + 0.25, BZ + 0.95):
        o.append(cyl(0.012, 0.08, V((-h - 0.02, -0.06, z)), 'dark_steel', 8))
    o.append(box((0.03, 0.04, 0.16), V((-h - 0.03, 0.5, BZ + 0.6)), 'dark_steel', 0.006))
    o.append(box((0.004, 0.18, 0.08), V((-h - 0.022, 0.25, BZ + 0.98)), 'hazard', 0))
    # deck, fan stack (velocity recovery cone), fan with guard, motor support
    o.append(box((S, S, 0.08), V((0, 0, DK + 0.04)), 'frp', 0.015))
    o.append(cyl(0.86, 0.12, V((0, 0, DK + 0.14)), 'frp', 40, bevel=0.01))
    o.append(cyl(0.84, 0.5, V((0, 0, DK + 0.45)), 'frp', 40, r2=0.76, bevel=0.01))
    for k in range(8):
        a = 2 * math.pi * k / 8
        o.append(box((0.03, 0.05, 0.48), V((math.cos(a) * 0.81, math.sin(a) * 0.81, DK + 0.44)), 'frp', 0.005, (0, 0, a)))
    o.append(cyl(0.72, 0.02, V((0, 0, DK + 0.62)), 'paint_dark', 40, bevel=0))
    o += fan_shroud(0.72, V((0, 0, DK + 0.74)), 0.12, 'frp')
    o.append(box((1.5, 0.08, 0.06), V((0, 0, DK + 0.66)), 'galvanised', 0.005))
    o.append(cyl(0.12, 0.16, V((0, 0, DK + 0.68)), 'paint_grey', 16))                        # gearbox / motor
    o.append(fan(0.68, V((0, 0, DK + 0.78)), 'Fan', 8))
    # handrail round the deck (top rail, knee rail, posts, toe board) with a gap for the ladder
    rz = DK + 1.1
    corners = [(-h + 0.04, -h + 0.04), (h - 0.04, -h + 0.04), (h - 0.04, h - 0.04), (-h + 0.04, h - 0.04)]
    for i in range(4):
        (x0, y0), (x1, y1) = corners[i], corners[(i + 1) % 4]
        if i == 0:
            x1 = 0.25                                                                        # ladder gap on -Y
        for z in (rz, DK + 0.6):
            o.append(tube_path([V((x0, y0, z)), V((x1, y1, z))], 0.018, 'hazard', 8))
        o.append(box((abs(x1 - x0) + 0.02 if y0 == y1 else 0.02, abs(y1 - y0) + 0.02 if x0 == x1 else 0.02, 0.1),
                     V(((x0 + x1) / 2, (y0 + y1) / 2, DK + 0.13)), 'hazard', 0.003))
        for t in (0, 0.5, 1):
            o.append(cyl(0.02, rz - DK - 0.08, V((x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, (DK + 0.08 + rz) / 2)), 'hazard', 8))
    # caged ladder on -Y
    lx, ly, cr = 0.5, -h - 0.18, 0.3
    for x in (lx - 0.22, lx + 0.22):
        o.append(box((0.05, 0.03, rz - 0.1), V((x, ly, (rz + 0.1) / 2 + 0.05)), 'galvanised', 0.006))
        for z in (0.6, DK - 0.2):
            o.append(box((0.04, 0.16, 0.04), V((x, ly + 0.08, z)), 'galvanised', 0.005))
    for k in range(int((rz - 0.4) / 0.28)):
        o.append(cyl(0.014, 0.44, V((lx, ly, 0.35 + k * 0.28)), 'galvanised', 8, (0, RY, 0)))
    hoop = lambda z: [V((lx - 0.22, ly, z))] + [V((lx - cr * math.cos(a), ly - cr * math.sin(a), z)) for a in (math.radians(d) for d in range(20, 180, 20))] + [V((lx + 0.22, ly, z))]
    for z in (1.3, 1.8, 2.3, 2.8, rz):
        o.append(tube_path(hoop(z), 0.012, 'galvanised', 6))
    for d in (50, 90, 130):
        a = math.radians(d)
        o.append(box((0.04, 0.01, rz - 1.3), V((lx - cr * math.cos(a), ly - cr * math.sin(a), (rz + 1.3) / 2)), 'galvanised', 0.002, (0, 0, a - math.pi / 2)))
    # hot water riser up the +X side into the distribution header (red, return), basin outlet (blue, supply); both start at +X
    xr, x1 = h + 0.05, h + PIPE_OUT
    y = PIPE_DY
    o.append(tube_path([V((x1, y, PIPE_Z)), V((xr + 0.08, y, PIPE_Z)), V((xr, y, PIPE_Z + 0.08)), V((xr, y, DK - 0.28)),
                        V((xr - 0.08, y, DK - 0.2)), V((h - 0.1, y, DK - 0.2))], PIPE_R, 'insulation', 14))
    o += band(V((xr, y, 1.55)), PIPE_R, 'z', 'pipe_red', 1)
    o += flange(V((h - 0.02, y, DK - 0.2)), PIPE_R, 'x')
    o += butterfly(V((xr, y, 0.95)), PIPE_R * 0.72, 'z', lever=True)
    o += gauge(V((xr + 0.13, y, 1.2)), '+X')
    y = -PIPE_DY
    o.append(tube_path([V((h - 0.1, y, PIPE_Z)), V((x1, y, PIPE_Z))], PIPE_R, 'insulation', 14))
    o += flange(V((h - 0.01, y, PIPE_Z)), PIPE_R, 'x')
    o += band(V((h + 0.1, y, PIPE_Z)), PIPE_R, 'x', 'pipe_blue', 1)
    for yy in (PIPE_DY, -PIPE_DY):
        o.append(box((0.1, 0.1, PIPE_Z - PIPE_R), V((x1 - 0.05, yy, (PIPE_Z - PIPE_R) / 2)), 'galvanised', 0.004))
    # make-up water: small copper line with a float valve box on -X, overflow
    o.append(box((0.22, 0.16, 0.2), V((-h - 0.08, -0.45, 0.42)), 'frp', 0.01))
    o.append(tube_path([V((-h - 0.08, -0.45, 0.52)), V((-h - 0.08, -0.45, 0.75)), V((-h - 0.2, -0.45, 0.8)), V((-h - 0.2, -0.45, 0.0))], 0.022, 'copper', 8))
    o.append(cyl(0.04, 0.03, V((-h - 0.2, -0.45, 0.55)), 'pipe_blue', 10))
    o.append(box((0.012, 0.3, 0.1), V((-h - 0.012, -0.4, 1.0)), 'steel', 0.002))
    o.append(box((S + 0.01, 0.006, 0.05), V((0, -h - 0.012, DK - 0.12)), 'accent_cooling', 0))
    save(P('cooling_tower'), o)


# ------------------------------------------------------------------ pipe run pieces (origin on the run's centre line, run along +X)
def pipe_support():
    """Concrete sleeper across the run with two galvanised pipe shoes and U-bolts."""
    reset(); o = []
    o.append(box((0.3, 0.7, 0.16), V((0, 0, 0.08)), 'concrete', 0.02))
    for y in (-PIPE_DY, PIPE_DY):
        o.append(box((0.22, 0.1, PIPE_Z - PIPE_R - 0.16), V((0, y, 0.16 + (PIPE_Z - PIPE_R - 0.16) / 2)), 'galvanised', 0.004))
        o.append(box((0.26, 0.16, 0.012), V((0, y, 0.166)), 'galvanised', 0.002))
        o.append(torus(PIPE_R + 0.012, 0.007, V((0, y, PIPE_Z)), 'galvanised', (0, RY, 0), 20, 4))
    save(P('pipe_support'), o)


def pipe_bands():
    """Colour band with flow arrow and a label plate, one per pipe: supply blue at -Y flows +X, return red at +Y flows -X."""
    for name, y, col, arrow in (('pipe_band_supply', -PIPE_DY, 'pipe_blue', 1), ('pipe_band_return', PIPE_DY, 'pipe_red', -1)):
        reset(); o = band(V((0, y, PIPE_Z)), PIPE_R, 'x', col, arrow)
        o.append(box((0.2, 0.06, 0.004), V((-arrow * 0.2, y, PIPE_Z + PIPE_R + 0.003)), 'label', 0))
        save(P(name), o)


def pipe_valve():
    """Butterfly valves with gearbox and handwheel on both pipes, for the building end of a run."""
    reset(); o = []
    for y in (-PIPE_DY, PIPE_DY):
        o += butterfly(V((0, y, PIPE_Z)), PIPE_R * 0.75, 'x', lever=False)
    save(P('pipe_valve'), o)


def pipe_sleeve():
    """Where both pipes go through a wall: a steel plate with two sleeves and fire-stop collars (wall in the X = 0 plane)."""
    reset(); o = []
    o.append(box((0.03, 0.7, 0.4), V((-0.015, 0, 0)), 'dark_steel', 0.005))
    for y in (-PIPE_DY, PIPE_DY):
        o.append(cyl(PIPE_R * 1.35, 0.08, V((-0.05, y, 0)), 'steel', 20, (0, RY, 0), 0.004))
        o.append(cyl(PIPE_R * 1.15, 0.03, V((-0.1, y, 0)), 'red_paint', 20, (0, RY, 0), 0.004))
    o.append(box((0.004, 0.22, 0.07), V((-0.035, 0, 0.13)), 'label', 0))
    save(P('pipe_sleeve'), o)


# ------------------------------------------------------------------ aisle containment
def aisle_roof():
    """One 1 x 1 m cold-corridor roof panel: aluminium frame, tinted glass, a centre rib. Origin at the panel centre."""
    reset(); o = []
    o.append(box((0.98, 0.98, 0.012), V((0, 0, 0)), 'aisle_glass', 0))
    for (sx, sy) in ((1.0, 0.045), (0.045, 1.0)):
        for k in (-1, 1):
            c = V((0, k * 0.4775, 0)) if sy < sx else V((k * 0.4775, 0, 0))
            o.append(box((sx, sy, 0.04), c, 'alu', 0.004))
    o.append(box((0.03, 0.96, 0.03), V((0, 0, 0.012)), 'alu', 0.003))
    save(P('aisle_roof'), o)


def aisle_door():
    """Sliding double door at the open end of a cold corridor, 0.96 m wide and 2.1 m high, origin bottom centre,
    door plane X-Z. Track header, two glass leaves with aluminium frames and bar handles, brush seal, sign."""
    reset(); o = []
    W, H = 0.96, 2.1
    for x in (-W / 2 + 0.02, W / 2 - 0.02):
        o.append(box((0.04, 0.06, H), V((x, 0, H / 2)), 'alu', 0.004))
    o.append(box((W, 0.12, 0.1), V((0, 0, H - 0.05)), 'alu', 0.006))
    o.append(box((W - 0.06, 0.004, 0.05), V((0, -0.062, H - 0.05)), 'accent_cooling', 0))
    for i, sx in enumerate((-1, 1)):
        cx = sx * (W / 4 - 0.005)
        y = -0.012 if i == 0 else 0.012
        lw, lh = W / 2 - 0.05, H - 0.14
        o.append(box((lw - 0.04, 0.01, lh - 0.06), V((cx, y, 0.02 + lh / 2)), 'aisle_glass', 0))
        for x in (cx - lw / 2 + 0.015, cx + lw / 2 - 0.015):
            o.append(box((0.03, 0.03, lh), V((x, y, 0.02 + lh / 2)), 'alu', 0.003))
        for z in (0.035, lh + 0.005):
            o.append(box((lw, 0.03, 0.03), V((cx, y, z)), 'alu', 0.003))
        hx = cx - sx * (lw / 2 - 0.06)
        o.append(tube_path([V((hx, y - 0.02, 0.85)), V((hx, y - 0.045, 0.87)), V((hx, y - 0.045, 1.23)), V((hx, y - 0.02, 1.25))], 0.01, 'steel', 6))
        o.append(box((lw - 0.02, 0.012, 0.025), V((cx, y, 0.012)), 'rubber', 0))
    o.append(box((0.24, 0.006, 0.08), V((0, -0.064, H - 0.05)), 'label', 0))
    save(P('aisle_door'), o)


# ------------------------------------------------------------------ CDU
def cdu():
    """Coolant distribution unit, 0.9 x 1.9 x 2.0 m: the liquid loop for GPU racks. Front = -Y (touch screen),
    side doors over twin pumps and a plate heat exchanger, primary (facility water) and secondary (rack loop)
    pipe stubs with valves leave through the top, coloured blue (supply) / red (return)."""
    reset(); o = []
    W, D, H = 0.9, 1.9, 2.0
    hx, hy = W / 2, D / 2
    P0 = 0.08
    o.append(box((W - 0.04, D - 0.04, P0), V((0, 0, P0 / 2)), 'paint_dark', 0.01))
    for x in (-hx + 0.06, hx - 0.06):
        for y in (-hy + 0.06, hy - 0.06):
            o.append(cyl(0.03, 0.04, V((x, y, 0.02)), 'steel', 10))
    o.append(box((W - 0.03, D - 0.03, H - P0 - 0.04), V((0, 0, P0 + (H - P0 - 0.04) / 2)), 'paint_dark', 0.01))
    o.append(box((W, D, 0.05), V((0, 0, H - 0.025)), 'paint_dark', 0.012))
    for sx in (-1, 1):
        face = '-X' if sx < 0 else '+X'
        x = sx * (hx - 0.005)
        for yc in (-0.47, 0.47):
            o.append(box((0.016, 0.9, H - P0 - 0.14), V((x, yc, (P0 + H - 0.06) / 2)), 'paint_grey', 0.006))
            # vision window over the pumps (dark glass) on the lower half
            o.append(box((0.018, 0.5, 0.36), V((x + sx * 0.002, yc, 0.62)), 'screen', 0.003))
            for z in (0.7, 1.5):
                o += latch(V((x + sx * 0.008, yc + 0.38, z)), face)
            for z in (0.3, H - 0.3):
                o.append(cyl(0.011, 0.07, V((x + sx * 0.006, yc - 0.44, z)), 'dark_steel', 8))
            # perforated top band (air for the drives)
            for k in range(14):
                o.append(box((0.008, 0.04, 0.16), V((x + sx * 0.008, yc - 0.36 + k * 0.055, H - 0.3)), 'paint_dark', 0))
        o.append(box((0.004, 0.16, 0.08), V((x + sx * 0.01, -0.47, H - 0.55)), 'label', 0))
    # front: touch screen, isolator, accent stripes (cooling cyan + liquid blue)
    o.append(box((W - 0.06, 0.016, H - P0 - 0.1), V((0, -hy + 0.005, (P0 + H - 0.06) / 2)), 'paint_grey', 0.006))
    hmi(o, V((0, -hy, 1.45)), '-Y', 0.3, 0.2)
    isolator(o, V((0.27, -hy, 1.0)))
    o.append(box((0.18, 0.004, 0.07), V((-0.22, -hy - 0.004, 1.0)), 'steel', 0))
    o.append(box((W - 0.06, 0.006, 0.03), V((0, -hy - 0.004, H - 0.12)), 'accent_cooling', 0))
    o.append(box((W - 0.06, 0.006, 0.02), V((0, -hy - 0.004, H - 0.16)), 'pipe_blue', 0))
    o += louvres(0.6, 0.24, V((0, -hy - 0.005, 0.32)), '-Y', 5, 'paint_grey', 'paint_dark', 0.03)
    # back: gland plate and latches
    o.append(box((W - 0.06, 0.016, H - P0 - 0.1), V((0, hy - 0.005, (P0 + H - 0.06) / 2)), 'paint_grey', 0.006))
    for z in (0.9, 1.6):
        o += latch(V((0.33, hy, z)), '+Y')
    # top: four pipe stubs (primary pair at the back, secondary pair at the front) with flanges, bands and valves
    r = 0.055
    for (y, col) in ((0.45, 'pipe_blue'), (0.7, 'pipe_red'), (-0.45, 'pipe_blue'), (-0.7, 'pipe_red')):
        for xs in (-0.18,) if y > 0 else (0.18,):
            c = V((xs, y, H + 0.22))
            o.append(cyl(r, 0.44, c, col, 18))
            o += flange(V((xs, y, H + 0.02)), r, 'z')
            o += flange(V((xs, y, H + 0.42)), r, 'z')
            o += band(V((xs, y, H + 0.3)), r, 'z', col, 1 if col == 'pipe_blue' else -1)
            o += butterfly(V((xs, y, H + 0.14)), r, 'z')
    o.append(box((0.3, 0.12, 0.004), V((0.0, 0.0, H + 0.003)), 'label', 0))
    save(P('cdu'), o)


if __name__ == '__main__':
    only = set(os.environ.get('ONLY', '').split(',')) - {''}
    for f in (crah, chiller, dry_cooler, cooling_tower, pipe_support, pipe_bands, pipe_valve, pipe_sleeve, aisle_roof, aisle_door, cdu):
        if not only or f.__name__ in only:
            f()
