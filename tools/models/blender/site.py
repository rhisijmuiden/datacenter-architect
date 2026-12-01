"""Builds the gatehouse, barrier, gates, intercom, solar panels and wind turbine as .glb files (own models, CC0).

    python3 tools/models/blender/site.py game/assets/models/made

Godot coordinates through g()/gs() as in vehicles.py. Moving parts are separate files placed on the game's own
pivot nodes: the barrier arm on "Arm" (hinge at the origin, arm along +x), the gate leaf on "Leaf", the rotor of
the wind turbine on "FanRotor" (blades in the x/z plane, the game tilts the node to face the wind).
"""
import os, sys, math
sys.path.insert(0, os.path.dirname(__file__))
import kit
from kit import *
from vehicles import g, gs
from common import obj_from_bmesh
from mathutils import Vector as V

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

kit.PALETTE.update({
    'navy': ((0.18, 0.29, 0.42, 1), 0.1, 0.45),
    'solar_cell': ((0.07, 0.12, 0.22, 1), 0.3, 0.12),
    'alu': ((0.75, 0.77, 0.79, 1), 0.8, 0.3),
    'turbine_white': ((0.93, 0.94, 0.95, 1), 0.0, 0.4),
    'weldmesh': ((0.13, 0.145, 0.16, 1), 0.2, 0.45),
    'sign_white': ((0.92, 0.93, 0.92, 1), 0.0, 0.5),
})


def access_pillar(o, x, z, face=1):
    """Drive-up access pillar: a steel column at car-window height with a card reader, keypad, intercom speaker, camera
    and a rain hood; on a concrete pad, protected by a yellow bollard."""
    o.append(box(gs(0.4, 0.1, 0.4), g(x, 0.05, z), 'concrete', 0.015))
    o.append(box(gs(0.14, 1.25, 0.14), g(x, 0.72, z), 'paint_dark', 0.02))
    o.append(box(gs(0.26, 0.42, 0.16), g(x, 1.3, z), 'paint_grey', 0.03))
    o.append(box(gs(0.3, 0.04, 0.22), g(x, 1.53, z + face * 0.02), 'paint_dark', 0.01))      # hood
    o.append(box(gs(0.18, 0.1, 0.01), g(x, 1.4, z + face * 0.082), 'screen', 0.004))         # display
    o.append(box(gs(0.12, 0.08, 0.01), g(x, 1.27, z + face * 0.082), 'paint_dark', 0.003))   # card reader
    o.append(box(gs(0.05, 0.015, 0.012), g(x, 1.27, z + face * 0.088), 'glow_ok', 0.002))
    for i in range(3):
        for j in range(3):
            o.append(box(gs(0.022, 0.018, 0.008), g(x - 0.035 + i * 0.035, 1.19 - j * 0.026, z + face * 0.084), 'steel', 0.002))  # keypad
    o.append(cyl(0.035, 0.01, g(x, 1.11, z + face * 0.083), 'paint_dark', 12, (math.radians(90), 0, 0), 0))  # speaker grille
    o.append(cyl(0.018, 0.03, g(x, 1.47, z + face * 0.085), 'glass', 10, (math.radians(90), 0, 0), 0))     # camera
    o.append(cyl(0.06, 0.8, g(x - 0.35, 0.4, z + face * 0.25), 'hazard', 14, bevel=0.01))   # guard bollard
    o.append(box(gs(0.125, 0.06, 0.125), g(x - 0.35, 0.62, z + face * 0.25), 'paint_dark', 0.005))


def site_sign(o, x, y, z, face=1):
    """A blue site sign with a white border and pictogram blocks (private property, CCTV)."""
    o.append(box(gs(0.5, 0.35, 0.012), g(x, y, z), 'sign_white', 0.004))
    o.append(box(gs(0.46, 0.31, 0.004), g(x, y, z + face * 0.008), 'sign_blue', 0.0))
    o.append(box(gs(0.12, 0.08, 0.004), g(x - 0.13, y + 0.06, z + face * 0.011), 'sign_white', 0.0))  # camera pictogram
    o.append(cyl(0.02, 0.004, g(x - 0.08, y + 0.06, z + face * 0.012), 'sign_white', 10, (math.radians(90), 0, 0), 0))
    for k in range(3):
        o.append(box(gs(0.2 - k * 0.04, 0.02, 0.004), g(x + 0.08, y + 0.08 - k * 0.05, z + face * 0.011), 'sign_white', 0.0))



def guard_booth():
    """2 x 2 m gatehouse: plinth, white panels, glass all round, a flat overhanging roof with an amber band."""
    reset(); o = []
    o.append(box(gs(1.98, 0.2, 1.98), g(0, 0.1, 0), 'concrete', 0.03))
    o.append(box(gs(1.8, 0.9, 1.8), g(0, 0.65, 0), 'paint_white', 0.04))                       # lower panels
    o.append(box(gs(1.82, 0.04, 1.82), g(0, 1.12, 0), 'paint_light', 0.01))                    # sill
    o.append(box(gs(1.74, 1.0, 1.74), g(0, 1.62, 0), 'glass', 0.02))                           # glazing
    for x, z in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
        o.append(box(gs(0.08, 1.05, 0.08), g(x * 0.87, 1.62, z * 0.87), 'paint_white', 0.01))   # corner posts
    for x in (-0.3, 0.3):
        o.append(box(gs(0.03, 1.0, 0.03), g(x, 1.62, 0.885), 'paint_white', 0))                 # mullions
    o.append(box(gs(1.82, 0.2, 1.82), g(0, 2.22, 0), 'paint_white', 0.03))
    o.append(box(gs(2.3, 0.18, 2.3), g(0, 2.42, 0), 'navy', 0.04))                              # roof
    o.append(box(gs(2.32, 0.06, 2.32), g(0, 2.32, 0), 'accent_power', 0.01))
    o.append(box(gs(0.7, 0.3, 0.5), g(0.4, 2.65, -0.3), 'paint_light', 0.03))                  # AC unit on the roof
    o += fan_shroud(0.14, g(0.4, 2.82, -0.3), 0.05)
    o.append(box(gs(0.9, 0.05, 0.4), g(0, 1.13, 1.0), 'paint_light', 0.01))                    # counter at the window
    o.append(box(gs(0.5, 0.12, 0.04), g(0, 2.22, 0.92), 'glow_cooling', 0.01))                 # sign
    o.append(box(gs(0.12, 0.12, 0.08), g(-0.75, 2.2, 0.92), 'lamp', 0.02))
    o.append(box(gs(0.75, 1.95, 0.04), g(0.88, 1.08, -0.25), 'paint_light', 0.01, (0, 0, math.radians(90))))  # door on the side
    save(P('guard_booth'), o)


def intercom():
    reset(); o = []
    o.append(cyl(0.12, 0.08, g(0, 0.04, 0), 'concrete', 16))
    o.append(box(gs(0.1, 1.15, 0.1), g(0, 0.62, 0), 'dark_steel', 0.02))
    o.append(box(gs(0.3, 0.42, 0.18), g(0, 1.25, 0.02), 'paint_grey', 0.04))
    o.append(box(gs(0.2, 0.14, 0.02), g(0, 1.33, 0.12), 'screen', 0.01))
    o.append(box(gs(0.1, 0.04, 0.02), g(0, 1.16, 0.12), 'glow_ok', 0.01))
    o.append(cyl(0.03, 0.02, g(0, 1.08, 0.115), 'steel', 12, (math.radians(90), 0, 0), 0))
    o.append(box(gs(0.34, 0.04, 0.24), g(0, 1.48, 0.04), 'dark_steel', 0.01))               # rain hood
    save(P('intercom'), o)


def ped_gate():
    """Personnel gate: square posts, a mesh-filled leaf in a welded frame with a kick plate, a magnetic lock, a hydraulic
    closer, a lever handle, and a card reader with keypad on the post at the outside."""
    reset(); o = []
    for x in (-0.45, 0.45):
        o.append(box(gs(0.1, 2.25, 0.1), g(x, 1.125, 0), 'paint_dark', 0.015))
        o.append(box(gs(0.12, 0.02, 0.12), g(x, 2.26, 0), 'paint_dark', 0.005))
        o.append(box(gs(0.2, 0.08, 0.2), g(x, 0.04, 0), 'concrete', 0.012))
    o.append(box(gs(1.0, 0.08, 0.08), g(0, 2.2, 0), 'paint_dark', 0.015))
    # leaf: frame, weld-mesh infill, kick plate
    for y in (0.12, 1.98):
        o.append(box(gs(0.78, 0.05, 0.04), g(0, y, 0.03), 'paint_dark', 0.008))
    for x in (-0.37, 0.37):
        o.append(box(gs(0.04, 1.9, 0.04), g(x, 1.05, 0.03), 'paint_dark', 0.008))
    o.append(box(gs(0.7, 1.8, 0.004), g(0, 1.05, 0.03), 'weldmesh', 0))
    o.append(box(gs(0.7, 0.3, 0.006), g(0, 0.28, 0.04), 'steel', 0.002))
    o.append(box(gs(0.03, 0.03, 0.14), g(0.3, 1.05, 0.1), 'steel', 0.008))                    # lever handle
    o.append(box(gs(0.03, 0.12, 0.04), g(0.3, 1.05, 0.06), 'steel', 0.006))
    o.append(box(gs(0.24, 0.05, 0.06), g(0.2, 2.14, 0.08), 'paint_grey', 0.01))                 # mag lock
    o.append(box(gs(0.3, 0.05, 0.05), g(-0.2, 2.06, 0.09), 'paint_grey', 0.01))                 # closer
    o.append(box(gs(0.22, 0.02, 0.02), g(-0.08, 2.1, 0.12), 'steel', 0.004))
    o.append(box(gs(0.12, 0.2, 0.06), g(-0.45, 1.3, 0.08), 'paint_grey', 0.02))                # reader + keypad
    o.append(box(gs(0.08, 0.04, 0.01), g(-0.45, 1.36, 0.112), 'glow_ok', 0))
    for i in range(3):
        for j in range(3):
            o.append(box(gs(0.02, 0.016, 0.006), g(-0.475 + i * 0.025, 1.29 - j * 0.022, 0.112), 'steel', 0.002))
    site_sign(o, 0.0, 1.6, 0.06)
    save(P('ped_gate'), o)


def barrier_post():
    reset(); o = []
    o.append(box(gs(0.5, 0.06, 0.5), g(-1.3, 0.03, 0), 'concrete', 0.01))
    o.append(box(gs(0.36, 0.95, 0.36), g(-1.3, 0.5, 0), 'paint_white', 0.05))
    o.append(box(gs(0.38, 0.1, 0.38), g(-1.3, 0.96, 0), 'red_paint', 0.03))
    o.append(box(gs(0.2, 0.06, 0.02), g(-1.3, 0.7, 0.19), 'glow_alert', 0.005))
    o.append(box(gs(0.08, 0.6, 0.08), g(1.45, 0.3, 0), 'paint_white', 0.02))                   # rest post at the far end
    o.append(box(gs(0.16, 0.08, 0.12), g(1.45, 0.62, 0), 'paint_dark', 0.01))
    save(P('barrier_post'), o)


def barrier_arm():
    """The boom, hinged at the origin and running 2.8 m along +x with red and white bands."""
    reset(); o = []
    o.append(cyl(0.08, 0.3, g(0, 0, 0), 'paint_dark', 16, (math.radians(90), 0, 0), 0.01))
    for i in range(7):
        o.append(box(gs(0.4, 0.09, 0.07), g(0.25 + i * 0.4, 0, 0), 'red_paint' if i % 2 == 0 else 'paint_white', 0.0))
    o.append(box(gs(0.1, 0.4, 0.08), g(-0.15, 0, 0), 'paint_grey', 0.02))                     # counterweight
    save(P('barrier_arm'), o)


def sliding_gate(cells):
    half = cells / 2; span = cells - 0.12; h = 2.6 if cells > 3 else 2.4
    reset(); o = []
    for x in (-half + 0.07, half - 0.07):
        o.append(box(gs(0.16, h, 0.16), g(x, h / 2, 0), 'paint_dark', 0.02))
        o.append(box(gs(0.2, 0.04, 0.2), g(x, h + 0.02, 0), 'paint_dark', 0.01))
    # gate motor on its concrete plinth: cast housing with a vent strip and a key release
    o.append(box(gs(0.5, 0.1, 0.4), g(half + 0.25, 0.05, 0.25), 'concrete', 0.015))
    o.append(box(gs(0.34, 0.6, 0.28), g(half + 0.25, 0.4, 0.25), 'paint_grey', 0.05, segs=3))
    o.append(box(gs(0.36, 0.06, 0.3), g(half + 0.25, 0.72, 0.25), 'paint_dark', 0.025))
    for k in range(4):
        o.append(box(gs(0.2, 0.012, 0.01), g(half + 0.25, 0.3 + k * 0.05, 0.395), 'paint_dark', 0.002))
    o.append(cyl(0.02, 0.02, g(half + 0.25, 0.58, 0.395), 'steel', 10, (math.radians(90), 0, 0), 0))
    o.append(box(gs(0.14, 0.04, 0.14), g(half + 0.25, 0.12, 0.12), 'galvanised', 0.005))       # rack pinion cover
    # amber beacon on a bracket, and photocell posts either side of the opening
    o.append(box(gs(0.2, 0.04, 0.2), g(half - 0.07, h + 0.06, 0), 'paint_dark', 0.01))
    o.append(cyl(0.07, 0.16, g(half - 0.07, h + 0.16, 0), 'glow_power', 14, bevel=0.02))
    for x in (-half + 0.07, half - 0.07):
        for zz in (-0.35, 0.45):
            o.append(box(gs(0.08, 0.6, 0.08), g(x + (0.15 if x > 0 else -0.15), 0.3, zz), 'paint_dark', 0.01))
            o.append(box(gs(0.07, 0.1, 0.06), g(x + (0.15 if x > 0 else -0.15), 0.52, zz), 'paint_light', 0.01))
            o.append(box(gs(0.03, 0.03, 0.01), g(x + (0.15 if x > 0 else -0.15), 0.52, zz + (0.035 if zz < 0 else -0.035)), 'glow_alert', 0.002))
    o.append(box(gs(span * 2, 0.06, 0.1), g(span / 2, 0.03, 0.12), 'galvanised', 0.01))       # ground rail
    o.append(box(gs(0.14, h - 0.3, 0.06), g(-half + 0.2, (h - 0.3) / 2 + 0.15, 0.12), 'paint_dark', 0.01))  # catch post guide
    access_pillar(o, half + 0.35, 1.05)
    site_sign(o, -half + 0.07, 1.7, 0.1)
    save(P(f'gate_posts_{cells}'), o)
    reset(); o = []
    o.append(box(gs(span, 0.1, 0.08), g(0, h - 0.2, 0.12), 'paint_dark', 0.02))
    o.append(box(gs(span, 0.16, 0.1), g(0, 0.18, 0.12), 'paint_dark', 0.02))
    bars = int(span / 0.2)
    for i in range(bars + 1):
        o.append(box(gs(0.04, h - 0.4, 0.04), g(-span / 2 + i * span / bars, (h - 0.1) / 2 + 0.1, 0.12), 'paint_dark', 0.008))
    a = math.atan2(h - 0.4, span)
    o.append(box(gs(math.hypot(span, h) * 0.9, 0.06, 0.05), g(0, (h - 0.1) / 2 + 0.1, 0.12), 'paint_dark', 0.01, (0, a, 0)))
    o.append(box(gs(span - 0.1, h - 0.5, 0.004), g(0, (h - 0.1) / 2 + 0.1, 0.1), 'weldmesh', 0))   # anti-climb mesh behind the bars
    o.append(box(gs(span, 0.06, 0.09), g(0, h - 0.1, 0.12), 'accent_power', 0.01))
    o.append(box(gs(0.05, h - 0.35, 0.12), g(-span / 2 - 0.02, (h - 0.35) / 2 + 0.12, 0.12), 'rubber', 0.015))   # safety edge
    for x in (-span / 2 + 0.3, span / 2 - 0.3):
        o.append(cyl(0.08, 0.06, g(x, 0.08, 0.12), 'steel', 12, (0, math.radians(90), 0), 0))  # rollers
    save(P(f'gate_leaf_{cells}'), o)


def module(o, c, w, h, tilt):
    """One PV module (w along x, h up the slope) at centre c: frame, cells in a grid with busbars, a glass sheen."""
    def at(x, d, up=0.0):
        return c + V((x, -d * math.cos(tilt) - up * math.sin(tilt), d * math.sin(tilt) + up * math.cos(tilt)))
    o.append(box(gs(w, 0.035, h), c, 'alu', 0.006, (tilt, 0, 0)))
    o.append(box(gs(w - 0.04, 0.02, h - 0.04), at(0, 0, 0.012), 'solar_cell', 0.0, (tilt, 0, 0)))
    nx, ny = 10, 6
    for i in range(1, nx):
        o.append(box(gs(0.006, 0.004, h - 0.05), at(-w / 2 + 0.02 + i * (w - 0.04) / nx, 0, 0.024), 'paint_light', 0, (tilt, 0, 0)))
    for k in range(1, ny):
        o.append(box(gs(w - 0.05, 0.004, 0.006), at(0, -h / 2 + 0.02 + k * (h - 0.04) / ny, 0.024), 'paint_light', 0, (tilt, 0, 0)))
    for i in range(nx):                                                                        # thin busbars per cell column
        x = -w / 2 + 0.02 + (i + 0.5) * (w - 0.04) / nx
        for dx in (-0.025, 0.025):
            o.append(box(gs(0.002, 0.003, h - 0.06), at(x + dx, 0, 0.023), 'alu', 0, (tilt, 0, 0)))


def solar_panel():
    """2 x 2 m table: two large landscape modules on rails, tilted 25 degrees to +z, on ballast feet, with end clamps,
    a junction box and cables."""
    reset(); o = []
    tilt = math.radians(25)
    W, Hm = 1.98, 0.96
    L = 2 * Hm + 0.02
    lo, hi = 0.35, 0.35 + L * math.sin(tilt)
    zf, zb = L * math.cos(tilt) / 2, -L * math.cos(tilt) / 2
    for x in (-0.7, 0.7):
        o.append(box(gs(0.16, 0.08, 1.95), g(x, 0.04, 0), 'concrete', 0.015))                     # ballast sleeper
        o.append(box(gs(0.05, lo, 0.05), g(x, lo / 2, zf - 0.08), 'alu', 0.006))                 # front leg
        o.append(box(gs(0.05, hi, 0.05), g(x, hi / 2, zb + 0.08), 'alu', 0.006))                 # back leg
        o.append(tube_path([g(x, 0.08, zf - 0.1), g(x, hi - 0.1, zb + 0.1)], 0.015, 'alu', 6))   # brace
        c = g(x, (lo + hi) / 2 - 0.03, 0)
        o.append(box(gs(0.05, 0.05, L + 0.05), c, 'alu', 0.006, (tilt, 0, 0)))                   # rail under the modules
    for k in (-0.5, 0.5):
        d = k * (Hm + 0.02)
        c = g(0, (lo + hi) / 2 + d * math.sin(tilt), -d * math.cos(tilt))
        module(o, c, W, Hm, tilt)
    for x in (-W / 2, W / 2):                                                                  # end clamps
        for k in (-1, 1):
            d = k * (Hm * 0.5)
            o.append(box(gs(0.04, 0.03, 0.06), g(x, (lo + hi) / 2 + d * math.sin(tilt) + 0.03, -d * math.cos(tilt)), 'dark_steel', 0.005))
    o.append(box(gs(0.16, 0.1, 0.06), g(0.3, hi - 0.15, zb + 0.18), 'paint_dark', 0.01))     # junction box (under the top edge)
    o.append(tube_path([g(0.3, hi - 0.2, zb + 0.18), g(0.6, 0.3, zb + 0.15), g(0.7, 0.1, zb + 0.1), g(0.95, 0.06, zb)], 0.01, 'cable_dark'))
    save(P('solar_panel'), o)


def wind_tower():
    """A small community turbine, 16 m: tapered tower in sections with flanges, a door with steps, a nacelle with a
    spinner, cooling fins, an anemometer mast and an aviation light."""
    reset(); o = []
    o.append(cyl(1.3, 0.3, g(0, 0.15, 0), 'concrete', 40, bevel=0.04))
    o.append(cyl(0.5, 0.1, g(0, 0.35, 0), 'galvanised', 32))
    for i, (y0, y1, r0, r1) in enumerate(((0.4, 6, 0.42, 0.36), (6, 11, 0.36, 0.29), (11, 15.6, 0.29, 0.22))):
        o.append(cyl(r0, y1 - y0, g(0, (y0 + y1) / 2, 0), 'turbine_white', 32, r2=r1, bevel=0.005))
        o.append(cyl(r1 + 0.03, 0.06, g(0, y1, 0), 'turbine_white', 32))                           # flange
    for y in (2.2, 2.35):
        o.append(cyl(0.425 if y < 2.3 else 0.41, 0.06, g(0, y, 0), 'accent_power', 32))            # amber band
    o.append(box(gs(0.5, 1.8, 0.06), g(0, 1.4, 0.4), 'paint_light', 0.02))                         # door
    o.append(box(gs(0.05, 0.12, 0.04), g(0.17, 1.4, 0.44), 'dark_steel', 0.008))
    for k in range(3):                                                                          # steps
        o.append(box(gs(0.8, 0.06, 0.32), g(0, 0.36 - k * 0.12 + 0.08, 0.6 + k * 0.3), 'galvanised', 0.01))
    o.append(tube_path([g(0.42, 0.3, 1.4), g(0.42, 1.0, 0.75), g(0.42, 1.2, 0.48)], 0.02, 'galvanised', 6))
    # nacelle: a rounded body facing -z where the rotor sits (the game places the rotor at y 16.1, z 0.95)
    Y = 16.1
    o.append(cyl(0.45, 0.25, g(0, 15.75, 0), 'turbine_white', 24))                                 # yaw bearing
    body = box(gs(0.9, 0.9, 2.4), g(0, Y, -0.15), 'turbine_white', 0.3, segs=4)
    o.append(body)
    o.append(box(gs(0.92, 0.08, 1.6), g(0, Y + 0.1, -0.3), 'accent_power', 0.02))
    for k in range(6):                                                                          # cooling fins at the back
        o.append(box(gs(0.02, 0.5, 0.5), g(-0.25 + k * 0.1, Y + 0.05, -1.5), 'galvanised', 0.004))
    o.append(cyl(0.02, 0.6, g(0, Y + 0.75, -1.0), 'galvanised', 8))                               # anemometer mast
    for k in range(3):
        a = k * 2 * math.pi / 3
        o.append(cyl(0.04, 0.05, g(math.cos(a) * 0.12, Y + 1.05, -1.0 + math.sin(a) * 0.12), 'paint_dark', 8))
    o.append(box(gs(0.3, 0.02, 0.04), g(0, Y + 1.02, -1.0), 'paint_dark', 0.004))
    o.append(cyl(0.06, 0.12, g(0, Y + 0.5, -0.9), 'glow_alert', 10))                               # aviation light
    save(P('wind_tower'), o)


def wind_rotor():
    """Hub, spinner and three 7 m blades in the x/z plane (Blender x/y), spinning about the node's up axis. Real airfoil
    sections with twist and taper, red tips for aviation."""
    reset(); o = []
    o.append(cyl(0.38, 0.5, V((0, 0, 0)), 'turbine_white', 28, bevel=0.06))
    bpy.ops.mesh.primitive_uv_sphere_add(segments=28, ring_count=14, radius=0.4, location=(0, 0, 0.25))
    sp = bpy.context.view_layer.objects.active; sp.scale = (1, 1, 1.5)
    bpy.ops.object.transform_apply(scale=True)
    bm = bmesh.new(); bm.from_mesh(sp.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -0.01], context='VERTS')
    bm.to_mesh(sp.data); bm.free()
    sp.data.materials.append(mat('turbine_white')); shade_smooth(sp); o.append(sp)
    o.append(cyl(0.3, 0.04, V((0, 0, -0.27)), 'accent_power', 28))
    foil = [(1.0, 0.0), (0.75, 0.05), (0.45, 0.085), (0.2, 0.09), (0.05, 0.06), (0.0, 0.0), (0.05, -0.035), (0.2, -0.045), (0.45, -0.035), (0.75, -0.015)]
    stations = [(0.35, 0.34, 0.6, 30), (0.9, 0.62, 0.32, 24), (2.0, 0.55, 0.22, 16), (3.5, 0.42, 0.18, 10), (5.0, 0.3, 0.15, 5), (6.3, 0.18, 0.14, 2), (7.0, 0.06, 0.13, 0)]
    for k in range(3):
        a = 2 * math.pi * k / 3
        for tip in (False, True):
            bm = bmesh.new()
            rings = []
            sel = [s for s in stations if (s[0] >= 5.8) == tip or (not tip and s[0] == 6.3) or (tip and s[0] == 5.0 and False)]
            if tip:
                sel = [st for st in stations if st[0] >= 6.3]
            else:
                sel = [st for st in stations if st[0] <= 6.3]
            for r, chord, thick, twist in sel:
                tw = math.radians(twist)
                ring = []
                for fx, fz in foil:
                    x = (fx - 0.3) * chord
                    z = fz * chord * (thick / 0.1) * (1.0 if r > 0.5 else 2.5)
                    ring.append(bm.verts.new(V((r, math.cos(tw) * x - math.sin(tw) * z, math.sin(tw) * x + math.cos(tw) * z))))
                rings.append(ring)
            n = len(foil)
            for r0, r1 in zip(rings, rings[1:]):
                for j in range(n):
                    bm.faces.new((r0[j], r0[(j + 1) % n], r1[(j + 1) % n], r1[j]))
            bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
            ob = obj_from_bmesh(bm, 'blade', mat('red_paint' if tip else 'turbine_white'))
            ob.rotation_euler = (0, 0, a)
            shade_smooth(ob)
            o.append(ob)
    body = join(o, 'Rotor')
    export(P('wind_rotor'), [body])
    print('wind_rotor', tris(body), 'tris')


def roof_unit():
    """Packaged rooftop air unit, 2.5 x 1.6 m, on a curb, with two fans on top and a duct into the roof."""
    reset(); o = []
    o.append(box(gs(2.3, 0.12, 1.4), g(0, 0.06, 0), 'galvanised', 0.01))
    o.append(box(gs(2.5, 0.9, 1.6), g(0, 0.57, 0), 'paint_white', 0.05))
    o.append(box(gs(2.52, 0.05, 1.62), g(0, 1.02, 0), 'paint_light', 0.02))
    o += louvres(1.0, 0.55, g(0.55, 0.55, 0.805), '-Y')
    o += louvres(1.2, 0.55, g(0, 0.55, -0.805), '+Y')
    o += louvres(1.2, 0.55, g(1.255, 0.55, 0), '+X')
    o.append(box(gs(0.7, 0.6, 0.03), g(-0.7, 0.57, 0.81), 'paint_light', 0.01))           # service door
    o.append(box(gs(0.03, 0.15, 0.04), g(-0.42, 0.6, 0.83), 'steel', 0.005))
    o.append(box(gs(0.3, 0.08, 0.02), g(-0.7, 0.95, 0.82), 'accent_cooling', 0))
    for x in (-0.6, 0.6):
        o += fan_shroud(0.42, g(x, 1.12, 0), 0.14)
        o.append(fan(0.38, g(x, 1.1, 0), 'FanBlade'))
    o.append(box(gs(0.5, 0.25, 0.5), g(-0.9, 0.12, -0.9), 'galvanised', 0.02))              # duct down into the roof
    # details: refrigerant lines (insulated + copper), isolator box with conduit, lifting lugs, panel handles, nameplate
    for dz, m, r in ((0.25, 'rubber', 0.035), (0.4, 'copper', 0.018)):
        o.append(tube_path([g(-1.25, 0.35, dz), g(-1.45, 0.35, dz), g(-1.5, 0.25, dz), g(-1.5, 0.02, dz)], r, m, 8))
    o.append(box(gs(0.04, 0.3, 0.22), g(-1.27, 0.65, -0.35), 'paint_grey', 0.008))
    o.append(box(gs(0.03, 0.08, 0.04), g(-1.3, 0.68, -0.35), 'red_paint', 0.004))
    o.append(tube_path([g(-1.27, 0.5, -0.35), g(-1.32, 0.3, -0.35), g(-1.35, 0.03, -0.35)], 0.015, 'galvanised', 6))
    for x in (-1.2, 1.2):
        for z in (-0.75, 0.75):
            o.append(torus(0.04, 0.01, g(x, 1.08, z), 'dark_steel', (math.radians(90), 0, 0), 10, 5))
    for x in (0.15, 0.55, 0.95):
        o.append(box(gs(0.1, 0.025, 0.03), g(x, 0.88, 0.815), 'steel', 0.004))
    o.append(box(gs(0.2, 0.1, 0.012), g(-0.15, 0.85, 0.81), 'steel', 0.003))
    save(P('roof_unit'), o, keep_separate=())


def park_bench():
    """2 m park bench: cast-iron sides with armrests, curved wooden seat and back slats."""
    reset(); o = []
    for x in (-0.88, 0.88):
        o.append(tube_path([g(x, 0, 0.22), g(x, 0.43, 0.18), g(x, 0.45, -0.18), g(x, 0, -0.25)], 0.03, 'dark_steel', 8))   # leg frame
        o.append(tube_path([g(x, 0.43, -0.2), g(x, 0.62, -0.26), g(x, 0.88, -0.32)], 0.028, 'dark_steel', 8))           # back post
        o.append(tube_path([g(x, 0.45, 0.2), g(x, 0.66, 0.18), g(x, 0.66, -0.2)], 0.025, 'dark_steel', 8))             # armrest
        o.append(box(gs(0.07, 0.03, 0.3), g(x, 0.67, 0.0), 'wood', 0.01))
    for k in range(5):
        z = 0.17 - k * 0.085
        o.append(box(gs(1.9, 0.035, 0.07), g(0, 0.45 + (0.01 if k in (0, 4) else 0), z), 'wood', 0.012))
    for k in range(3):
        y = 0.56 + k * 0.11
        o.append(box(gs(1.9, 0.09, 0.03), g(0, y, -0.25 - k * 0.025), 'wood', 0.01, (math.radians(-14), 0, 0)))
    o.append(box(gs(0.5, 0.08, 0.01), g(0, 0.36, 0.2), 'accent_power', 0))                                         # small plaque
    save(P('park_bench'), o)


def picnic_table():
    """Wooden picnic table with two attached benches, 2 x 2 m."""
    reset(); o = []
    for k in range(5):
        o.append(box(gs(1.8, 0.04, 0.15), g(0, 0.74, -0.32 + k * 0.16), 'wood', 0.012))                                 # table top
    for x in (-0.7, 0.7):
        for z in (-1, 1):
            o.append(box(gs(0.07, 0.95, 0.07), g(x, 0.37, z * 0.36), 'wood', 0.01, (math.radians(z * 32), 0, 0)))      # A-frame legs
        o.append(box(gs(0.07, 0.07, 1.55), g(x, 0.4, 0), 'wood', 0.01))                                                 # cross bar under the seats
        o.append(box(gs(0.06, 0.06, 0.7), g(x, 0.68, 0), 'wood', 0.01))
    for z in (-0.68, 0.68):
        for k in range(2):
            o.append(box(gs(1.8, 0.04, 0.12), g(0, 0.44, z - 0.065 + k * 0.13), 'wood', 0.01))                         # bench seats
    save(P('picnic_table'), o)


def terrace_set():
    """Round bistro table with four chairs under a canvas parasol, 2 x 2 m."""
    reset(); o = []
    o.append(cyl(0.38, 0.03, g(0, 0.73, 0), 'paint_light', 28, bevel=0.01))
    o.append(cyl(0.025, 0.7, g(0, 0.37, 0), 'dark_steel', 10))
    o.append(cyl(0.22, 0.03, g(0, 0.015, 0), 'dark_steel', 20))
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        cx, cz = math.cos(a) * 0.68, math.sin(a) * 0.68
        rot = (0, 0, -a + math.pi / 2)
        seat = box(gs(0.42, 0.04, 0.42), g(cx, 0.45, cz), 'navy', 0.015)
        seat.rotation_euler = (0, 0, -a - math.pi / 2); o.append(seat)
        bx, bz = math.cos(a) * 0.88, math.sin(a) * 0.88
        back = box(gs(0.42, 0.36, 0.03), g(bx, 0.7, bz), 'navy', 0.01)
        back.rotation_euler = (0, 0, -a - math.pi / 2); o.append(back)
        for dx, dz in ((-0.17, -0.17), (0.17, -0.17), (-0.17, 0.17), (0.17, 0.17)):
            ca, sa = math.cos(a), math.sin(a)
            o.append(cyl(0.012, 0.45, g(cx + dx * ca - dz * sa, 0.225, cz + dx * sa + dz * ca), 'steel', 6, bevel=0))
    o.append(cyl(0.02, 2.3, g(0, 1.15, 0), 'paint_light', 8))                                                          # parasol pole
    o.append(cyl(1.25, 0.45, g(0, 2.2, 0), 'paint_white', 8, r2=0.05, bevel=0.0))                                      # canvas
    o.append(cyl(1.26, 0.12, g(0, 1.98, 0), 'accent_power', 8, r2=1.2, bevel=0.0))                                     # valance
    o.append(cyl(0.05, 0.12, g(0, 2.48, 0), 'paint_light', 8))
    save(P('terrace_set'), o)


if __name__ == '__main__':
    only = set(os.environ.get('ONLY', '').split(',')) - {''}
    fns = [guard_booth, intercom, ped_gate, barrier_post, barrier_arm, lambda: sliding_gate(3), lambda: sliding_gate(6),
           solar_panel, wind_tower, wind_rotor, roof_unit, park_bench, picnic_table, terrace_set]
    for f in fns:
        if not only or f.__name__ in only:
            f()
