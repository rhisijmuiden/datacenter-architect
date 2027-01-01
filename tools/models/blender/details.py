"""Builds the close-up detail sets of the cooling, power and network equipment (own models, CC0 like the game).

    blender -b --factory-startup -P tools/models/blender/details.py -- game/assets/models/made
    (ONLY=crah,ups builds a few)

Every set is a separate model `<machine>_detail.glb` with only the small parts that are worth seeing from a few metres
away: screws, gaskets, printed labels, gauges, refrigerant lines, transceivers with pull tabs, cable tags. It shares
origin and size with the machine it belongs to (cooling.py, power.py, infra.py, backbone.py) and is drawn on top of it
by WorldView.Details only near the camera, so a hall full of machines costs the same as before.

Printed text is short technical marking only (CHWS, 400 V, L1), the same in every language.
"""
import os, sys, math, random
sys.path.insert(0, os.path.dirname(__file__))
import kit
from kit import *
from mathutils import Vector as V
import power                                         # noqa: F401  (adds its palette; OUT is the same last argument)
import cooling as C
import infra                                         # noqa: F401

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '_detail.glb')
Q = math.radians(90)
FRONT, SIDE, FLAT = (Q, 0, 0), (0, Q, 0), (0, 0, 0)     # cylinder axis along Y / X / Z


# ------------------------------------------------------------------ small parts (made facing -Y, turned with `turned`)
# Own stroke lettering (no font file): polylines on a grid 4 wide and 6 high, one string per stroke, two digits per point.
GLYPHS = {
    '0': '10 01 05 16 36 45 41 30 10', '1': '15 26 20|10 30', '2': '05 16 36 45 44 00 40', '3': '06 46 24 34 43 41 30 10 01',
    '4': '30 36 02 42', '5': '46 06 04 34 43 41 30 10 01', '6': '36 16 05 01 10 30 41 42 33 03', '7': '06 46 10',
    '8': '13 04 05 16 36 45 44 33 13 02 01 10 30 41 42 33', '9': '10 30 41 45 36 16 05 04 13 43', 'A': '00 26 40|12 32', 'B': '00 06 36 45 44 33 03|33 42 41 30 00',
    'C': '45 36 16 05 01 10 30 41', 'D': '00 06 26 44 42 20 00', 'E': '46 06 00 40|03 33', 'F': '46 06 00|03 33', 'G': '45 36 16 05 01 10 30 41 43 23',
    'H': '00 06|40 46|03 43', 'I': '20 26', 'K': '00 06|46 03 40', 'L': '06 00 40', 'M': '00 06 23 46 40', 'N': '00 06 40 46', 'O': '10 01 05 16 36 45 41 30 10',
    'P': '00 06 36 45 44 33 03', 'Q': '10 01 05 16 36 45 41 30 10|22 40', 'R': '00 06 36 45 44 33 03|23 40', 'S': '45 36 16 05 04 13 33 42 41 30 10 01', 'T': '06 46|26 20',
    'U': '06 01 10 30 41 46', 'V': '06 20 46', 'W': '06 10 24 30 46', 'X': '00 46|06 40', 'Y': '06 23 46|23 20', 'Z': '06 46 00 40',
    'a': '04 34 43 40 10 01 12 42', 'd': '46 40 10 01 03 14 44', 'e': '02 42 43 34 14 03 01 10 40', 'i': '20 24|26 26', 'k': '00 06|44 02|12 40', 'l': '26 20',
    'm': '00 04 14 23 20|23 34 43 40', 'n': '00 04 34 43 40', 'o': '10 01 03 14 34 43 41 30 10', 'x': '00 44|04 40', 'z': '04 44 00 40',
    '-': '13 33', '+': '03 43|21 25', '=': '02 42|04 44', '/': '00 46', '.': '20 20', '~': '03 14 32 43', '!': '26 22|20 20',
}


def text(s, loc, size, m='paint_dark', centre=True):
    """Printed lettering as flat strokes, facing -Y; size is the height of a capital times 1.4."""
    u = size / 1.4 / 6                                                   # one grid unit
    q = u * 0.8                                                           # letters are a little narrower than the grid
    w = u * 0.42                                                          # half the stroke width
    bm = bmesh.new()
    x = -(len(s) * 5.6 - 1.6) * q / 2 if centre else 0
    for ch in s:
        for stroke in GLYPHS[ch].split('|') if ch != ' ' else ():
            pts = [V((x + int(p[0]) * q, 0, (int(p[1]) - 3) * u)) for p in stroke.split()]
            for a, b in zip(pts, pts[1:]):
                d = (b - a).normalized() if (b - a).length > 1e-9 else V((1, 0, 0))
                n = V((-d.z, 0, d.x)) * w
                a, b = a - d * w, b + d * w
                bm.faces.new([bm.verts.new(loc + p) for p in (a - n, b - n, b + n, a + n)])
        x += 5.6 * q
    bm.normal_update()
    for f in bm.faces:
        if f.normal.y > 0:
            f.normal_flip()
    me = bpy.data.meshes.new('t'); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new('t', me); bpy.context.scene.collection.objects.link(ob)
    ob.data.materials.append(mat(m))
    return ob


def turned(parts, deg, at=V((0, 0, 0))):
    """Turns parts made facing -Y about the vertical axis and moves them: 90 = facing +X, -90 = -X, 180 = +Y."""
    bpy.context.view_layer.update()
    M = Matrix.Translation(at) @ Matrix.Rotation(math.radians(deg), 4, 'Z')
    for p in parts:
        p.matrix_world = M @ p.matrix_world
    return parts


def screw(o, loc, r=0.006, m='steel', rot=FRONT):
    o.append(cyl(r, 0.005, loc, m, 8, rot, 0))


def screws(o, x0, x1, z0, z1, y, nx=2, nz=2, r=0.006, m='steel'):
    """Screws round the edge of a panel facing -Y."""
    for i in range(nx):
        for k in range(nz):
            if 0 < i < nx - 1 and 0 < k < nz - 1:
                continue
            screw(o, V((x0 + (x1 - x0) * i / (nx - 1), y, z0 + (z1 - z0) * k / (nz - 1))), r, m)


def plate(o, loc, s, w, h, m='label', ink='paint_dark', size=None, rivets=True):
    """A small engraved plate with text."""
    o.append(box((w, 0.003, h), loc, m, 0))
    o.append(text(s, loc + V((0, -0.0025, 0)), size or h * 0.62, ink))
    if rivets and w > 0.08:
        for sx in (-1, 1):
            o.append(cyl(0.0025, 0.003, loc + V((sx * (w / 2 - 0.006), -0.002, 0)), 'steel', 6, FRONT, 0))


def tag(o, loc, m='label', s=None):
    """A tag on a wire loop, hanging from a valve, a handle or a cable."""
    o.append(tube_path([loc, loc + V((0.01, -0.004, -0.02)), loc + V((0, -0.005, -0.035)), loc + V((-0.01, -0.004, -0.02)), loc], 0.0012, 'steel', 4))
    c = loc + V((0, -0.006, -0.065))
    o.append(box((0.045, 0.002, 0.065), c, m, 0))
    o.append(cyl(0.004, 0.003, c + V((0, 0, 0.026)), 'steel', 8, FRONT, 0))
    if s:
        o.append(text(s, c + V((0, -0.002, -0.004)), 0.016))
    else:
        for k in range(4):
            o.append(box((0.034 - 0.006 * (k % 2), 0.001, 0.003), c + V((0, -0.0015, 0.01 - k * 0.011)), 'paint_dark', 0))


def sticker(o, loc, m='sign_green', r=0.02):
    """Round inspection sticker with a year pattern."""
    o.append(cyl(r, 0.002, loc, m, 18, FRONT, 0))
    o.append(cyl(r * 0.62, 0.002, loc + V((0, -0.001, 0)), 'label', 14, FRONT, 0))
    o.append(box((r * 0.7, 0.001, r * 0.16), loc + V((0, -0.0025, 0)), 'paint_dark', 0))


def triangle(o, loc, size=0.06):
    """Warning triangle: black rim, yellow face, a stroke."""
    for k, (r, m) in enumerate(((size * 0.62, 'paint_dark'), (size * 0.5, 'hazard'))):
        o.append(cyl(r, 0.002, loc + V((0, -0.0012 * k, 0)), m, 3, (Q, 0, math.radians(0)), 0))
    o.append(box((size * 0.08, 0.001, size * 0.34), loc + V((0, -0.003, size * 0.04)), 'paint_dark', 0))


def padlock(o, loc, m='red_paint'):
    o.append(box((0.03, 0.016, 0.026), loc, m, 0.004))
    o.append(tube_path([loc + V((-0.009, 0, 0.012)), loc + V((-0.009, 0, 0.03)), loc + V((0, 0, 0.038)), loc + V((0.009, 0, 0.03)), loc + V((0.009, 0, 0.012))], 0.0028, 'steel', 6))


def arrow(o, loc, length, m, down=True):
    """Airflow arrow: a flat bar with a head."""
    s = -1 if down else 1
    o.append(box((length * 0.16, 0.002, length * 0.6), loc + V((0, 0, -s * length * 0.15)), m, 0))
    h = cyl(length * 0.24, 0.002, loc + V((0, 0, s * length * 0.27)), m, 3, (Q, 0 if not down else math.pi, 0), 0)
    o.append(h)


def conduit(o, pts, r=0.011, m='galvanised', clips=()):
    """A conduit or hose with saddle clips."""
    o.append(tube_path(smooth(pts, 4), r, m, 8))
    for c in clips:
        o.append(box((r * 4.4, 0.006, 0.014), c, 'steel', 0.001))


def copper_line(o, pts, r, joints=()):
    """Refrigerant or water line through corner points, with round elbows and brazed sockets."""
    R, out = r * 1.5, [pts[0]]
    for a, b, c in zip(pts, pts[1:], pts[2:]):
        u, w = (a - b).normalized(), (c - b).normalized()
        centre = b + (u + w) * R
        for k in range(6):
            t = k / 5 * Q
            out.append(centre - w * R * math.cos(t) - u * R * math.sin(t))
    o.append(tube_path(out + [pts[-1]], r, 'copper', 12))
    for p, axis in joints:
        o.append(cyl(r * 1.22, 0.03, p, 'copper', 12, {'x': SIDE, 'y': FRONT, 'z': FLAT}[axis], 0))


def rope(o, hx, hy, z=0.008, step=0.3):
    """Leak-detection rope on the floor round a unit, in clips."""
    r = 0.0045
    c = 0.03
    pts = [V((-hx + c, -hy, z)), V((hx - c, -hy, z)), V((hx, -hy + c, z)), V((hx, hy - c, z)), V((hx - c, hy, z)),
           V((-hx + c, hy, z)), V((-hx, hy - c, z)), V((-hx, -hy + c, z)), V((-hx + c, -hy, z))]
    o.append(tube_path(pts, r, 'hazard', 6))
    for i in range(len(pts) - 1):
        a, b = pts[i], pts[i + 1]
        for k in range(int((b - a).length / step)):
            o.append(box((0.016, 0.016, 0.008), a.lerp(b, (k + 0.5) * step / (b - a).length), 'paint_white', 0))


def strap(o, loc, w=0.045, d=0.035, m='rubber'):
    """Hook-and-loop strap round a cable bundle."""
    o.append(box((w, d, 0.014), loc, m, 0.003))
    o.append(box((0.012, 0.004, 0.016), loc + V((w * 0.25, -d / 2 - 0.002, 0)), 'accent_cooling', 0))


# ------------------------------------------------------------------ cooling
def crah():
    reset(); o = []
    hx, hy, H = 0.475, 0.95, 2.0
    f = -0.956
    screws(o, -0.42, 0.42, 0.17, 1.9, f, 4, 7)
    # filter pressure gauge with its two tubes
    o += C.gauge(V((-0.28, f - 0.014, 0.76)))
    for dx, z1 in ((-0.02, 0.62), (0.02, 0.62)):
        o.append(tube_path(smooth([V((-0.28 + dx, f - 0.01, 0.725)), V((-0.28 + dx * 1.8, f - 0.03, 0.68)), V((-0.28 + dx * 2, f, z1))], 4), 0.003, 'accent_cooling', 6))
        o.append(cyl(0.008, 0.01, V((-0.28 + dx * 2, f, z1)), 'steel', 8, FRONT, 0))
    plate(o, V((-0.28, f, 0.84)), 'dP  0-500 Pa', 0.13, 0.024)
    plate(o, V((-0.22, f - 0.002, 1.13)), 'CRAH', 0.2, 0.06, 'accent_cooling')
    plate(o, V((0.28, f - 0.002, 1.09)), '400 V  3~', 0.11, 0.024, 'hazard')
    # supply conduit from the isolator, condensate line with its trap
    conduit(o, [V((0.33, f - 0.02, 0.95)), V((0.35, f - 0.022, 0.88)), V((0.35, f - 0.018, 0.6)), V((0.35, f - 0.018, 0.12))], 0.01, 'paint_dark',
            (V((0.35, f - 0.008, 0.75)), V((0.35, f - 0.008, 0.55)), V((0.35, f - 0.008, 0.25))))
    o.append(cyl(0.015, 0.02, V((0.33, f - 0.02, 0.945)), 'dark_steel', 6, bevel=0))
    o.append(tube_path(smooth([V((0.42, f + 0.01, 0.56)), V((0.42, f - 0.03, 0.55)), V((0.42, f - 0.03, 0.34)), V((0.405, f - 0.03, 0.29)), V((0.39, f - 0.03, 0.34)),
                               V((0.385, f - 0.03, 0.38)), V((0.395, f - 0.05, 0.35)), V((0.41, f - 0.05, 0.2)), V((0.41, f - 0.05, 0.02))], 4), 0.011, 'paint_white', 8))
    tag(o, V((0.36, f - 0.01, 1.245)))
    sticker(o, V((-0.38, f, 1.25)))
    for sx, deg in ((-1, -90), (1, 90)):
        p = []
        y = -0.484 + 0.475                                                  # local: the face plane at y = 0
        for yc in (-0.6, 0.0, 0.6):                                        # doors: gasket edge, flush pulls, screws on the hinges
            for dx in (-0.294, 0.294):
                p.append(box((0.005, 0.006, 1.3), V((yc + dx, 0.004, 1.28)), 'rubber', 0))
            p.append(box((0.5, 0.004, 0.005), V((yc, -0.001, 0.642)), 'rubber', 0))
            p.append(box((0.03, 0.006, 0.13), V((yc + 0.225 * sx, -0.003, 1.3)), 'paint_dark', 0.004))
            p.append(box((0.018, 0.01, 0.1), V((yc + 0.225 * sx, -0.007, 1.3)), 'steel', 0.003))
            arrow(p, V((yc - 0.1, -0.001, 1.72)), 0.13, 'accent_cooling')
            for z in (0.75, 1.82):
                for dz in (-0.022, 0.022):
                    screw(p, V((yc - 0.27 * sx, -0.002, z + dz)), 0.004)
        for yc in (-0.5, 0.0, 0.5):                                        # fan section: panel screws, rotor warning
            screws(p, yc - 0.265, yc + 0.265, 0.145, 0.575, -0.001, 3, 2)
        triangle(p, V((0.0, -0.012, 0.36)), 0.11)
        plate(p, V((0.0, -0.013, 0.26)), 'EC FAN  400 V', 0.16, 0.03)
        sticker(p, V((0.07, -0.004, 1.62)), 'sign_blue')
        plate(p, V((0.07, -0.004, 1.7)), 'FILTER  G4 / F7', 0.15, 0.03)
        o += turned(p, deg, V((sx * 0.4785, 0, 0)))
    # top: return-air sensor on a stalk with its lead
    o.append(cyl(0.006, 0.14, V((0.3, -0.3, H + 0.09)), 'steel', 8))
    o.append(cyl(0.013, 0.05, V((0.3, -0.3, H + 0.17)), 'paint_white', 10))
    o.append(tube_path(smooth([V((0.3, -0.3, H + 0.04)), V((0.34, -0.5, H + 0.035)), V((0.36, -0.85, H + 0.035)), V((0.36, -0.955, H + 0.0)), V((0.36, -0.962, 1.9))], 4), 0.004, 'cable_dark', 6))
    rope(o, hx + 0.03, hy + 0.035)
    save(P('crah'), o)


def chiller():
    reset(); o = []
    hx, hy, C0, C1, TOP = 1.45, 0.95, 0.18, 0.98, 2.16
    for sgn, deg in ((-1, 0), (1, 180)):
        p = []
        xs = ((-1.03, 0.76), (-0.3, 0.64)) + (((0.47, 0.8),) if sgn > 0 else ())
        for xc, w in xs:
            c = xc if sgn < 0 else -xc
            screws(p, c - w / 2 + 0.025, c + w / 2 - 0.025, C0 + 0.05, C1 - 0.05, -0.001, 4, 3, 0.008)
            for dx in (-0.06, 0.06):                                       # lift-off handles
                p.append(cyl(0.006, 0.025, V((c + dx, -0.012, C1 - 0.1)), 'dark_steel', 8, FRONT, 0))
            p.append(cyl(0.007, 0.13, V((c, -0.026, C1 - 0.1)), 'dark_steel', 8, SIDE, 0))
        c = xs[0][0] if sgn < 0 else -xs[0][0]
        triangle(p, V((c - 0.3, -0.002, C0 + 0.11)), 0.08)
        plate(p, V((c - 0.16, -0.002, C0 + 0.1)), 'R-1234ze', 0.15, 0.04)
        o += turned(p, deg, V((0, sgn * 0.949, 0)))
    f = -0.992
    ex = 0.47
    screws(o, ex - 0.38, ex + 0.38, C0 + 0.05, C1 - 0.06, f, 2, 4, 0.007)
    plate(o, V((ex + 0.2, f, 0.42)), '400 V  50 Hz', 0.15, 0.03, 'hazard')
    plate(o, V((ex - 0.18, f - 0.002, 0.9)), 'CHILLER', 0.26, 0.05, 'accent_cooling')
    sticker(o, V((ex + 0.32, f, 0.86)))
    padlock(o, V((ex + 0.2, f - 0.05, 0.63)))
    for dx in (-0.03, 0.03):                                               # door lock inserts in the cabinet split
        for z in (0.34, 0.8):
            o.append(cyl(0.01, 0.008, V((ex + dx, f - 0.003, z)), 'dark_steel', 10, FRONT, 0))
    # -X end: liquid and hot-gas lines between the compressor bay and the coil headers
    x = -hx - 0.035
    for y in (-0.55, 0.55):
        s = -1 if y < 0 else 1
        copper_line(o, [V((-hx + 0.02, y, 0.42)), V((x, y, 0.42)), V((x, y, 1.26)), V((-hx + 0.03, y, 1.26))], 0.017,
                    ((V((x, y, 0.5)), 'z'), (V((x, y, 1.18)), 'z')))
        o.append(cyl(0.036, 0.17, V((x, y, 0.72)), 'pipe_blue', 16, bevel=0.012))                       # filter drier
        o.append(box((0.002, 0.03, 0.06), V((x - 0.036, y, 0.72)), 'label', 0))
        o.append(cyl(0.022, 0.03, V((x, y, 0.92)), 'steel', 6, bevel=0))                               # sight glass
        o.append(cyl(0.014, 0.01, V((x - 0.021, y, 0.92)), 'glow_ok', 10, SIDE, 0))
        o.append(box((0.04, 0.05, 0.05), V((x, y, 1.05)), 'copper', 0.006))                            # expansion valve
        o.append(cyl(0.024, 0.02, V((x, y + s * 0.045, 1.05)), 'steel', 14, FRONT, 0.003))
        y2 = y + s * 0.17
        copper_line(o, [V((-hx + 0.03, y2, 0.5)), V((x - 0.002, y2, 0.5)), V((x - 0.002, y2, 1.9)), V((-hx + 0.03, y2, 1.9))], 0.024,
                    ((V((x - 0.002, y2, 0.6)), 'z'), (V((x - 0.002, y2, 1.8)), 'z')))
        for z in (0.8, 1.15, 1.6):                                                                      # clamps with rubber
            o.append(box((0.03, 0.075, 0.022), V((x + 0.006, y2, z)), 'galvanised', 0.002))
        o.append(cyl(0.012, 0.045, V((x - 0.035, y2, 1.4)), 'steel', 10, SIDE, 0))                      # pressure transducer
        o.append(tube_path(smooth([V((x - 0.055, y2, 1.4)), V((x - 0.06, y2 - s * 0.04, 1.3)), V((x - 0.03, y2 - s * 0.09, 1.1)), V((x + 0.01, y2 - s * 0.09, 0.9)), V((-hx, y2 - s * 0.09, 0.86))], 4), 0.004, 'cable_dark', 6))
    # fan deck: a cable from every terminal box to the trunk between the fans, deck screws
    for x in (-0.95, 0.0, 0.95):
        for y in (-0.47, 0.47):
            s = -1 if y < 0 else 1
            o.append(tube_path(smooth([V((x + 0.36, y - s * 0.02, TOP + 0.08)), V((x + 0.45, y - s * 0.1, TOP + 0.07)), V((x + 0.475, y - s * 0.3, TOP + 0.07)), V((x + 0.475, 0, TOP + 0.075))], 4), 0.007, 'cable_dark', 6))
            for a in range(8):
                t = (a + 0.5) * math.pi / 4
                screw(o, V((x + math.cos(t) * 0.475, y + math.sin(t) * 0.475, TOP + 0.062)), 0.007, rot=FLAT)
    o.append(box((2.7, 0.05, 0.022), V((0, 0, TOP + 0.072)), 'galvanised', 0.003))
    # lifting lugs, earth stud, flow switch lead and tags on the water valves
    for x in (-hx + 0.12, hx - 0.12):
        for y in (-hy - 0.005, hy + 0.005):
            o.append(torus(0.028, 0.008, V((x, y, 0.1)), 'hazard', FRONT, 14, 6))
    o.append(tube_path(smooth([V((1.35, 0, 0.66)), V((1.3, -0.1, 0.56)), V((1.1, -0.35, 0.5)), V((0.95, -0.6, 0.55))], 4), 0.006, 'cable_dark', 6))
    for y, s, m in ((-0.18, 'CHWS', 'pipe_blue'), (0.18, 'CHWR', 'pipe_red')):
        p = []
        plate(p, V((0, 0, 0)), s, 0.12, 0.04, m, 'paint_white')
        o += turned(p, 90, V((1.452, y, 0.965)))
        p = []
        tag(p, V((0, 0, 0)))
        o += turned(p, 90, V((1.47, y + 0.09, 0.62)))
    save(P('chiller'), o)


def dry_cooler():
    reset(); o = []
    hx, hy, L1, C1 = 0.95, 0.45, 0.72, 1.08
    # -X end: the return bends of the coil tubes stick out of the end plate
    x = -hx - 0.002
    o.append(box((0.004, 0.84, 0.31), V((x, 0, 0.895)), 'galvanised', 0))
    for i in range(14):
        for k in range(5):
            y, z = -0.39 + i * 0.06, 0.765 + k * 0.058 + (0.014 if i % 2 else 0)
            if abs(y) < 0.13 and 0.83 < z < 0.97:
                continue
            a, b = V((x, y - 0.014, z)), V((x, y + 0.014, z))
            out = V((-0.03, 0, 0))
            o.append(tube_path([a, a + out * 0.6, (a + b) / 2 + out, b + out * 0.6, b], 0.0065, 'copper', 6))
    p = []
    plate(p, V((0, 0, 0)), 'DRY COOLER', 0.22, 0.1, 'accent_cooling', size=0.03)
    o += turned(p, -90, V((-hx - 0.012, 0, 0.9)))
    # adiabatic spray bars along both coil faces, with their feed and solenoid valve
    for s in (-1, 1):
        y = s * (hy + 0.06)
        o.append(tube_path([V((-0.9, y, 0.79)), V((0.88, y, 0.79))], 0.009, 'steel', 8))
        for k in range(8):
            xx = -0.8 + k * 0.225
            o.append(cyl(0.008, 0.02, V((xx, y - s * 0.01, 0.8)), 'hazard', 8, FRONT, 0))
            if k % 3 == 0:
                o.append(box((0.016, 0.07, 0.006), V((xx + 0.08, y - s * 0.03, 0.782)), 'galvanised', 0))
        o.append(tube_path(smooth([V((-0.9, y, 0.79)), V((-0.93, y, 0.76)), V((-0.935, y * 0.9, 0.6)), V((-0.935, 0, 0.5))], 4), 0.009, 'steel', 8))
    o.append(tube_path([V((-0.935, 0, 0.52)), V((-0.935, 0, 0.0))], 0.011, 'copper', 8))
    o.append(box((0.04, 0.05, 0.04), V((-0.935, 0, 0.36)), 'copper', 0.005))
    o.append(box((0.035, 0.04, 0.05), V((-0.935, 0, 0.405)), 'paint_dark', 0.004))
    # fan leads, deck screws, drain cock on the header, leg bolts
    for x in (-0.47, 0.47):
        o.append(tube_path(smooth([V((x + 0.32, -0.34, C1 + 0.03)), V((x + 0.27, -0.37, C1 + 0.045)), V((x + 0.15, -0.37, C1 + 0.035))], 4), 0.007, 'cable_dark', 6))
        for a in range(8):
            t = a * math.pi / 4 + 0.39
            screw(o, V((x + math.cos(t) * 0.45, max(-0.43, min(0.43, math.sin(t) * 0.45)), C1 + 0.003)), 0.007, rot=FLAT)
    for x in (-hx + 0.08, 0, hx - 0.08):
        for s in (-1, 1):
            for z in (0.18, 0.62, 0.68):
                o.append(cyl(0.009, 0.012, V((x, s * (hy - 0.042), z)), 'steel', 6, FRONT, 0))
    for s, t, m in ((-1, 'S', 'pipe_blue'), (1, 'R', 'pipe_red')):
        o.append(cyl(0.01, 0.05, V((hx + 0.03, s * 0.18, 0.72)), 'copper', 8))
        o.append(box((0.045, 0.012, 0.008), V((hx + 0.045, s * 0.18, 0.7)), 'hazard', 0.002))
        p = []
        plate(p, V((0, 0, 0)), 'CHW' + t, 0.11, 0.04, m, 'paint_white')
        o += turned(p, 90, V((hx + 0.008, s * 0.32, 1.0)))
    p = []
    plate(p, V((0, 0, 0)), '400 V', 0.1, 0.03, 'hazard')
    o += turned(p, 0, V((-hx + 0.08, -hy - 0.037, 0.475)))
    save(P('dry_cooler'), o)


def cooling_tower():
    reset(); o = []
    h, BZ, DK = 0.975, 0.3, 2.35
    for deg, louvred in ((0, True), (180, True), (-90, False), (90, False)):
        p = []
        for k in range(14):                                                # flange bolts along the top rail and mid seam
            t = -h + 0.06 + k * (2 * h - 0.12) / 13
            p.append(cyl(0.01, 0.014, V((t, -0.005, DK - 0.05)), 'steel', 6, FRONT, 0))
            if louvred:
                p.append(cyl(0.009, 0.014, V((t * 0.97, -0.02, BZ + 0.93)), 'steel', 6, FRONT, 0))
            elif abs(t) > 0.42:
                p.append(cyl(0.008, 0.012, V((t, 0.012, 1.5)), 'steel', 6, FRONT, 0))
        if not louvred:
            p.append(box((2 * h - 0.1, 0.012, 0.05), V((0, 0.018, 1.5)), 'frp', 0.003))
        o += turned(p, deg, (V((0, -h, 0)) if deg == 0 else V((0, h, 0)) if deg == 180 else V((-h, 0, 0)) if deg < 0 else V((h, 0, 0))))
    plate(o, V((-0.35, -h - 0.016, DK - 0.27)), 'COOLING TOWER', 0.5, 0.09, 'accent_cooling', size=0.05)
    # -X: water level sight glass, door gasket, fall and water-treatment signs
    p = []
    p.append(tube_path([V((0.72, 0.02, 0.34)), V((0.72, -0.05, 0.34)), V((0.72, -0.05, 0.75)), V((0.72, 0.02, 0.75))], 0.008, 'steel', 8))
    p.append(cyl(0.014, 0.3, V((0.72, -0.05, 0.55)), 'glass', 10, bevel=0))
    p.append(cyl(0.011, 0.16, V((0.72, -0.05, 0.48)), 'pipe_blue', 8, bevel=0))
    for z in (0.39, 0.7):
        p.append(cyl(0.02, 0.025, V((0.72, -0.05, z)), 'steel', 6, bevel=0))
    for xx, w, zz, hh in ((-0.25, 0.66, 1.395, 0.012), (-0.25, 0.66, 0.405, 0.012), (-0.58, 0.012, 0.9, 0.99), (0.08, 0.012, 0.9, 0.99)):
        p.append(box((w, 0.012, hh), V((xx, 0.0, zz)), 'rubber', 0))
    triangle(p, V((-0.25, -0.025, 1.12)), 0.11)
    plate(p, V((-0.25, -0.024, 1.03)), 'H2O  NaClO', 0.18, 0.035, 'hazard')
    for z in (0.5, 1.3):
        p.append(cyl(0.016, 0.03, V((-0.53, -0.03, z)), 'dark_steel', 10, FRONT, 0.003))
    sticker(p, V((-0.25, -0.024, 0.75)), r=0.035)
    o += turned(p, -90, V((-h, 0, 0)))
    # sump: drain valve and strainer handle at the front
    o.append(tube_path([V((-0.74, -h - 0.15, 0.1)), V((-0.86, -h - 0.15, 0.1)), V((-0.9, -h - 0.15, 0.06)), V((-0.9, -h - 0.15, 0.0))], 0.024, 'galvanised', 10))
    o.append(cyl(0.036, 0.05, V((-0.8, -h - 0.15, 0.1)), 'copper', 8, SIDE, 0.003))
    o.append(box((0.13, 0.016, 0.01), V((-0.77, -h - 0.15, 0.15)), 'red_paint', 0.003))
    o.append(torus(0.035, 0.006, V((-0.45, -h - 0.15, 0.26)), 'steel', (Q, 0, 0), 14, 6))
    # deck: motor conduit over the stack to a local isolator at the back, vibration switch, hatch, work light
    o.append(tube_path(smooth([V((0.1, 0.1, DK + 0.72)), V((0.3, 0.45, DK + 0.83)), V((0.42, 0.68, DK + 0.84)), V((0.47, 0.78, DK + 0.6)), V((0.48, 0.9, DK + 0.12)), V((0.48, h + 0.015, DK + 0.03)), V((0.48, h + 0.02, DK - 0.3)), V((0.48, h + 0.02, 1.62))], 4), 0.013, 'galvanised', 8))
    p = []
    p.append(box((0.18, 0.09, 0.24), V((0, -0.045, 0)), 'paint_grey', 0.01))
    C.isolator(p, V((0, -0.09, 0.02)))
    plate(p, V((0, -0.092, -0.085)), '400 V', 0.1, 0.03, 'hazard')
    padlock(p, V((0.03, -0.13, -0.03)))
    o += turned(p, 180, V((0.48, h - 0.01, 1.5)))
    o.append(box((0.07, 0.05, 0.08), V((-0.62, 0.66, DK + 0.12)), 'hazard', 0.006))
    o.append(box((0.3, 0.26, 0.018), V((-0.78, -0.78, DK + 0.09)), 'galvanised', 0.003))
    o.append(tube_path([V((-0.84, -0.86, DK + 0.1)), V((-0.84, -0.86, DK + 0.13)), V((-0.72, -0.86, DK + 0.13)), V((-0.72, -0.86, DK + 0.1))], 0.006, 'steel', 6))
    c = V((h - 0.04, h - 0.04, DK + 1.1))
    o.append(cyl(0.016, 0.5, c + V((0, 0, 0.25)), 'galvanised', 8))
    o.append(box((0.2, 0.12, 0.05), c + V((-0.06, -0.06, 0.5)), 'paint_dark', 0.008, (math.radians(-20), math.radians(-20), math.radians(45))))
    o.append(box((0.17, 0.09, 0.006), c + V((-0.072, -0.072, 0.472)), 'lamp', 0, (math.radians(-20), math.radians(-20), math.radians(45))))
    for a in range(16):                                                    # fan stack bolts
        t = a * math.pi / 8
        o.append(cyl(0.011, 0.016, V((math.cos(t) * 0.85, math.sin(t) * 0.85, DK + 0.205)), 'steel', 6, bevel=0))
    # tags on the riser
    for y, s, m in ((0.18, 'CWR', 'pipe_red'), (-0.18, 'CWS', 'pipe_blue')):
        p = []
        plate(p, V((0, 0, 0)), s, 0.13, 0.05, m, 'paint_white')
        o += turned(p, 90, V((h + (0.14 if y > 0 else 0.02), y, 1.35 if y > 0 else 0.55)))
    save(P('cooling_tower'), o)


def cdu():
    reset(); o = []
    hx, hy, H = 0.45, 0.95, 2.0
    f = -0.956
    screws(o, -0.4, 0.4, 0.14, 1.9, f, 4, 7)
    plate(o, V((-0.22, f - 0.002, 1.12)), 'CDU', 0.18, 0.06, 'pipe_blue', 'paint_white')
    plate(o, V((0.27, f - 0.002, 1.09)), '400 V  3~', 0.11, 0.024, 'hazard')
    for k, (x, m) in enumerate(((-0.3, 'pipe_blue'), (-0.14, 'pipe_red'))):      # loop pressure gauges with tubes
        o += C.gauge(V((x, f - 0.014, 0.74)))
        o.append(box((0.05, 0.003, 0.012), V((x, f, 0.8)), m, 0))
        o.append(tube_path(smooth([V((x, f - 0.012, 0.675)), V((x + 0.01, f - 0.03, 0.62)), V((x, f, 0.57))], 4), 0.004, 'copper', 6))
    conduit(o, [V((0.33, f - 0.02, 0.95)), V((0.36, f - 0.022, 0.86)), V((0.36, f - 0.018, 0.5)), V((0.36, f - 0.018, 0.1))], 0.01, 'paint_grey',
            (V((0.36, f - 0.008, 0.72)), V((0.36, f - 0.008, 0.3))))
    sticker(o, V((-0.36, f, 1.25)))
    tag(o, V((0.3, f - 0.045, 0.96)))
    for sx, deg in ((-1, -90), (1, 90)):
        p = []
        for yc in (-0.47, 0.47):
            z0, z1 = 0.44, 0.8                                              # window frame, with the pump glimpsed behind it
            for (w, h, dx, dz) in ((0.54, 0.02, 0, 0.19), (0.54, 0.02, 0, -0.19), (0.02, 0.36, -0.26, 0), (0.02, 0.36, 0.26, 0)):
                p.append(box((w, 0.012, h), V((yc + dx, -0.006, 0.62 + dz)), 'paint_dark', 0.002))
            screws(p, yc - 0.26, yc + 0.26, z0 - 0.01, z1 + 0.01, -0.013, 4, 3, 0.005)
            p.append(cyl(0.09, 0.006, V((yc - 0.08, -0.004, 0.6)), 'pipe_blue', 24, FRONT, 0))
            p.append(cyl(0.035, 0.008, V((yc - 0.08, -0.005, 0.6)), 'steel', 12, FRONT, 0))
            p.append(tube_path([V((yc + 0.01, -0.003, 0.6)), V((yc + 0.14, -0.003, 0.6)), V((yc + 0.16, -0.003, 0.62)), V((yc + 0.16, -0.003, 0.78))], 0.018, 'steel', 8))
            for dx in (-0.452, 0.452):
                p.append(box((0.005, 0.006, 1.76), V((yc + dx, 0.004, 1.0)), 'rubber', 0))
            p.append(box((0.03, 0.006, 0.13), V((yc + 0.38 * sx, -0.003, 1.1)), 'paint_dark', 0.004))
            p.append(box((0.018, 0.01, 0.1), V((yc + 0.38 * sx, -0.007, 1.1)), 'steel', 0.003))
            plate(p, V((yc, -0.002, 0.87)), 'P1' if yc < 0 else 'P2', 0.07, 0.04, 'pipe_blue', 'paint_white')
        triangle(p, V((0.3, -0.002, 1.35)), 0.09)
        plate(p, V((0.3, -0.002, 1.27)), 'PG25', 0.1, 0.035, 'accent_cooling')
        o += turned(p, deg, V((sx * 0.4535, 0, 0)))
    # top stubs: air bleed valves, thermometer pockets, flow meter on the rack loop, pipe names
    for (x, y, s, m) in ((-0.18, 0.45, 'FWS', 'pipe_blue'), (-0.18, 0.7, 'FWR', 'pipe_red'), (0.18, -0.45, 'TCS', 'pipe_blue'), (0.18, -0.7, 'TCR', 'pipe_red')):
        out = 1 if x > 0 else -1
        o.append(cyl(0.008, 0.05, V((x - out * 0.075, y, H + 0.24)), 'copper', 8, SIDE, 0))
        o.append(cyl(0.016, 0.04, V((x - out * 0.1, y, H + 0.255)), 'steel', 10))
        o += C.gauge(V((x + out * 0.09, y, H + 0.27)), '+X' if out > 0 else '-X')
        p = []
        plate(p, V((0, 0, 0)), s, 0.1, 0.035, m, 'paint_white')
        o += turned(p, 0, V((x - out * 0.16, y - 0.06, H + 0.03)))
    o.append(box((0.08, 0.1, 0.1), V((0.27, -0.45, H + 0.08)), 'paint_light', 0.008))
    o.append(box((0.003, 0.07, 0.04), V((0.3115, -0.45, H + 0.1)), 'screen', 0))
    # back: fill and drain quick couplings with caps on chains
    for x, m in ((-0.2, 'pipe_blue'), (-0.05, 'pipe_red')):
        o.append(cyl(0.024, 0.05, V((x, 0.975, 0.4)), 'steel', 12, FRONT, 0.003))
        o.append(cyl(0.029, 0.018, V((x, 1.0, 0.4)), m, 12, FRONT, 0.003))
    rope(o, hx + 0.03, hy + 0.035)
    save(P('cdu'), o)


# ------------------------------------------------------------------ power
def transformer():
    reset(); o = []
    hx, hy, H = 0.98, 0.95, 2.3
    f = -0.95
    # enclosure: frame bolts, door hinges, trapped-key interlock, signs
    for x in (-hx + 0.025, hx - 0.025):
        for k in range(8):
            o.append(cyl(0.008, 0.008, V((x, -hy - 0.002, 0.2 + k * 0.28)), 'steel', 6, FRONT, 0))
    for x in (-hx + 0.06, hx - 0.06):
        for z in (0.4, 1.2, 2.0):
            o.append(cyl(0.012, 0.09, V((x, -hy - 0.01, z)), 'steel', 10))
    o.append(box((0.09, 0.05, 0.13), V((0.1, f - 0.022, 1.2)), 'paint_light', 0.006))
    o.append(cyl(0.02, 0.012, V((0.1, f - 0.052, 1.22)), 'steel', 14, FRONT, 0.002))
    o.append(box((0.006, 0.03, 0.03), V((0.1, f - 0.07, 1.22)), 'steel', 0.001))
    tag(o, V((0.1, f - 0.08, 1.21)), 'red_paint', 'K1')
    plate(o, V((0.45, f - 0.017, 1.68)), '10 kV / 400 V', 0.26, 0.06, 'accent_power')
    plate(o, V((-0.45, f - 0.017, 1.3)), '10 000 V', 0.24, 0.055, 'hazard')
    sticker(o, V((0.45, f - 0.016, 1.43)), r=0.03)
    for x in (-0.47, 0.0, 0.47):                                          # phase names on the coils, seen through the mesh
        i = round(x / 0.47) + 1
        plate(o, V((x, -0.236, 1.42)), 'L%d' % (i + 1), 0.1, 0.07, ('hazard', 'sign_green', 'term_red')[i], rivets=False)
        # ribbed support insulators under the HV links, on the lower clamp
        for z in (0.62,):
            o.append(cyl(0.014, 0.16, V((x + 0.1, -0.33, z)), 'term_red', 10, bevel=0))
            for k in range(5):
                o.append(cyl(0.028, 0.01, V((x + 0.1, -0.33, z - 0.06 + k * 0.03)), 'term_red', 14, bevel=0.002))
        # braided copper flexibles at the HV terminals
        for z in (1.6, 0.72):
            o.append(cyl(0.02, 0.012, V((x, -0.315, z)), 'steel', 6, FRONT, 0))
    # winding temperature lead down the post, light strip under the roof, earth braid and gland plate
    conduit(o, [V((0.78, -0.66, 1.64)), V((0.84, -0.68, 1.5)), V((0.88, -0.7, 1.0)), V((0.88, -0.7, 0.16))], 0.01, 'galvanised', (V((0.88, -0.69, 1.2)), V((0.88, -0.69, 0.6))))
    o.append(box((1.3, 0.05, 0.035), V((0, -0.84, H - 0.03)), 'paint_light', 0.004))
    o.append(box((1.24, 0.035, 0.008), V((0, -0.84, H - 0.05)), 'lamp', 0))
    o.append(tube_path(smooth([V((-0.9, -0.9, 0.2)), V((-0.82, -0.88, 0.13)), V((-0.7, -0.84, 0.16)), V((-0.62, -0.6, 0.22))], 4), 0.011, 'copper', 6))
    o.append(cyl(0.016, 0.014, V((-0.9, -0.905, 0.2)), 'steel', 6, FRONT, 0))
    for x in (-0.47, 0, 0.47):
        o.append(cyl(0.045, 0.03, V((x, -0.34, H + 0.06)), 'dark_steel', 8, bevel=0.003))
        o.append(cyl(0.027, 0.03, V((x, -0.34, H + 0.18)), 'label', 12, bevel=0))
    for x in (-0.85, 0.85):                                                # roof lifting eyes
        for y in (-0.8, 0.8):
            o.append(torus(0.03, 0.009, V((x, y, H + 0.08)), 'steel', FRONT, 14, 6))
    save(P('transformer'), o)


def switchgear():
    reset(); o = []
    n, w, h, base = 4, 0.48, 2.15, 0.1
    X0, f = -n * w / 2, -0.4145
    for i in range(n):
        x = X0 + w * (i + 0.5)
        for z0, z1 in ((1.6, 2.1), (0.6, 1.58), (0.06, 0.58)):
            screws(o, x - 0.205, x + 0.205, base + z0 + 0.025, base + z1 - 0.025, f, 2, 2, 0.0055)
            o.append(box((0.022, 0.004, 0.005), V((x + w / 2 - 0.05, f - 0.01, base + (z0 + z1) / 2)), 'steel', 0))        # slot of the lock
        plate(o, V((x, f - 0.006, base + 2.05)), '=MSB +A%d' % (i + 1), 0.16, 0.04)
        plate(o, V((x + 0.14, f - 0.004, base + 0.345)), '400 V', 0.075, 0.022, 'hazard', rivets=False)
        sticker(o, V((x - 0.18, f - 0.001, base + 1.98)))
        # infrared inspection windows for thermal checks of the cable terminations
        for dx in ((-0.09, 0.09) if i < 2 else ()):
            z = base + 0.7
            o.append(cyl(0.036, 0.01, V((x + dx, f - 0.004, z)), 'steel', 20, FRONT, 0.002))
            o.append(cyl(0.027, 0.004, V((x + dx, f - 0.011, z)), 'glass', 18, FRONT, 0))
            for k in range(4):
                a = k * math.pi / 2 + 0.78
                screw(o, V((x + dx + math.cos(a) * 0.031, f - 0.009, z + math.sin(a) * 0.031)), 0.003, 'dark_steel')
        if i == 0:
            for k in range(3):
                o.append(text('L%d' % (k + 1), V((x + 0.145, f - 0.004, base + 1.92 - k * 0.06)), 0.024))
            plate(o, V((x, f - 0.026, base + 1.25)), 'Q0  2500 A', 0.19, 0.034)
            padlock(o, V((x + 0.11, f - 0.06, base + 0.925)))
            o.append(text('I', V((x - 0.06, f - 0.029, base + 1.18)), 0.018))
            o.append(text('O', V((x + 0.06, f - 0.029, base + 1.18)), 0.018, 'paint_white'))
            for sx in (-1, 1):                                             # screws round the breaker fascia
                for sz in (-1, 1):
                    screw(o, V((x + sx * 0.16, f - 0.017, base + 1.1 + sz * 0.16)), 0.005)
        elif i == 1:
            for k, s in enumerate(('V', 'A', 'kW')):
                plate(o, V((x - 0.13 + k * 0.13, f - 0.004, base + 1.27)), s, 0.1, 0.024, rivets=False)
            for k in range(8):                                             # sockets of the test block with plugs
                o.append(cyl(0.005, 0.014, V((x - 0.056 + k * 0.016, f - 0.028, base + 0.85)), ('term_red', 'hazard', 'sign_blue', 'paint_dark')[k % 4], 8, FRONT, 0))
            plate(o, V((x, f - 0.004, base + 0.91)), 'TEST', 0.1, 0.024, rivets=False)
        else:
            for k in range(4):
                z = base + 0.72 + k * 0.22
                plate(o, V((x + 0.11, f - 0.004, z + 0.02)), 'Q%d.%d' % (i - 1, k + 1), 0.12, 0.034, rivets=False)
                o.append(text('I', V((x - 0.085, f - 0.012, z + 0.033)), 0.014, 'label'))
                o.append(text('O', V((x - 0.032, f - 0.012, z + 0.033)), 0.014, 'label'))
                for sx in (-1, 1):
                    for sz in (-1, 1):
                        screw(o, V((x - 0.06 + sx * 0.039, f - 0.006, z + sz * 0.039)), 0.0035)
            if i == 3:                                                     # one feeder locked out with a padlock and a tag
                z = base + 0.72 + 0.22
                padlock(o, V((x - 0.06, f - 0.055, z - 0.045)))
                tag(o, V((x - 0.035, f - 0.06, z - 0.035)), 'red_paint', 'LOTO')
        # cable numbers on the risers, screws on the canopy
        for k in range(3 if i >= 2 else 0):
            o.append(cyl(0.0165, 0.035, V((x - 0.1 + k * 0.1, 0.075, base + h + 0.24)), 'label', 10, bevel=0))
        for dx in (-0.2, 0.2):
            screw(o, V((x + dx, -0.027, base + h + 0.19)), 0.006)
    for k in range(4):
        o.append(cyl(0.027, 0.045, V((X0 + 0.12 + k * 0.08, -0.012 + 0.0, base + h + 0.37)), ('hazard', 'sign_green', 'term_red', 'sign_blue')[k], 12, bevel=0))
    # schedule pocket under the mimic of the metering section, earth braid at the foot
    for i in range(n):
        x = X0 + w * i + 0.02
        o.append(tube_path(smooth([V((x + 0.01, f, base + 0.1)), V((x + 0.02, f - 0.018, base + 0.07)), V((x + 0.035, f, base + 0.05))], 4), 0.004, 'copper', 6))
    save(P('switchgear'), o)


def ups():
    reset(); o = []
    n, w, h, base = 3, 0.62, 2.0, 0.08
    X0, f = -n * w / 2, -0.4435
    for i in range(n):
        x = X0 + w * (i + 0.5)
        plate(o, V((x, f - 0.002, base + h - 0.12)), ('BYPASS', 'UPS', 'MODULES')[i], 0.18, 0.045)
        for sx in (-1, 1):                                                 # floor anchors
            o.append(box((0.06, 0.05, 0.006), V((x + sx * 0.24, -0.445, 0.003)), 'galvanised', 0.001))
            o.append(box((0.06, 0.005, 0.05), V((x + sx * 0.24, -0.428, 0.028)), 'galvanised', 0.001))
            o.append(cyl(0.01, 0.012, V((x + sx * 0.24, -0.452, 0.012)), 'steel', 6, bevel=0))
        if i == 0:
            screws(o, x - 0.275, x + 0.275, base + 0.06, base + h - 0.06, f, 2, 6)
            for sx in (-1, 1):
                for sz in (-1, 1):
                    screw(o, V((x + sx * 0.135, f - 0.004, base + 1.2 + sz * 0.135)), 0.005)
            plate(o, V((x, f - 0.002, base + 1.02)), 'Q3  BYPASS', 0.2, 0.034, rivets=False)
            plate(o, V((x + 0.17, f - 0.002, base + 0.86)), '400 V', 0.08, 0.024, 'hazard', rivets=False)
            padlock(o, V((x + 0.05, f - 0.05, base + 1.13)), 'hazard')
            tag(o, V((x + w / 2 - 0.07, f - 0.05, base + 0.94)))
            sticker(o, V((x - 0.2, f, base + 1.45)), r=0.025)
            for k in range(3):
                o.append(text(('Q1', 'Q2', 'Q4')[k], V((x - 0.08 + k * 0.08, f - 0.002, base + 1.415)), 0.02, 'label'))
            continue
        if i == 1:                                                         # service port, buzzer and EPO text beside the screen
            o.append(box((0.07, 0.008, 0.03), V((x - 0.2, f - 0.002, base + 1.51)), 'paint_grey', 0.002))
            for k in range(2):
                o.append(box((0.018, 0.004, 0.014), V((x - 0.216 + k * 0.03, f - 0.007, base + 1.51)), 'perf', 0))
            for a in range(7):
                t = a * math.pi / 3
                r = 0 if a == 6 else 0.011
                o.append(cyl(0.0025, 0.003, V((x - 0.23 + math.cos(t) * r, f - 0.001, base + 1.85 + math.sin(t) * r)), 'perf', 6, FRONT, 0))
            plate(o, V((x + 0.2, f - 0.002, base + 1.565)), 'EPO', 0.08, 0.026, 'term_red', 'paint_white', rivets=False)
            screws(o, x - 0.27, x + 0.27, base + 1.37, base + h - 0.07, f, 2, 2)
        for k in range(9 if i == 1 else 10):                               # thumbscrews, number and air slots rim per module
            z = base + 0.12 + k * 0.125
            for sx in (-1, 1):
                c = V((x + sx * 0.255, -0.447, z))
                o.append(cyl(0.009, 0.014, c, 'steel', 10, FRONT, 0.002))
                o.append(box((0.012, 0.002, 0.002), c + V((0, -0.0075, 0)), 'paint_dark', 0))
            o.append(text('%d' % (k + 1), V((x + 0.19, -0.4428, z - 0.025)), 0.017))
            o.append(box((0.44, 0.003, 0.003), V((x - 0.02, -0.4405, z + 0.045)), 'accent_power', 0))
    # top: two rows of extract fans under finger guards, cable numbers on the risers
    for i in range(1, n):
        for dx in (-0.15, 0.15):
            c = V((X0 + w * (i + 0.5) + dx, -0.15, base + h + 0.045))
            o.append(cyl(0.115, 0.01, c, 'perf', 24, bevel=0))
            for r in (0.03, 0.06, 0.09, 0.115):
                o.append(torus(r, 0.003, c + V((0, 0, 0.012)), 'steel', major=24, minor=4))
            for k in range(2):
                o.append(box((0.23, 0.005, 0.005), c + V((0, 0, 0.01)), 'steel', 0, (0, 0, 0.78 + k * Q)))
    for k in range(6):
        o.append(cyl(0.0225, 0.04, V((X0 + 0.15 + k * 0.08, 0.13, base + h + 0.24)), ('hazard', 'sign_green', 'term_red')[k % 3], 10, bevel=0))
    save(P('ups'), o)


def battery():
    reset(); o = []
    W, D = 0.92, 0.8
    tiers = (0.06, 0.5, 0.94, 1.38)
    num = 0
    for t, z in enumerate(tiers):
        for row, y in enumerate((-0.18, 0.18)):
            for k in range(5):
                x = -0.34 + k * 0.17
                num += 1
                top = z + 0.045 + 0.215 + 0.006
                for c in range(5):                                          # cell vent caps along the lid
                    o.append(cyl(0.008, 0.007, V((x - 0.056 + c * 0.028, y + 0.05, top)), 'battery_case', 8, bevel=0))
                if row == 0:
                    zf = z + 0.045
                    o.append(text('%02d' % num, V((x - 0.041, y - 0.1375, zf + 0.054)), 0.019, 'paint_white'))
                    o.append(text('12 V', V((x - 0.028, y - 0.1345, zf + 0.126)), 0.018))
                    o.append(text('+  -', V((x + 0.033, y - 0.1345, zf + 0.126)), 0.018, 'term_red'))
                    for sx in (-1, 1):                                      # lug bolts through the terminal covers
                        o.append(cyl(0.007, 0.008, V((x + sx * 0.053, y - 0.078, zf + 0.249)), 'copper', 6, bevel=0))
                    for g in (-0.045, 0.0, 0.045):                          # moulded ribs on the case
                        o.append(box((0.004, 0.003, 0.04), V((x + g, y - 0.131, zf + 0.03)), 'battery_lid', 0))
        plate(o, V((-0.38, -D / 2 - 0.0015, z + 0.01)), 'T%d' % (t + 1), 0.07, 0.034, 'accent_power', rivets=False)
        for x in (-W / 2 + 0.025, W / 2 - 0.025):                           # shelf bolts
            for dz in (-0.006, 0.028):
                o.append(cyl(0.008, 0.01, V((x, -D / 2 - 0.002, z + dz)), 'steel', 6, FRONT, 0))
        for k in range(4):                                                 # ties on the sensor bus
            o.append(box((0.006, 0.01, 0.014), V((-0.3 + k * 0.2, -0.311, z + 0.29)), 'paint_dark', 0))
    # hydrogen and temperature sensors on the top frame, earth lead down a post
    o.append(box((0.08, 0.06, 0.05), V((-0.32, -0.3, 1.775)), 'paint_white', 0.006))
    o.append(cyl(0.018, 0.015, V((-0.32, -0.335, 1.775)), 'steel', 12, FRONT, 0.002))
    plate(o, V((-0.32, -0.3315, 1.758)), 'H2', 0.04, 0.014, rivets=False)
    o.append(tube_path(smooth([V((-0.28, -0.3, 1.775)), V((-0.24, -0.29, 1.77)), V((-0.2, -0.2, 1.8)), V((-0.19, -0.18, 1.86))], 4), 0.004, 'cable_dark', 6))
    o.append(tube_path(smooth([V((0.42, -0.405, 1.7)), V((0.428, -0.41, 1.3)), V((0.428, -0.41, 0.3)), V((0.42, -0.405, 0.06))], 4), 0.005, 'sign_green', 6))
    plate(o, V((0.12, -0.2245, 1.86)), 'DC 480 V', 0.11, 0.032, 'hazard', rivets=False)
    screws(o, -0.185, 0.185, 1.785, 2.055, -0.222, 2, 2, 0.006)
    padlock(o, V((-0.06, -0.265, 1.89)))
    save(P('battery'), o)


def battery_li():
    reset(); o = []
    W, H, f = 0.9, 2.0, -0.4265
    for k in range(12):
        z = 0.2 + k * 0.13
        for sx in (-1, 1):
            o.append(cyl(0.008, 0.012, V((sx * 0.365, f - 0.004, z + 0.04)), 'steel', 10, FRONT, 0.002))
            o.append(cyl(0.008, 0.012, V((sx * 0.365, f - 0.004, z - 0.04)), 'steel', 10, FRONT, 0.002))
        o.append(text('M%02d' % (k + 1), V((-0.2, f - 0.0025, z - 0.025)), 0.018))
        for s in range(9):                                                 # cooling slots and the vent seam
            o.append(box((0.006, 0.003, 0.06), V((-0.09 + s * 0.016, f, z)), 'perf', 0))
        o.append(text('+', V((0.1, f - 0.001, z + 0.03)), 0.022, 'term_red'))
        o.append(text('-', V((0.24, f - 0.001, z + 0.03)), 0.022))
        o.append(box((0.03, 0.006, 0.014), V((-0.3, f - 0.004, z - 0.03)), 'sign_blue', 0.001))          # data plug
    plate(o, V((0.0, f - 0.002, 1.8)), 'Li-ion  480 V', 0.17, 0.034, 'hazard', rivets=False)
    screws(o, -0.365, 0.365, 1.79, 1.97, f, 2, 2)
    o.append(box((0.075, 0.02, 0.075), V((0.3, f - 0.008, 1.9)), 'hazard', 0.005))                        # stop button
    o.append(cyl(0.024, 0.024, V((0.3, f - 0.028, 1.9)), 'term_red', 16, FRONT, 0.006))
    # gas detector and the vent pipe with its flap along the right post
    o.append(tube_path(smooth([V((0.425, -0.418, 0.14)), V((0.425, -0.418, 1.0)), V((0.425, -0.418, 1.95)), V((0.425, -0.38, 2.06)), V((0.425, -0.2, 2.11)), V((0.3, 0.1, 2.12))], 4), 0.014, 'galvanised', 8))
    for z in (0.3, 0.9, 1.5):
        o.append(box((0.046, 0.01, 0.016), V((0.425, -0.408, z)), 'steel', 0.001))
    o.append(box((0.09, 0.07, 0.05), V((-0.25, -0.3, 2.105)), 'paint_white', 0.006))
    o.append(cyl(0.02, 0.015, V((-0.25, -0.34, 2.105)), 'steel', 12, FRONT, 0.002))
    sticker(o, V((-0.37, f, 1.84)), r=0.02)
    for sx in (-1, 1):
        o.append(torus(0.026, 0.008, V((sx * 0.36, 0.25, 2.1)), 'steel', FRONT, 14, 6))
    save(P('battery_li'), o)


def pdu():
    reset(); o = []
    W, D, H = 0.9, 0.85, 1.9
    f = -0.4415
    # window frame with screws, circuit number strips under the breaker rows
    for (w, h, dx, dz) in ((0.6, 0.02, 0, 0.37), (0.6, 0.02, 0, -0.37), (0.02, 0.74, -0.29, 0), (0.02, 0.74, 0.29, 0)):
        o.append(box((w, 0.014, h), V((-0.04 + dx, f - 0.006, 1.08 + dz)), 'paint_grey', 0.003))
    screws(o, -0.33, 0.25, 0.71, 1.45, f - 0.0145, 5, 6, 0.0045, 'dark_steel')
    for r in range(4):
        z = 0.8 + r * 0.17 - 0.062
        o.append(box((0.504, 0.003, 0.018), V((-0.056, f - 0.007, z)), 'label', 0))
        for k in range(14):
            o.append(text('%d' % (r * 14 + k + 1), V((-0.29 + k * 0.036, f - 0.0095, z)), 0.013))
    # meter: phase names, fascia screws; section names and rating
    for k in range(3):
        o.append(text('L%d' % (k + 1), V((-0.18 + 0.004, f - 0.0175 + 0.0, 1.66 - k * 0.025)), 0.013, 'label'))
    screws(o, -0.182, 0.102, 1.55, 1.69, f - 0.006, 2, 2, 0.004)
    plate(o, V((-0.04, f - 0.002, 1.755)), 'PDU', 0.24, 0.055, 'accent_power')
    plate(o, V((0.322, f - 0.003, 1.315)), '400 V', 0.09, 0.03, 'hazard', rivets=False)
    for k, s in enumerate(('A', 'B', '!')):
        o.append(text(s, V((0.2 + k * 0.05, f - 0.0005, 1.58)), 0.013))
    screws(o, -0.395, 0.395, 0.16, 1.79, f + 0.0, 2, 6)
    padlock(o, V((0.36, f - 0.045, 0.975)))
    tag(o, V((0.36, f - 0.05, 0.965)))
    sticker(o, V((0.3, f, 0.9)), r=0.028)
    sticker(o, V((0.3, f, 0.82)), 'sign_blue', 0.022)
    # infrared window on the lower door, earth stud with braid, feet
    o.append(cyl(0.04, 0.01, V((0.25, f - 0.004, 0.5)), 'steel', 20, FRONT, 0.002))
    o.append(cyl(0.03, 0.004, V((0.25, f - 0.011, 0.5)), 'glass', 18, FRONT, 0))
    o.append(text('IR', V((0.25, f - 0.001, 0.438)), 0.02))
    o.append(tube_path(smooth([V((-0.41, f + 0.005, 0.24)), V((-0.43, f - 0.02, 0.19)), V((-0.42, f + 0.01, 0.07))], 4), 0.005, 'copper', 6))
    # left side: vents like the right side, lift-off screws on both
    o += louvres(0.4, 0.35, V((-W / 2 - 0.003, 0.1, 1.4)), '-X', 7)
    for sx, deg in ((-1, -90), (1, 90)):
        p = []
        screws(p, -0.37, 0.37, 0.18, 1.82, 0, 3, 5)
        p.append(box((0.76, 0.003, 0.004), V((0, 0.0005, 0.98)), 'rubber', 0))
        o += turned(p, deg, V((sx * (W / 2 + 0.002), 0, 0)))
    for k in (-1, 0, 1):                                                   # feeder numbers on the risers, gland nuts
        o.append(cyl(0.041, 0.016, V((k * 0.22, 0.15, H + 0.075)), 'steel', 6, bevel=0))
        o.append(cyl(0.0225, 0.045, V((k * 0.22, 0.207, H + 0.36)), ('hazard', 'sign_green', 'term_red')[k + 1], 10, bevel=0))
    save(P('pdu'), o)


# ------------------------------------------------------------------ network
TABS = ('accent_cooling', 'hazard', 'adapter_apc', 'fiber', 'adapter_sm')


def transceiver(o, loc, m, w=0.022):
    """The end of a QSFP transceiver in its cage, with the coloured pull tab under the cord."""
    o.append(box((w, 0.014, 0.016), loc + V((0, -0.007, 0)), 'steel', 0.0015))
    a = loc + V((-w * 0.36, -0.012, -0.007)); b = loc + V((w * 0.36, -0.012, -0.007))
    d = V((0, -0.034, -0.008))
    o.append(tube_path([a, a + d, b + d, b], 0.0022, m, 5))
    o.append(box((w * 0.9, 0.012, 0.003), loc + V((0, -0.05, -0.016)), m, 0))


def rack_front(o, y, h=2.1):
    """Parts every open network frame gets: unit numbers on both rails, cage screws, earth lead, ESD point, straps, asset tag."""
    for sx in (-1, 1):
        x = sx * 0.366
        o.append(box((0.016, 0.002, h - 0.32), V((x, y - 0.0005, h / 2 - 0.02)), 'label', 0))
        for u in range(1, 41):
            z = 0.18 + (u - 1) * 0.04445
            if z > h - 0.2:
                break
            o.append(box((0.01 if u % 5 == 0 else 0.006, 0.001, 0.0016), V((x, y - 0.002, z)), 'paint_dark', 0))
            if u % 5 == 0:
                o.append(text('%d' % u, V((x, y - 0.0025, z + 0.014)), 0.012))
    for sx in (-1, 1):                                                     # straps round the cord bundles in the managers
        for k in range(5):
            strap(o, V((sx * 0.39, y - 0.065, 0.42 + k * 0.3)))
    o.append(tube_path(smooth([V((0.435, y + 0.02, 0.3)), V((0.45, y - 0.01, 0.2)), V((0.44, y, 0.08))], 4), 0.005, 'sign_green', 6))
    o.append(cyl(0.012, 0.01, V((-0.435, y - 0.008, 1.1)), 'copper', 10, FRONT, 0.002))                   # ESD point
    o.append(tube_path(smooth([V((-0.435, y - 0.014, 1.1)), V((-0.45, y - 0.05, 1.02)), V((-0.44, y - 0.045, 0.92)), V((-0.43, y - 0.05, 1.0))], 4), 0.003, 'sign_blue', 5))
    o.append(box((0.07, 0.002, 0.034), V((0.24, y - 0.002, h - 0.08)), 'label', 0))                       # asset tag with bar code
    for k in range(13):
        o.append(box((0.0015 + 0.0015 * (k * 7 % 3), 0.001, 0.018), V((0.212 + k * 0.0045, y - 0.0035, h - 0.076)), 'paint_dark', 0))


def grille(o, c, r):
    """Round finger guard in front of a fan."""
    o.append(cyl(r, 0.003, c, 'perf', 20, FRONT, 0))
    for k in (0.4, 0.7, 1.0):
        o.append(torus(r * k, 0.0018, c + V((0, -0.004, 0)), 'steel', FRONT, 20, 4))
    for k in range(2):
        o.append(box((r * 2, 0.002, 0.003), c + V((0, -0.004, 0)), 'steel', 0, (0, 0.78 + k * Q, 0)))


def core_router():
    reset(); o = []
    rack_front(o, -0.492)
    for i in range(9):
        x = -0.32 + i * 0.08
        for z, s in ((1.492, 1), (0.512, -1)):                            # ejector levers with their screws
            o.append(box((0.05, 0.012, 0.01), V((x, -0.512, z)), 'paint_light', 0.002, (0, math.radians(7 * s), 0)))
            o.append(box((0.012, 0.016, 0.012), V((x + 0.022, -0.514, z)), 'accent_cooling' if i not in (4, 5) else 'red_paint', 0.002))
            o.append(cyl(0.006, 0.012, V((x - 0.026, -0.512, z - s * 0.014)), 'steel', 10, FRONT, 0.001))
        o.append(text('%d' % (i + 1), V((x + 0.022, -0.5065, 1.47)), 0.016, 'label'))
        for k in range(10):
            z = 0.58 + k * 0.085
            if (i * 7 + k * 3) % 5 < 3:
                transceiver(o, V((x, -0.512, z)), TABS[(i + k // 4) % len(TABS)])
            else:
                o.append(box((0.021, 0.004, 0.015), V((x, -0.514, z)), 'rubber', 0.002))                 # dust plug
            o.append(text('%d' % (k + 1), V((x + 0.021, -0.5065, z + 0.014)), 0.009, 'label'))
    for k in range(5):
        grille(o, V((-0.26 + k * 0.13, -0.515, 1.66)), 0.044)
    for sx in (-1, 1):
        o.append(tube_path([V((sx * 0.33, -0.506, 1.62)), V((sx * 0.33, -0.535, 1.625)), V((sx * 0.33, -0.535, 1.695)), V((sx * 0.33, -0.506, 1.7))], 0.005, 'steel', 6))
    for k in range(4):                                                     # power supplies: grip, latch, vents
        x = -0.25 + k * 0.17
        o.append(tube_path([V((x - 0.02, -0.513, 0.4)), V((x - 0.02, -0.535, 0.4)), V((x + 0.03, -0.535, 0.4)), V((x + 0.03, -0.513, 0.4))], 0.004, 'dark_steel', 6))
        o.append(box((0.012, 0.01, 0.03), V((x - 0.06, -0.516, 0.4)), 'accent_power', 0.002))
        for s in range(5):
            o.append(box((0.004, 0.002, 0.03), V((x - 0.045 + s * 0.007, -0.514, 0.4)), 'perf', 0))
        o.append(text('PS%d' % k, V((x + 0.055, -0.5135, 0.385)), 0.011, 'label'))
    plate(o, V((0, -0.5095, 1.78)), 'CORE', 0.13, 0.034, 'glow_fiber')
    # console and management leads from the two supervisor cards
    for i, m in ((4, 'accent_cooling'), (5, 'sign_blue')):
        x = -0.32 + i * 0.08
        o.append(box((0.014, 0.02, 0.012), V((x + 0.02, -0.515, 1.43)), 'paint_white', 0.002))
        o.append(tube_path(smooth([V((x + 0.02, -0.525, 1.43)), V((x + 0.05, -0.56, 1.41)), V((0.25, -0.56, 1.545)), V((0.37, -0.555, 1.53)), V((0.39, -0.55, 1.35))], 4), 0.003, m, 6))
    save(P('core_router'), o)


def spine():
    reset(); o = []
    rack_front(o, -0.492)
    for u in range(4):
        z = 0.7 + u * 0.32
        for sx in (-1, 1):                                                 # mounting ears with screws and a pull handle
            for dz in (-0.075, 0.075):
                o.append(cyl(0.007, 0.006, V((sx * 0.345, -0.497, z + dz)), 'steel', 8, FRONT, 0))
            o.append(tube_path([V((sx * 0.345, -0.495, z - 0.045)), V((sx * 0.345, -0.522, z - 0.04)), V((sx * 0.345, -0.522, z + 0.04)), V((sx * 0.345, -0.495, z + 0.045))], 0.004, 'steel', 6))
        o.append(text('SW%d' % (u + 1), V((-0.3, -0.5, z - 0.07)), 0.017))
        plate(o, V((0.24, -0.4965, z + 0.078)), '48 x 100G', 0.1, 0.02, 'paint_dark', 'label', rivets=False)
        for k in range(24):
            px = -0.27 + (k % 12) * 0.05; pz = z - 0.035 + (k // 12) * 0.07
            if (k * 7 + u) % 3:
                transceiver(o, V((px, -0.502, pz)), TABS[(u + k // 6) % len(TABS)], 0.024)
            else:
                o.append(box((0.025, 0.004, 0.016), V((px, -0.504, pz)), 'rubber', 0.002))
            o.append(text('%d' % (k + 1), V((px + 0.012, -0.4955, pz + 0.018)), 0.009))
        for k in range(20):                                                # air slots between the port rows
            o.append(box((0.018, 0.002, 0.004), V((-0.26 + k * 0.028, -0.4955, z + 0.088)), 'perf', 0))
        # brush panel in the gap under each switch
        zb = z + 0.16
        o.append(box((0.72, 0.012, 0.044), V((0, -0.484, zb)), 'paint_dark', 0.003))
        o.append(box((0.58, 0.016, 0.022), V((0, -0.486, zb)), 'rubber', 0.002))
        for sx in (-1, 1):
            o.append(cyl(0.006, 0.006, V((sx * 0.345, -0.492, zb)), 'steel', 8, FRONT, 0))
    for k in range(4):                                                     # blanking panels at the bottom
        z = 0.25 + k * 0.0445 * 2
        o.append(box((0.72, 0.01, 0.084), V((0, -0.484, z)), 'paint_dark', 0.003))
        for s in range(18):
            o.append(box((0.022, 0.002, 0.005), V((-0.27 + s * 0.032, -0.4895, z)), 'perf', 0))
        for sx in (-1, 1):
            o.append(cyl(0.006, 0.006, V((sx * 0.345, -0.49, z)), 'steel', 8, FRONT, 0))
    save(P('spine'), o)


def odf():
    reset(); o = []
    rack_front(o, -0.267)
    for u in range(10):
        z = 0.42 + u * 0.15
        o.append(text('%02d' % (u + 1), V((-0.338, -0.2705, z + 0.002)), 0.02))
        for sx in (-1, 1):                                                 # drawer latches and screws
            o.append(cyl(0.007, 0.014, V((sx * 0.348, -0.277, z - 0.012)), 'paint_dark', 10, FRONT, 0.002))
        for k in range(12):
            x = -0.3 + k * 0.055
            o.append(text('%d' % (k + 1), V((x, -0.2745, z + 0.03)), 0.009))
            o.append(box((0.036, 0.003, 0.021), V((x, -0.2695, z - 0.004)), 'paint_dark', 0))              # adapter clip frame
        # drawer seam, and the splice tray edges under each drawer
        o.append(box((0.68, 0.004, 0.003), V((0, -0.2695, z - 0.0205)), 'rubber', 0))
        if u not in (3, 7) and u < 9:
            o.append(box((0.7, 0.008, 0.05), V((0, -0.2585, z + 0.075)), 'paint_dark', 0.003))            # blank with vents
            for s in range(18):
                o.append(box((0.022, 0.002, 0.005), V((-0.27 + s * 0.032, -0.2635, z + 0.075)), 'perf', 0))
    plate(o, V((-0.12, -0.2655, 1.9)), 'ODF', 0.16, 0.045, 'glow_fiber')
    triangle(o, V((0.05, -0.264, 1.9)), 0.05)
    plate(o, V((0.13, -0.2655, 1.9)), 'LASER 1M', 0.09, 0.024, 'hazard', rivets=False)
    save(P('odf'), o)


def dwdm():
    reset(); o = []
    rack_front(o, -0.492)
    for i in range(8):
        x = -0.3 + i * 0.086
        for z, s in ((1.692, 1), (1.148, -1)):
            o.append(box((0.055, 0.012, 0.01), V((x, -0.51, z)), 'paint_light', 0.002, (0, math.radians(6 * s), 0)))
            o.append(box((0.012, 0.016, 0.012), V((x + 0.024, -0.512, z)), 'fiber_om4v', 0.002))
        o.append(text('400G', V((x, -0.5055, 1.55)), 0.016, 'label'))
        for s in range(6):
            o.append(box((0.045, 0.002, 0.004), V((x, -0.505, 1.585 + s * 0.011)), 'perf', 0))
        for k in range(3):
            z = 1.24 + k * 0.12
            if (i + k) % 3 != 1:
                transceiver(o, V((x, -0.511, z)), 'fiber_om4v' if k == 2 else 'accent_cooling', 0.025)
            else:
                o.append(box((0.025, 0.004, 0.018), V((x, -0.513, z)), 'rubber', 0.002))
    for s in range(2):
        z = 1.0 - s * 0.13
        for k in range(20):
            if k % 2 == 0:
                o.append(text('%d' % (21 + k), V((-0.14 + k * 0.022, -0.496, z + 0.016)), 0.01))
        o.append(text('MUX' if s == 0 else 'DEMUX', V((-0.26, -0.5005, z + 0.025)), 0.02))
        for sx in (-1, 1):
            o.append(cyl(0.007, 0.008, V((sx * 0.345, -0.498, z)), 'steel', 8, FRONT, 0))
        ze = 0.66 - s * 0.12                                               # amplifiers: readings, test port, grips
        o.append(text('EDFA', V((-0.3, -0.4965, ze + 0.028)), 0.016))
        o.append(text('+17.0 dBm' if s == 0 else '+ 3.0 dBm', V((0.18, -0.5045, ze)), 0.024, 'glow_wave'))
        for k in range(3):
            o.append(box((0.014, 0.012, 0.014), V((-0.06 + k * 0.03, -0.498, ze)), 'adapter_apc', 0))
        for sx in (-1, 1):
            o.append(tube_path([V((sx * 0.345, -0.495, ze - 0.025)), V((sx * 0.345, -0.52, ze - 0.02)), V((sx * 0.345, -0.52, ze + 0.02)), V((sx * 0.345, -0.495, ze + 0.025))], 0.004, 'steel', 6))
        zp = 0.3 + s * 0.08
        for k in range(3):                                                 # rectifiers
            o.append(tube_path([V((-0.14 + k * 0.18, -0.495, zp)), V((-0.14 + k * 0.18, -0.515, zp)), V((-0.08 + k * 0.18, -0.515, zp)), V((-0.08 + k * 0.18, -0.495, zp))], 0.0035, 'steel', 6))
            o.append(text('-48 V', V((-0.03 + k * 0.18, -0.496, zp)), 0.014, 'label'))
    triangle(o, V((0.13, -0.4985, 1.76)), 0.045)
    plate(o, V((0, -0.497, 1.76)), 'DWDM', 0.13, 0.034, 'fiber_om4v', 'paint_white')
    save(P('dwdm'), o)


if __name__ == '__main__':
    import backbone                                  # noqa: F401  (adds led_wave / glow_wave to the palette)
    only = set(os.environ.get('ONLY', '').split(',')) - {''}
    for f in (crah, chiller, dry_cooler, cooling_tower, cdu, transformer, switchgear, ups, battery, battery_li, pdu,
              core_router, spine, odf, dwdm):
        if not only or f.__name__ in only:
            f()
