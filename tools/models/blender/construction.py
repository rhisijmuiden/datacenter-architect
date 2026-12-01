"""Builds the building-site and loading-dock models (own models, CC0 like the game).

    python3 tools/models/blender/construction.py game/assets/models/made

Godot coordinates through g()/gs() (x right, y up, z forward = the front). Origins sit on the ground.

Building site:
- scaffold_bay: one 2 m wide, 2 m high lift of tube-and-fitting scaffold, 0.75 m deep; the outer face is +z. Standards
  at the corners with couplers, ledgers and transoms at the top, a steel deck, toe board, two guard rails and a face
  brace. The game stacks bays along every facade and up to the working height. scaffold_base: sole boards and jacks.
- scaffold_net: green debris netting over one bay's outer face (material site_net, see-through in the game).
- site_fence: a 3.5 m temporary mesh fence panel on two rubber feet with a coupler clamp; site_banner: a printed PVC
  banner tied to a panel (material site_banner, recoloured in the company colour; the game adds the logo).
- site_cabin: a 6 m welfare cabin (corrugated steel, windows with bars, door, step, air conditioner, lamp);
  site_stair: the steel stair up to a second cabin stacked on top. site_toilet, skip_bin, store_container.
- rebar_bundle, pipe_stack, formwork_stack, cable_drum, light_tower (trailer mast with four flood lights, material lamp).
- Tower crane parts for big sites: tower_base (cross base with ballast), tower_mast (3 m lattice section),
  tower_slew (slewing ring, platform and cab; origin on top of the mast), tower_jib (2.5 m section along +z),
  tower_counterjib (along -z with ballast and the hoist winch). The trolley and hook are the mobile crane's.

Loading dock (the door's outer face is z = 0, outside is +z):
- dock_leveler: hinged steel plate with chequer ribs and yellow edges in the dock floor (inside, -z).
- dock_seal_side / dock_seal_head: black foam pads round the opening with yellow guide stripes (1 m high; the game
  scales the side pads to the wall). dock_bumper: moulded rubber bumper on a steel plate.
- dock_light: swing-arm loading light on the inside wall. dock_signal: red/green traffic light housing (the game
  lights the lenses). dock_bollard: yellow steel bollard. wheel_chock: chock on a chain hook.
- forklift (body, wheels, overhead guard, LPG bottle) with forklift_mast (outer mast) and forklift_forks (carriage
  and forks, node "Forks" moves up). crate_rack (a rack wrapped on a pallet) and crate_boxes (boxes on a pallet).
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
    'scaffold_board': ((0.62, 0.46, 0.28, 1), 0.0, 0.8),
    'site_net': ((0.18, 0.42, 0.22, 1), 0.0, 0.9),
    'site_banner': ((0.12, 0.2, 0.32, 1), 0.0, 0.6),
    'fence_foot': ((0.75, 0.32, 0.1, 1), 0.0, 0.85),
    'cabin_paint': ((0.84, 0.86, 0.86, 1), 0.1, 0.5),
    'cabin_trim': ((0.16, 0.32, 0.55, 1), 0.1, 0.45),
    'toilet_blue': ((0.1, 0.34, 0.66, 1), 0.0, 0.4),
    'skip_paint': ((0.85, 0.55, 0.08, 1), 0.2, 0.55),
    'container_paint': ((0.2, 0.36, 0.28, 1), 0.2, 0.5),
    'rebar': ((0.36, 0.22, 0.15, 1), 0.6, 0.75),
    'formwork': ((0.62, 0.2, 0.12, 1), 0.0, 0.5),
    'plywood': ((0.8, 0.65, 0.45, 1), 0.0, 0.75),
    'pipe_orange': ((0.85, 0.42, 0.12, 1), 0.0, 0.45),
    'debris': ((0.42, 0.38, 0.33, 1), 0.0, 0.95),
    'crane_yellow': ((0.96, 0.75, 0.0, 1), 0.1, 0.45),
    'ballast': ((0.35, 0.37, 0.4, 1), 0.0, 0.85),
    'headlight': ((0.9, 0.92, 0.95, 1), 0.2, 0.05),
    'foam_black': ((0.035, 0.035, 0.04, 1), 0.0, 0.95),
    'chequer': ((0.5, 0.52, 0.54, 1), 0.8, 0.45),
    'forklift_paint': ((0.92, 0.6, 0.06, 1), 0.1, 0.4),
    'cardboard': ((0.66, 0.5, 0.32, 1), 0.0, 0.85),
    'wrap': ((0.85, 0.88, 0.9, 1), 0.0, 0.25),
    'lpg': ((0.9, 0.9, 0.88, 1), 0.3, 0.4),
    'car_glass': ((0.05, 0.07, 0.09, 1), 0.3, 0.05),
})


def g(x, y, z):
    return V((x, -z, y))


def gs(w, h, d):
    return (w, d, h)


RX = (0, math.radians(90), 0)    # cylinder axis along Godot x
RZ = (math.radians(90), 0, 0)    # cylinder axis along Godot z


def tube(a, b, r, m, verts=8):
    """A straight round bar between two Godot points."""
    return tube_path([g(*a), g(*b)], r, m, verts)


# ---------------------------------------------------------------- scaffold

def scaffold_bay():
    reset(); o = []
    T, W, D, H = 'galvanised', 2.0, 0.75, 2.0
    r = 0.024
    for x in (-W / 2, W / 2):
        for z in (-D / 2, D / 2):
            o.append(cyl(r, H, g(x, H / 2, z), T, 8, bevel=0))                                  # standards
            for y in (0.0, H):                                                                # couplers
                o.append(box(gs(0.07, 0.08, 0.07), g(x, y - 0.06 if y > 0 else 0.06, z), 'dark_steel', 0))
    for z in (-D / 2, D / 2):
        o.append(cyl(r, W, g(0, H - 0.05, z), T, 8, RX, 0))                                     # ledgers
    for x in (-W / 2 + 0.05, 0, W / 2 - 0.05):
        o.append(cyl(r, D + 0.1, g(x, H - 0.02, 0), T, 8, RZ, 0))                                # transoms
    for i in range(3):                                                                         # steel deck planks
        z = -D / 2 + 0.13 + i * 0.245
        o.append(box(gs(W - 0.04, 0.05, 0.23), g(0, H + 0.03, z), 'galvanised', 0.008))
    o.append(box(gs(W, 0.15, 0.03), g(0, H + 0.13, D / 2 - 0.02), 'scaffold_board', 0.005))        # toe board
    for y in (0.5, 1.0):                                                                       # guard rails (outer face)
        o.append(cyl(r, W, g(0, H + y, D / 2), T, 8, RX, 0))
    # face brace, alternate direction per stack is done by the game mirroring x
    o.append(tube((-W / 2, 0.08, D / 2 + 0.04), (W / 2, H - 0.08, D / 2 + 0.04), r, T))
    # ledger on the inner face, half way: a handhold for the next lift
    o.append(cyl(r, W, g(0, H * 0.5, -D / 2), T, 8, RX, 0))
    save(P('scaffold_bay'), o)


def scaffold_base():
    reset(); o = []
    for x in (-1.0, 1.0):
        o.append(box(gs(0.24, 0.04, 1.0), g(x, 0.02, 0), 'scaffold_board', 0.005))               # sole board
        for z in (-0.375, 0.375):
            o.append(box(gs(0.15, 0.008, 0.15), g(x, 0.045, z), 'dark_steel', 0))               # base plate
            o.append(cyl(0.016, 0.2, g(x, 0.14, z), 'steel', 8, bevel=0))                         # screw jack
            o.append(box(gs(0.09, 0.03, 0.09), g(x, 0.12, z), 'dark_steel', 0.005))
    save(P('scaffold_base'), o)


def scaffold_net():
    reset(); o = []
    o.append(box(gs(2.0, 2.0, 0.01), g(0, 1.0, 0.43), 'site_net', 0))
    for x in (-0.9, -0.3, 0.3, 0.9):
        for y in (0.1, 1.9):
            o.append(box(gs(0.03, 0.03, 0.02), g(x, y, 0.42), 'dark_steel', 0))                   # ties
    save(P('scaffold_net'), o)


# ---------------------------------------------------------------- site fence, banner

def site_fence():
    reset(); o = []
    W, H = 3.5, 2.0
    T = 'galvanised'
    for x in (-W / 2 + 0.05, W / 2 - 0.05):
        o.append(cyl(0.02, H, g(x, H / 2 + 0.12, 0), T, 8, bevel=0))
        o.append(box(gs(0.2, 0.14, 0.62), g(x, 0.07, 0), 'fence_foot', 0.03))                        # rubber foot
        o.append(box(gs(0.08, 0.04, 0.06), g(x, 0.16, 0), 'fence_foot', 0.01))
    for y in (0.13, H + 0.11):
        o.append(cyl(0.02, W - 0.1, g(0, y, 0), T, 8, RX, 0))
    # welded mesh: thin wires on a 100 x 250 mm grid
    nx = 34
    for i in range(nx + 1):
        x = -W / 2 + 0.07 + i * (W - 0.14) / nx
        o.append(box(gs(0.006, H - 0.04, 0.006), g(x, H / 2 + 0.12, 0), T, 0))
    for k in range(8):
        y = 0.25 + k * (H - 0.25) / 7.6
        o.append(box(gs(W - 0.12, 0.006, 0.006), g(0, y, 0.004), T, 0))
    o.append(box(gs(0.07, 0.12, 0.06), g(W / 2 - 0.05, 1.4, 0), 'dark_steel', 0.01))                 # coupler clamp
    o.append(box(gs(0.07, 0.12, 0.06), g(W / 2 - 0.05, 0.6, 0), 'dark_steel', 0.01))
    save(P('site_fence'), o)


def site_banner():
    """A printed banner on the outer (+z) face of a fence panel, tied at its corners."""
    reset(); o = []
    o.append(box(gs(3.2, 1.0, 0.008), g(0, 1.45, 0.02), 'site_banner', 0))
    o.append(box(gs(3.2, 0.06, 0.009), g(0, 1.92, 0.021), 'paint_white', 0))
    o.append(box(gs(3.2, 0.06, 0.009), g(0, 0.98, 0.021), 'paint_white', 0))
    for x in (-1.55, -0.5, 0.5, 1.55):
        for y in (1.92, 0.98):
            o.append(cyl(0.012, 0.012, g(x, y, 0.027), 'steel', 8, RZ, 0))                           # eyelets
            o.append(box(gs(0.01, 0.05, 0.03), g(x, y, 0.012), 'paint_dark', 0))                     # cable ties
    save(P('site_banner'), o)


# ---------------------------------------------------------------- cabins and site stores

def window(o, x, y, z, w, h, face='+z', bars=True):
    s = 1 if face in ('+z', '+x') else -1
    if face in ('+z', '-z'):
        o.append(box(gs(w + 0.08, h + 0.08, 0.05), g(x, y, z + s * 0.02), 'paint_dark', 0.01))
        o.append(box(gs(w, h, 0.03), g(x, y, z + s * 0.04), 'car_glass', 0.005))
        o.append(box(gs(w, 0.03, 0.02), g(x, y, z + s * 0.055), 'paint_dark', 0))
        if bars:
            for i in range(5):
                o.append(cyl(0.008, h, g(x - w / 2 + (i + 0.5) * w / 5, y, z + s * 0.09), 'steel', 6, bevel=0))
    else:
        o.append(box(gs(0.05, h + 0.08, w + 0.08), g(x + s * 0.02, y, z), 'paint_dark', 0.01))
        o.append(box(gs(0.03, h, w), g(x + s * 0.04, y, z), 'car_glass', 0.005))


def cabin_body(o, L=6.0, D=2.5, H=2.6):
    """A welfare cabin, long side along x, door and windows on the +z face."""
    o.append(box(gs(L, 0.18, D), g(0, 0.09, 0), 'paint_dark', 0.02))                                    # base frame
    o.append(box(gs(L - 0.04, H - 0.3, D - 0.04), g(0, 0.18 + (H - 0.3) / 2, 0), 'cabin_paint', 0.02))
    for x in (-L / 2 + 0.06, L / 2 - 0.06):                                                             # corner posts
        for z in (-D / 2 + 0.06, D / 2 - 0.06):
            o.append(box(gs(0.14, H, 0.14), g(x, H / 2, z), 'cabin_trim', 0.02))
    o.append(box(gs(L + 0.04, 0.14, D + 0.04), g(0, H - 0.07, 0), 'cabin_trim', 0.02))                  # roof frame
    o.append(box(gs(L - 0.2, 0.04, D - 0.2), g(0, H - 0.02, 0), 'galvanised', 0.01))
    # ribs on the long faces
    for s in (-1, 1):
        for i in range(int(L / 0.25)):
            x = -L / 2 + 0.25 + i * 0.25
            if x > L / 2 - 0.2: break
            o.append(box(gs(0.04, H - 0.36, 0.02), g(x, 0.18 + (H - 0.3) / 2, s * (D / 2 - 0.01)), 'cabin_paint', 0.006))
    # door with a handle, windows with bars, an air conditioner and a lamp over the door
    o.append(box(gs(0.95, 2.05, 0.05), g(-L / 2 + 1.0, 1.2, D / 2 + 0.01), 'cabin_trim', 0.01))
    o.append(box(gs(0.12, 0.03, 0.05), g(-L / 2 + 0.65, 1.2, D / 2 + 0.05), 'steel', 0.005))
    for x in (0.4, 1.9):
        window(o, x, 1.55, D / 2, 1.1, 0.85)
    window(o, -L / 2, 1.55, 0.3, 0.9, 0.85, '-x', False)
    o.append(box(gs(0.7, 0.45, 0.3), g(2.2, 2.05, -D / 2 - 0.15), 'paint_white', 0.03))                 # air conditioner
    o += louvres(0.5, 0.3, g(2.2, 2.05, -D / 2 - 0.31), '+Y', m='paint_grey')
    o.append(box(gs(0.3, 0.1, 0.12), g(-L / 2 + 1.0, 2.38, D / 2 + 0.08), 'lamp', 0.02))


def site_cabin():
    reset(); o = []
    cabin_body(o)
    o.append(box(gs(1.0, 0.2, 0.6), g(-2.0, 0.1, 1.55), 'galvanised', 0.02))                              # step
    for x in (-2.45, -1.55):
        o.append(box(gs(0.04, 0.2, 0.6), g(x, 0.1, 1.55), 'dark_steel', 0))
    save(P('site_cabin'), o)


def site_stair():
    """Steel stair along the +z face of the lower cabin up to the door of the upper one (landing at y 2.6)."""
    reset(); o = []
    n = 13
    for i in range(n):
        x = 0.9 - i * 0.22
        y = 0.2 * (i + 1)
        o.append(box(gs(0.24, 0.04, 0.9), g(x, y, 0.45), 'galvanised', 0.005))
    for z in (0.0, 0.9):
        o.append(tube((1.05, 0.0, z), (-1.9, 2.62, z), 0.05, 'cabin_trim', 6))                              # stringers
        o.append(tube((1.05, 1.0, z), (-1.9, 3.62, z), 0.025, 'hazard', 6))                                # handrails
        for i in range(4):
            x = 0.9 - i * 0.85
            y = 0.2 + (0.9 - x) / 0.22 * 0.2
            o.append(cyl(0.02, 1.0, g(x, y + 0.5, z), 'galvanised', 6, bevel=0))
    o.append(box(gs(1.2, 0.06, 1.0), g(-2.4, 2.62, 0.45), 'galvanised', 0.01))                              # landing
    for x in (-1.85, -2.95):
        o.append(cyl(0.04, 2.62, g(x, 1.31, 0.9), 'cabin_trim', 8, bevel=0))
    o.append(cyl(0.025, 1.2, g(-2.4, 3.62, 0.95), 'hazard', 6, RX, 0))
    save(P('site_stair'), o)


def site_toilet():
    reset(); o = []
    o.append(box(gs(1.15, 0.12, 1.15), g(0, 0.06, 0), 'paint_dark', 0.02))
    o.append(box(gs(1.1, 2.1, 1.1), g(0, 1.17, 0), 'toilet_blue', 0.04))
    o.append(cyl(0.62, 0.12, g(0, 2.27, 0), 'paint_white', 20, bevel=0.03))
    o.append(box(gs(0.8, 1.9, 0.03), g(0, 1.1, 0.56), 'toilet_blue', 0.01))
    o.append(box(gs(0.1, 0.05, 0.04), g(-0.3, 1.1, 0.59), 'paint_white', 0.005))
    o.append(box(gs(0.18, 0.06, 0.02), g(0.15, 1.6, 0.585), 'glow_ok', 0))                                  # free / occupied slider
    for x in (-0.25, 0.25):
        o.append(box(gs(0.3, 0.04, 0.02), g(x, 2.0, 0.57), 'paint_dark', 0))                                # vents
    save(P('site_toilet'), o)


def skip_bin():
    reset(); o = []
    o.append(box(gs(1.7, 0.9, 3.4), g(0, 0.55, 0), 'skip_paint', 0.04))
    o.append(box(gs(1.85, 0.12, 3.55), g(0, 1.0, 0), 'skip_paint', 0.02))
    for z in (-1.9, 1.9):
        o.append(box(gs(1.9, 0.6, 0.6), g(0, 0.55, z * 0.92), 'skip_paint', 0.05, (math.radians(30 if z > 0 else -30), 0, 0)))
    for x in (-0.95, 0.95):
        for z in (-1.0, 0.0, 1.0):
            o.append(box(gs(0.04, 0.7, 0.08), g(x, 0.6, z), 'skip_paint', 0.01))
        o.append(torus(0.1, 0.02, g(x * 1.02, 0.95, -1.5), 'steel', (0, math.radians(90), 0), 12, 4))
    rnd = random.Random(4)
    o.append(box(gs(1.6, 0.2, 3.2), g(0, 0.95, 0), 'debris', 0.05))
    for i in range(14):                                                                                    # rubble and offcuts
        m = rnd.choice(['debris', 'plywood', 'rebar', 'paint_light', 'formwork'])
        o.append(box(gs(rnd.uniform(0.2, 0.7), rnd.uniform(0.05, 0.25), rnd.uniform(0.1, 0.5)),
                     g(rnd.uniform(-0.6, 0.6), rnd.uniform(1.0, 1.25), rnd.uniform(-1.4, 1.4)), m, 0.01,
                     (rnd.uniform(-0.4, 0.4), rnd.uniform(-0.4, 0.4), rnd.uniform(0, 3))))
    save(P('skip_bin'), o)


def store_container():
    """A 10 ft site store (3 x 2.4 x 2.6) with corrugated sides and cargo doors on +z."""
    reset(); o = []
    L, D, H = 2.4, 3.0, 2.6
    o.append(box(gs(L, H, D), g(0, H / 2, 0), 'container_paint', 0.02))
    for s in (-1, 1):
        for i in range(14):
            z = -D / 2 + 0.15 + i * 0.2
            o.append(box(gs(0.03, H - 0.25, 0.1), g(s * (L / 2 + 0.01), H / 2, z), 'container_paint', 0.01))
    for x in (-L / 2 + 0.06, L / 2 - 0.06):
        for z in (-D / 2 + 0.06, D / 2 - 0.06):
            for y in (0.06, H - 0.06):
                o.append(box(gs(0.16, 0.12, 0.16), g(x, y, z), 'dark_steel', 0.01))                          # corner castings
    for x in (-0.6, 0.6):
        o.append(box(gs(1.15, H - 0.2, 0.04), g(x, H / 2, D / 2 + 0.01), 'container_paint', 0.01))
        for k in (-0.3, 0.3):
            o.append(cyl(0.018, H - 0.35, g(x + k, H / 2, D / 2 + 0.06), 'steel', 6, bevel=0))               # locking bars
    o.append(box(gs(0.2, 0.15, 0.05), g(0.0, 1.2, D / 2 + 0.07), 'hazard', 0.01))                          # padlock box
    save(P('store_container'), o)


def rebar_bundle():
    reset(); o = []
    rnd = random.Random(7)
    for i in range(5):
        for k in range(6 - i % 2):
            o.append(cyl(0.016, 6.0, g(-0.3 + k * 0.11 + (i % 2) * 0.055, 0.13 + i * 0.03, rnd.uniform(-0.05, 0.05)), 'rebar', 6, RZ, 0))
    for z in (-2.2, 0, 2.2):
        o.append(box(gs(0.9, 0.1, 0.1), g(0, 0.05, z), 'wood', 0.01))                                       # dunnage
        o.append(box(gs(0.72, 0.18, 0.02), g(0, 0.2, z), 'cable_dark', 0))                                 # strap
    save(P('rebar_bundle'), o)


def pipe_stack():
    reset(); o = []
    for row in range(3):
        for k in range(4 - row):
            x = -0.48 + k * 0.32 + row * 0.16
            y = 0.25 + row * 0.28
            o.append(cyl(0.16, 4.0, g(x, y, 0), 'pipe_orange', 20, RZ, 0.01))
            o.append(cyl(0.13, 4.02, g(x, y, 0), 'paint_dark', 16, RZ, 0))
    for z in (-1.5, 1.5):
        o.append(box(gs(1.4, 0.1, 0.12), g(0, 0.05, z), 'wood', 0.01))
        for x in (-0.68, 0.68):
            o.append(box(gs(0.08, 0.3, 0.1), g(x, 0.2, z), 'wood', 0.01))
    save(P('pipe_stack'), o)


def formwork_stack():
    reset(); o = []
    for x in (-0.9, 0, 0.9):
        o.append(box(gs(0.1, 0.1, 2.4), g(x, 0.05, 0), 'wood', 0.01))
    for i in range(10):
        o.append(box(gs(2.5, 0.021, 1.25), g(0.01 * (i % 3), 0.115 + i * 0.022, 0.01 * (i % 2)), 'formwork' if i % 4 else 'plywood', 0.003))
    for i in range(6):                                                                                     # timber beams on top
        o.append(box(gs(2.4, 0.2, 0.08), g(0, 0.44, -0.5 + i * 0.2), 'hazard', 0.01))
    save(P('formwork_stack'), o)


def cable_drum():
    reset(); o = []
    for x in (-0.42, 0.42):
        o.append(cyl(0.65, 0.06, g(x, 0.65, 0), 'wood', 24, RX, 0.01))
    o.append(cyl(0.48, 0.78, g(0, 0.65, 0), 'cable_dark', 24, RX, 0.02))
    o.append(cyl(0.12, 0.95, g(0, 0.65, 0), 'steel', 12, RX, 0))
    for k in range(10):
        a = 2 * math.pi * k / 10
        o.append(box(gs(0.8, 0.05, 0.08), g(0, 0.65 + math.sin(a) * 0.5, math.cos(a) * 0.5), 'wood', 0.005, (a, 0, 0)))
    o.append(box(gs(0.3, 0.2, 0.01), g(0.48, 0.65, 0.2), 'label', 0, (0, math.radians(90), 0)))
    save(P('cable_drum'), o)


def light_tower():
    """Towable lighting tower: a generator box on a trailer, a 7 m mast with four flood lights (material lamp)."""
    reset(); o = []
    o.append(box(gs(1.3, 1.1, 2.2), g(0, 0.85, 0), 'hazard', 0.06))
    o += louvres(0.8, 0.5, g(0.66, 0.9, 0.3), '+X', m='paint_dark')
    o.append(box(gs(1.36, 0.08, 2.26), g(0, 1.42, 0), 'paint_dark', 0.02))
    for x in (-0.75, 0.75):
        o.append(cyl(0.3, 0.2, g(x, 0.3, 0), 'rubber', 18, RX, 0.04))
        o.append(cyl(0.17, 0.22, g(x, 0.3, 0), 'steel', 14, RX, 0.01))
    o.append(tube((0, 0.35, 1.1), (0, 0.35, 2.2), 0.04, 'paint_dark'))                                    # drawbar
    o.append(cyl(0.05, 0.3, g(0, 0.2, 2.1), 'paint_dark', 8, bevel=0))
    for x in (-0.6, 0.6):                                                                                 # outriggers
        for z in (-0.9, 0.9):
            o.append(cyl(0.035, 0.45, g(x * 1.4, 0.22, z), 'steel', 8, bevel=0))
            o.append(box(gs(0.2, 0.03, 0.2), g(x * 1.4, 0.015, z), 'dark_steel', 0))
            o.append(tube((x, 0.6, z), (x * 1.4, 0.45, z), 0.03, 'hazard'))
    for k, r in enumerate((0.09, 0.075, 0.06)):                                                           # telescopic mast
        o.append(cyl(r, 2.3, g(0, 1.45 + k * 2.1 + 1.15, -0.8), 'galvanised', 12, bevel=0))
    top = 1.45 + 3 * 2.1 + 0.2
    o.append(box(gs(1.3, 0.08, 0.12), g(0, top, -0.8), 'paint_dark', 0.01))
    for x in (-0.48, -0.16, 0.16, 0.48):
        o.append(box(gs(0.28, 0.24, 0.12), g(x, top - 0.18, -0.74), 'paint_dark', 0.02, (math.radians(-20), 0, 0)))
        o.append(box(gs(0.24, 0.2, 0.02), g(x, top - 0.2, -0.67), 'lamp', 0.005, (math.radians(-20), 0, 0)))
    save(P('light_tower'), o)


# ---------------------------------------------------------------- tower crane

def tower_base():
    reset(); o = []
    Y = 'crane_yellow'
    for a in (0, 90):
        o.append(box(gs(7.0, 0.5, 0.6), g(0, 0.25, 0), Y, 0.04, (0, 0, math.radians(a))))
    for x in (-1, 1):
        for z in (-1, 1):
            o.append(box(gs(1.2, 0.8, 1.2), g(x * 2.2, 0.9, z * 2.2), 'ballast', 0.04))
            o.append(box(gs(1.2, 0.8, 1.2), g(x * 2.2, 1.7, z * 2.2), 'ballast', 0.04))
            o.append(box(gs(1.0, 0.1, 1.0), g(x * 3.2, 0.05, z * 0.0) if z < 0 else g(0, 0.05, x * 3.2), 'wood', 0.01))
            o.append(tube((x * 0.8, 0.5, z * 0.8), (x * 1.6, 1.5, z * 1.6), 0.06, Y))
    o.append(box(gs(1.7, 0.6, 1.7), g(0, 0.6, 0), Y, 0.04))
    save(P('tower_base'), o)


def tower_lattice(name, w, seg, along='y', chord=0.14, lace=0.06):
    reset(); o = []
    Y = 'crane_yellow'
    for x, z in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
        o.append(box(gs(chord, seg, chord), g(x * w / 2, seg / 2, z * w / 2), Y, 0.02))
    for z in (-w / 2, w / 2):
        o.append(box(gs(w, lace, lace), g(0, 0.05, z), Y, 0.01))
    for x in (-w / 2, w / 2):
        o.append(box(gs(lace, lace, w), g(x, 0.05, 0), Y, 0.01))
    for k in range(2):                                                                                 # zig-zag lacing
        y0, y1 = k * seg / 2, (k + 1) * seg / 2
        for z in (-w / 2, w / 2):
            o.append(tube((-w / 2 if k == 0 else w / 2, y0, z), (w / 2 if k == 0 else -w / 2, y1, z), lace / 2, Y))
        for x in (-w / 2, w / 2):
            o.append(tube((x, y0, -w / 2 if k == 0 else w / 2), (x, y1, w / 2 if k == 0 else -w / 2), lace / 2, Y))
    # ladder inside one face
    for y in range(int(seg / 0.3)):
        o.append(cyl(0.012, 0.4, g(0, 0.15 + y * 0.3, -w / 2 + 0.25), 'galvanised', 6, RX, 0))
    for x in (-0.2, 0.2):
        o.append(cyl(0.015, seg, g(x, seg / 2, -w / 2 + 0.25), 'galvanised', 6, bevel=0))
    save(P(name), o)


def tower_mast():
    tower_lattice('tower_mast', 1.6, 3.0)


def tower_slew():
    """Slewing ring, platform and operator cab; origin at the top of the mast. The jib runs along +z."""
    reset(); o = []
    Y = 'crane_yellow'
    o.append(box(gs(1.9, 0.5, 1.9), g(0, 0.25, 0), Y, 0.04))
    o.append(cyl(1.0, 0.25, g(0, 0.62, 0), 'paint_dark', 32, bevel=0.02))
    o.append(box(gs(2.2, 0.6, 2.6), g(0, 1.05, 0), Y, 0.05))
    for x in (-1.15, 1.15):                                                                              # walkway rails
        o.append(cyl(0.025, 2.6, g(x, 1.85, 0), 'hazard', 6, RZ, 0))
        for z in (-1.2, 0, 1.2):
            o.append(cyl(0.02, 0.5, g(x, 1.6, z), 'hazard', 6, bevel=0))
    # cab on the side, big glass front and floor window
    o.append(box(gs(1.3, 1.9, 1.7), g(1.85, 1.4, 0.6), Y, 0.1, segs=3))
    o.append(box(gs(1.1, 1.3, 0.04), g(1.85, 1.55, 1.46), 'car_glass', 0.02))
    o.append(box(gs(0.04, 1.2, 1.3), g(2.51, 1.55, 0.6), 'car_glass', 0.02))
    o.append(box(gs(1.4, 0.08, 1.8), g(1.85, 2.38, 0.6), 'paint_dark', 0.02))
    o.append(box(gs(0.2, 0.1, 0.2), g(0, 1.42, -1.1), 'glow_alert', 0.02))                               # aircraft warning lamp
    o.append(box(gs(0.9, 0.6, 0.4), g(0, 1.65, -0.9), 'paint_grey', 0.04))                                # electrics box
    save(P('tower_slew'), o)


def tower_jib():
    """One 2.5 m triangular jib section along +z from the origin (origin at the bottom of the chords)."""
    reset(); o = []
    Y = 'crane_yellow'; seg = 2.5; w = 0.7; h = 1.2
    for x in (-w, w):
        o.append(box(gs(0.11, 0.11, seg), g(x, 0, seg / 2), Y, 0.015))
    o.append(box(gs(0.11, 0.11, seg), g(0, h, seg / 2), Y, 0.015))
    o.append(box(gs(2 * w, 0.06, 0.06), g(0, 0, 0.03), Y, 0.01))
    for x in (-w, w):
        o.append(tube((x, 0, 0), (0, h, seg / 2), 0.035, Y))
        o.append(tube((0, h, seg / 2), (x, 0, seg), 0.035, Y))
    o.append(tube((-w, 0, 0), (w, 0, seg / 2), 0.03, Y))
    o.append(box(gs(0.5, 0.03, seg), g(-w + 0.3, 0.07, seg / 2), 'galvanised', 0))                       # walkway grating
    save(P('tower_jib'), o)


def tower_counterjib():
    """Counter-jib along -z: two girders, a walkway, hoist winch and concrete ballast slabs at the end."""
    reset(); o = []
    Y = 'crane_yellow'; L = 8.0
    for x in (-0.6, 0.6):
        o.append(box(gs(0.16, 0.4, L), g(x, 0.2, -L / 2), Y, 0.02))
        o.append(cyl(0.025, L, g(x * 1.25, 1.2, -L / 2), 'hazard', 6, RZ, 0))
        for z in range(5):
            o.append(cyl(0.02, 0.8, g(x * 1.25, 0.8, -0.5 - z * 1.8), 'hazard', 6, bevel=0))
    for z in range(8):
        o.append(box(gs(1.36, 0.08, 0.08), g(0, 0.36, -0.5 - z * 1.0), Y, 0.01))
    o.append(box(gs(1.3, 0.03, L), g(0, 0.42, -L / 2), 'galvanised', 0))
    o.append(box(gs(1.1, 0.8, 1.2), g(0, 0.85, -2.5), 'paint_grey', 0.04))                                # winch house
    o.append(cyl(0.35, 0.9, g(0, 0.9, -3.4), 'dark_steel', 20, RX, 0.02))
    for k in range(4):
        o.append(box(gs(2.0, 1.8, 0.4), g(0, -0.2, -L + 0.3 + k * 0.42), 'ballast', 0.03))
    save(P('tower_counterjib'), o)


# ---------------------------------------------------------------- loading dock

def dock_leveler():
    """2.0 x 2.4 m leveller in the dock floor, the lip at the door (z = 0), reaching inside (-z)."""
    reset(); o = []
    W, L = 2.0, 2.4
    o.append(box(gs(W + 0.16, 0.06, L + 0.08), g(0, -0.02, -L / 2 - 0.02), 'dark_steel', 0.005))        # pit frame
    o.append(box(gs(W, 0.035, L), g(0, 0.02, -L / 2), 'chequer', 0.004))
    for i in range(int(W / 0.11)):                                                                       # chequer ribs
        for k in range(int(L / 0.22)):
            x = -W / 2 + 0.06 + i * 0.11; z = -0.1 - k * 0.22
            o.append(box(gs(0.05, 0.008, 0.012), g(x, 0.04, z), 'chequer', 0, (0, 0, math.radians(45 if (i + k) % 2 else -45))))
    o.append(box(gs(W, 0.03, 0.4), g(0, 0.015, 0.15), 'chequer', 0.004, (math.radians(-6), 0, 0)))       # lip over the gap
    for x in (-W / 2 - 0.05, W / 2 + 0.05):                                                              # yellow edges
        for i in range(6):
            o.append(box(gs(0.08, 0.01, 0.2), g(x, 0.04, -0.2 - i * 0.4), 'hazard' if i % 2 == 0 else 'paint_dark', 0))
    for i in range(8):
        o.append(cyl(0.03, 0.02, g(-0.7 + i * 0.2, 0.035, -0.04), 'steel', 8, RX, 0))                   # hinge knuckles
    save(P('dock_leveler'), o)


def dock_seal_side():
    """One side pad, 1 m high (scaled by the game), 0.25 wide, sticking out 0.3 m; a yellow stripe on its face."""
    reset(); o = []
    o.append(box(gs(0.28, 1.0, 0.06), g(0, 0.5, 0.03), 'dark_steel', 0.005))
    o.append(box(gs(0.26, 1.0, 0.26), g(0, 0.5, 0.18), 'foam_black', 0.05, segs=3))
    o.append(box(gs(0.06, 1.0, 0.01), g(0, 0.5, 0.315), 'hazard', 0))
    save(P('dock_seal_side'), o)


def dock_seal_head():
    """Head pad across a 3 m opening, hanging over the trailer roof."""
    reset(); o = []
    o.append(box(gs(3.5, 0.5, 0.06), g(0, 0.25, 0.03), 'dark_steel', 0.005))
    o.append(box(gs(3.5, 0.48, 0.3), g(0, 0.25, 0.2), 'foam_black', 0.06, segs=3))
    for x in (-1.2, 1.2):
        o.append(box(gs(0.3, 0.06, 0.01), g(x, 0.12, 0.355), 'hazard', 0))
    save(P('dock_seal_head'), o)


def dock_bumper():
    reset(); o = []
    o.append(box(gs(0.3, 0.55, 0.03), g(0, 0.275, 0.015), 'dark_steel', 0.005))
    o.append(box(gs(0.26, 0.48, 0.13), g(0, 0.275, 0.09), 'rubber', 0.03, segs=3))
    for y in (0.08, 0.47):
        for x in (-0.11, 0.11):
            o.append(cyl(0.015, 0.01, g(x, y, 0.035), 'steel', 8, RZ, 0))
    for i in range(3):
        o.append(box(gs(0.27, 0.02, 0.02), g(0, 0.15 + i * 0.12, 0.16), 'rubber', 0))
    save(P('dock_bumper'), o)


def dock_light():
    """Swing-arm loading light on the inside wall; wall at z = 0, arm out along +z... pointing into the room (-z)."""
    reset(); o = []
    o.append(box(gs(0.14, 0.24, 0.05), g(0, 0, -0.025), 'paint_dark', 0.01))
    o.append(tube((0, 0, -0.05), (0.0, 0.05, -0.6), 0.02, 'paint_grey'))
    o.append(tube((0.0, 0.05, -0.6), (0.35, 0.0, -0.95), 0.016, 'paint_grey'))
    o.append(cyl(0.11, 0.16, g(0.38, -0.05, -0.98), 'paint_dark', 16, (math.radians(65), 0, math.radians(30)), 0.01))
    o.append(cyl(0.09, 0.02, g(0.41, -0.11, -1.02), 'lamp', 16, (math.radians(65), 0, math.radians(30)), 0))
    save(P('dock_light'), o)


def dock_signal():
    """Red over green bay signal on the outside wall; lenses at y +0.12 (red) and -0.12 (green), z 0.1."""
    reset(); o = []
    o.append(box(gs(0.2, 0.46, 0.08), g(0, 0, 0.04), 'paint_dark', 0.02))
    for y in (0.12, -0.12):
        o.append(cyl(0.085, 0.02, g(0, y, 0.085), 'rubber', 16, RZ, 0))
        o.append(box(gs(0.2, 0.025, 0.1), g(0, y + 0.1, 0.11), 'paint_dark', 0.005))                       # visor
    save(P('dock_signal'), o)


def dock_bollard():
    reset(); o = []
    o.append(cyl(0.11, 1.2, g(0, 0.6, 0), 'hazard', 16, bevel=0.02))
    o.append(cyl(0.115, 0.05, g(0, 1.2, 0), 'hazard', 16, bevel=0.02))
    for y in (0.35, 0.85):
        o.append(cyl(0.113, 0.12, g(0, y, 0), 'paint_dark', 16, bevel=0))
    o.append(cyl(0.18, 0.02, g(0, 0.01, 0), 'dark_steel', 16, bevel=0))
    save(P('dock_bollard'), o)


def wheel_chock():
    reset(); o = []
    bm_parts = box(gs(0.25, 0.2, 0.35), g(0, 0.1, 0), 'hazard', 0.03)
    o.append(bm_parts)
    o.append(box(gs(0.24, 0.02, 0.3), g(0, 0.21, -0.04), 'paint_dark', 0, (math.radians(-28), 0, 0)))
    for i in range(6):
        o.append(torus(0.025, 0.006, g(0.0, 0.2 + i * 0.045, 0.2 + i * 0.02), 'steel', (0, math.radians(90 * (i % 2)), 0), 8, 4))
    save(P('wheel_chock'), o)


# ---------------------------------------------------------------- forklift and loads

def forklift():
    """Counterbalance forklift without its mast: front axle at z 0.55, the mast pivots at z 0.95, y 0.25."""
    reset(); o = []
    Y = 'forklift_paint'
    o.append(box(gs(1.06, 0.55, 1.7), g(0, 0.55, -0.15), Y, 0.08, segs=3))                                # chassis
    o.append(box(gs(1.1, 0.75, 0.55), g(0, 0.75, -1.0), 'paint_dark', 0.14, segs=3))                     # counterweight
    o.append(box(gs(0.9, 0.1, 0.8), g(0, 0.86, -0.35), 'paint_dark', 0.03))
    o.append(box(gs(0.5, 0.18, 0.45), g(0, 0.98, -0.45), 'paint_dark', 0.06, segs=3))                     # seat
    o.append(box(gs(0.5, 0.45, 0.12), g(0, 1.2, -0.68), 'paint_dark', 0.05, segs=3))
    o.append(cyl(0.16, 0.03, g(0, 1.4, 0.25), 'paint_dark', 16, (math.radians(-35), 0, 0), 0.01))        # steering wheel
    o.append(cyl(0.025, 0.45, g(0, 1.2, 0.33), 'paint_dark', 8, (math.radians(-35), 0, 0), 0))
    o.append(box(gs(0.8, 0.2, 0.2), g(0, 0.95, 0.45), Y, 0.04))                                           # dash
    for x in (-0.48, 0.48):                                                                                # overhead guard
        o.append(box(gs(0.06, 1.3, 0.06), g(x, 1.5, 0.45), 'paint_dark', 0.01, (math.radians(-6), 0, 0)))
        o.append(box(gs(0.06, 1.3, 0.06), g(x, 1.5, -0.75), 'paint_dark', 0.01))
    o.append(box(gs(1.02, 0.05, 1.35), g(0, 2.17, -0.15), 'paint_dark', 0.01))
    for i in range(6):
        o.append(box(gs(0.9, 0.03, 0.04), g(0, 2.2, -0.7 + i * 0.22), 'paint_dark', 0))
    o.append(box(gs(0.12, 0.08, 0.1), g(0, 2.24, -0.5), 'glow_power', 0.02))                              # beacon
    o.append(cyl(0.16, 0.75, g(0, 1.12, -1.1), 'lpg', 16, RX, 0.03))                                       # LPG bottle
    for x in (-0.38, 0.38):
        o.append(box(gs(0.14, 0.1, 0.06), g(x, 1.95, 0.5), 'lamp_housing' if 'lamp_housing' in kit.PALETTE else 'paint_dark', 0.02))
        o.append(box(gs(0.1, 0.07, 0.02), g(x, 1.95, 0.535), 'headlight', 0.01))
        o.append(box(gs(0.12, 0.06, 0.02), g(x * 1.2, 0.8, -1.29), 'glow_alert', 0.005))                  # tail lamps
    for x in (-0.45, 0.45):                                                                                # wheels
        for z, r in ((0.55, 0.3), (-0.85, 0.24)):
            o.append(cyl(r, 0.22, g(x * (1.0 if z > 0 else 0.95), r, z), 'rubber', 20, RX, 0.04))
            o.append(cyl(r * 0.55, 0.24, g(x * (1.0 if z > 0 else 0.95), r, z), 'forklift_paint', 14, RX, 0.01))
    o.append(box(gs(1.08, 0.03, 0.2), g(0, 0.3, -1.25), 'hazard', 0))
    save(P('forklift'), o)


def forklift_mast():
    """Outer mast, origin at its foot (forklift z 0.95, y 0.1); forks run up its front."""
    reset(); o = []
    for x in (-0.33, 0.33):
        o.append(box(gs(0.09, 2.1, 0.12), g(x, 1.15, 0), 'paint_dark', 0.01))
        o.append(box(gs(0.07, 2.0, 0.09), g(x * 0.82, 1.2, 0.04), 'dark_steel', 0.01))
        o.append(tube((x * 0.6, 0.3, -0.02), (x * 0.6, 2.1, -0.02), 0.012, 'cable_dark'))                    # chains
    for y in (0.15, 2.15):
        o.append(box(gs(0.75, 0.1, 0.1), g(0, y, 0), 'paint_dark', 0.01))
    o.append(cyl(0.05, 0.6, g(0, 0.6, -0.08), 'steel', 10, bevel=0))                                         # lift cylinder
    o.append(cyl(0.07, 0.7, g(0, 0.35, -0.08), 'paint_dark', 12, bevel=0))
    save(P('forklift_mast'), o)


def forklift_forks():
    """Carriage plate and two forks; origin where the fork blades meet the carriage at the bottom; blades along +z."""
    reset(); o = []
    o.append(box(gs(0.9, 0.45, 0.06), g(0, 0.28, -0.03), 'paint_dark', 0.01))
    for i in range(5):
        o.append(box(gs(0.03, 0.45, 0.04), g(-0.4 + i * 0.2, 0.28, 0.02), 'paint_dark', 0))                   # load guard
    o.append(box(gs(0.9, 0.5, 0.03), g(0, 0.8, -0.02), 'paint_dark', 0))
    for x in (-0.22, 0.22):
        o.append(box(gs(0.12, 0.05, 1.1), g(x, 0.025, 0.55), 'dark_steel', 0.01))
        o.append(box(gs(0.12, 0.45, 0.05), g(x, 0.25, 0.0), 'dark_steel', 0.01))
    save(P('forklift_forks'), o)


def euro_pallet(o, y=0.0):
    for x in (-0.38, 0, 0.38):
        o.append(box(gs(0.1, 0.1, 1.2), g(x, y + 0.05, 0), 'wood', 0.006))
    for z in (-0.52, -0.26, 0, 0.26, 0.52):
        o.append(box(gs(0.8, 0.022, 0.12), g(0, y + 0.11, z), 'wood', 0.004))


def crate_rack():
    """A customer rack upright on a pallet, wrapped in film with corner boards; origin at the pallet's floor."""
    reset(); o = []
    euro_pallet(o)
    o.append(box(gs(0.62, 2.0, 1.1), g(0, 0.12 + 1.0, 0), 'rack_black' if 'rack_black' in kit.PALETTE else 'paint_dark', 0.01))
    o.append(box(gs(0.66, 2.02, 1.14), g(0, 0.12 + 1.0, 0), 'wrap', 0.02))
    for x in (-0.33, 0.33):
        for z in (-0.57, 0.57):
            o.append(box(gs(0.06, 2.0, 0.06), g(x, 1.13, z), 'cardboard', 0.004))
    o.append(box(gs(0.68, 0.04, 1.16), g(0, 2.14, 0), 'cardboard', 0.004))
    o.append(box(gs(0.2, 0.14, 0.005), g(0.2, 1.6, 0.575), 'label', 0))
    for y in (0.4, 1.9):
        o.append(box(gs(0.69, 0.03, 1.17), g(0, y, 0), 'accent_power', 0))                                    # straps
    save(P('crate_rack'), o)


def crate_boxes():
    reset(); o = []
    euro_pallet(o)
    rnd = random.Random(3)
    for layer in range(3):
        for i in range(2):
            for k in range(3):
                h = 0.3
                o.append(box(gs(0.38, h, 0.38), g(-0.2 + i * 0.4, 0.13 + layer * 0.31 + h / 2, -0.4 + k * 0.4), 'cardboard', 0.01))
                o.append(box(gs(0.39, 0.04, 0.05), g(-0.2 + i * 0.4, 0.13 + layer * 0.31 + h, -0.4 + k * 0.4), 'label' if rnd.random() < 0.5 else 'cardboard', 0))
    o.append(box(gs(0.82, 0.96, 1.22), g(0, 0.13 + 0.47, 0), 'wrap', 0.02))
    save(P('crate_boxes'), o)


if __name__ == '__main__':
    only = set(os.environ.get('ONLY', '').split(',')) - {''}
    fns = [scaffold_bay, scaffold_base, scaffold_net, site_fence, site_banner, site_cabin, site_stair, site_toilet, skip_bin,
           store_container, rebar_bundle, pipe_stack, formwork_stack, cable_drum, light_tower,
           tower_base, tower_mast, tower_slew, tower_jib, tower_counterjib,
           dock_leveler, dock_seal_side, dock_seal_head, dock_bumper, dock_light, dock_signal, dock_bollard, wheel_chock,
           forklift, forklift_mast, forklift_forks, crate_rack, crate_boxes]
    for f in fns:
        if not only or f.__name__ in only:
            f()
