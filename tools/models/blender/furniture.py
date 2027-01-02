"""Builds the office furniture and the small indoor equipment as .glb files (own models, CC0 like the game).

    python3 tools/models/blender/furniture.py game/assets/models/made      (ONLY=desk,sofa builds a few)

Replaces the Kenney furniture and the last objects made of plain boxes: desks with what stands on them, three kinds of
chair (task, meeting, canteen), meeting and canteen table, bookcase, sofa, three plants, the pantry units, vending
machine, security terminal, crash cart, dome camera, glass lodge and lab bench. Like office.py every model stands on the
origin in the middle of its footprint (1 cell = 1 m) and faces -Y in Blender, which is +Z, the front, in Godot.

Heights that people touch are fixed, the animation clips (people_anims.py) count on them: seat 0.47, desk top 0.76,
keys of the laptop 0.775 with their middle 0.2 in front of the desk's middle line, table top 0.74.

Small things only worth seeing from a few metres go in `<name>_detail.glb` (WorldView.Details draws them near the
camera only), so an office floor full of furniture stays cheap. Wood, fabric and leather are drawn by a shader in the
game (World/FurnitureLook.cs, by material name: wood_*, cloth_*, leather_*), so they need no texture and no UVs here.
"""
import os, sys, math, random
sys.path.insert(0, os.path.dirname(__file__))
import kit
from kit import *
from mathutils import Vector as V, Matrix

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')
R = math.radians
Q = R(90)
FRONT, SIDE, FLAT = (Q, 0, 0), (0, Q, 0), (0, 0, 0)     # cylinder axis along Y / X / Z
SEAT, DESK, TABLE = 0.47, 0.76, 0.74

kit.PALETTE.update({
    'wood_light': ((0.66, 0.47, 0.29, 1), 0.0, 0.5),
    'wood_leg': ((0.66, 0.47, 0.29, 1), 0.0, 0.5),            # as wood_light with the grain upright, for legs
    'wood_walnut': ((0.15, 0.078, 0.042, 1), 0.0, 0.42),
    'wood_white': ((0.84, 0.83, 0.8, 1), 0.0, 0.45),
    'cloth_grey': ((0.27, 0.29, 0.32, 1), 0.0, 0.95),
    'cloth_teal': ((0.16, 0.36, 0.38, 1), 0.0, 0.95),
    'cloth_sand': ((0.62, 0.55, 0.45, 1), 0.0, 0.95),
    'cloth_rust': ((0.62, 0.27, 0.13, 1), 0.0, 0.95),
    'leather_dark': ((0.085, 0.07, 0.06, 1), 0.0, 0.5),
    'shell_white': ((0.86, 0.86, 0.83, 1), 0.0, 0.4),
    'fu_white': ((0.86, 0.87, 0.87, 1), 0.0, 0.42),
    'fu_grey': ((0.5, 0.52, 0.55, 1), 0.0, 0.5),
    'fu_dark': ((0.1, 0.105, 0.115, 1), 0.0, 0.5),
    'fu_black': ((0.035, 0.036, 0.04, 1), 0.0, 0.4),
    'fu_alu': ((0.66, 0.68, 0.7, 1), 0.85, 0.3),
    'fu_chrome': ((0.8, 0.81, 0.82, 1), 0.95, 0.12),
    'fu_brass': ((0.72, 0.53, 0.25, 1), 0.9, 0.3),
    'fu_red': ((0.66, 0.1, 0.08, 1), 0.0, 0.35),
    'fu_blue': ((0.1, 0.27, 0.55, 1), 0.0, 0.45),
    'fu_green': ((0.16, 0.42, 0.22, 1), 0.0, 0.45),
    'fu_yellow': ((0.9, 0.66, 0.12, 1), 0.0, 0.45),
    'fu_orange': ((0.88, 0.38, 0.1, 1), 0.0, 0.45),
    'fu_paper': ((0.94, 0.93, 0.9, 1), 0.0, 0.85),
    'fu_stone': ((0.3, 0.31, 0.32, 1), 0.0, 0.3),
    'fu_glass': ((0.05, 0.065, 0.08, 1), 0.1, 0.06),
    'pot_ceramic': ((0.85, 0.83, 0.79, 1), 0.0, 0.35),
    'pot_clay': ((0.58, 0.3, 0.19, 1), 0.0, 0.8),
    'pot_dark': ((0.16, 0.17, 0.18, 1), 0.0, 0.55),
    'soil': ((0.09, 0.06, 0.04, 1), 0.0, 1.0),
    'plant_leaf': ((0.13, 0.33, 0.1, 1), 0.0, 0.45),
    'plant_leaf2': ((0.28, 0.48, 0.16, 1), 0.0, 0.45),
    'plant_stem': ((0.3, 0.22, 0.13, 1), 0.0, 0.85),
    'glow_shelf': ((1.0, 0.96, 0.88, 1), 0.0, 0.4),
    'coffee_dark': ((0.09, 0.045, 0.02, 1), 0.0, 0.2),
    'clear_glass': ((0.62, 0.86, 0.95, 1), 0.0, 0.05),       # the game swaps in a see-through material (as aisle_glass)
    'aisle_glass': ((0.62, 0.86, 0.95, 1), 0.0, 0.05),
    'screen_log': ((0.1, 0.14, 0.2, 1), 0.0, 0.2),
    'screen_dash': ((0.1, 0.14, 0.2, 1), 0.0, 0.2),
    'screen_cctv': ((0.1, 0.14, 0.2, 1), 0.0, 0.2),
    'screen_meter': ((0.1, 0.14, 0.2, 1), 0.0, 0.2),
    'screen_doc': ((0.75, 0.8, 0.85, 1), 0.0, 0.2),
})


# ------------------------------------------------------------------ parts
def raw(bm, m, smooth_angle=40):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new('p'); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new('p', me); bpy.context.scene.collection.objects.link(ob)
    ob.data.materials.append(mat(m))
    shade_smooth(ob, smooth_angle)
    return ob


def slab(w, d, h, loc, m, r=0.04, c=0.004, n=4, rot=(0, 0, 0)):
    """A flat board with rounded corners (radius r) and a small chamfer c on its edges; loc is its middle."""
    def ring(inset, z):
        pts = []
        rr = max(r - inset, 0.001)
        for sx, sy, a0 in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)):
            for k in range(n + 1):
                a = R(a0 + 90 * k / n)
                pts.append(V((sx * (w / 2 - r) + math.cos(a) * rr, sy * (d / 2 - r) + math.sin(a) * rr, z)))
        return pts
    bm = bmesh.new()
    levels = [ring(c, -h / 2), ring(0, -h / 2 + c), ring(0, h / 2 - c), ring(c, h / 2)]
    M = Matrix.Translation(loc) @ Euler3(rot)
    rings = [[bm.verts.new(M @ p) for p in lv] for lv in levels]
    for a, b in zip(rings, rings[1:]):
        for k in range(len(a)):
            bm.faces.new((a[k], a[(k + 1) % len(a)], b[(k + 1) % len(a)], b[k]))
    bm.faces.new(rings[0][::-1]); bm.faces.new(rings[-1])
    return raw(bm, m)


def Euler3(rot):
    from mathutils import Euler
    return Euler(rot).to_matrix().to_4x4()


def outline(t):
    """Width factor of a shell along its line (t 0..1): round corners at both ends."""
    e = min(1, min(t, 1 - t) / 0.13)
    return 1 - 0.3 * (1 - math.sqrt(max(0, 1 - (1 - e) ** 2)))


def along(profile, n=17):
    """Points along a shell's line, closer together towards both ends; gives (point, t)."""
    pts = smooth([V((0, y, z)) for y, z in profile], 6)
    acc = [0]
    for a, b in zip(pts, pts[1:]): acc.append(acc[-1] + (b - a).length)
    out = []
    for i in range(n + 1):
        t = (1 - math.cos(math.pi * i / n)) / 2
        s = t * acc[-1]
        k = min(next((j for j in range(len(acc)) if acc[j] >= s - 1e-9), len(acc) - 1), len(acc) - 1)
        k = max(k, 1)
        out.append((pts[k - 1].lerp(pts[k], (s - acc[k - 1]) / max(1e-9, acc[k] - acc[k - 1])), t))
    return out


def shell(profile, width, m, thick=0.012, across=7, curve=0.05, taper=None):
    """
    A bent seat shell: 'profile' is a line in the (y, z) plane (front edge, seat, bend, back), swept over 'width' and
    curled up / forward towards the sides by 'curve' metres. 'taper' scales the width along the line.
    """
    line = along(profile)
    pts = [p for p, _ in line]
    bm = bmesh.new(); rows = []
    L = len(pts)
    for i, p in enumerate(pts):
        d = (pts[min(i + 1, L - 1)] - pts[max(i - 1, 0)]).normalized()
        nrm = V((0, -d.z, d.y))                                     # towards the person
        if nrm.z < -0.01: nrm = -nrm
        t = line[i][1]
        k = 1 if taper is None else taper[0] + (taper[1] - taper[0]) * t
        wd = width * k * outline(t)
        rows.append([(p + V((wd / 2 * s, 0, 0)) + nrm * curve * s * s, nrm) for s in (2 * j / (across - 1) - 1 for j in range(across))])
    top = [[bm.verts.new(p) for p, _ in r] for r in rows]
    bot = [[bm.verts.new(p - q * thick) for p, q in r] for r in rows]
    for i in range(L - 1):
        for j in range(across - 1):
            bm.faces.new((top[i][j], top[i][j + 1], top[i + 1][j + 1], top[i + 1][j]))
            bm.faces.new((bot[i][j], bot[i + 1][j], bot[i + 1][j + 1], bot[i][j + 1]))
        for j in (0, across - 1):
            bm.faces.new((top[i][j], top[i + 1][j], bot[i + 1][j], bot[i][j]))
    for i in (0, L - 1):
        for j in range(across - 1):
            bm.faces.new((top[i][j], top[i][j + 1], bot[i][j + 1], bot[i][j]))
    return raw(bm, m, 50)


def cushion(w, d, h, loc, m, puff=0.02, r=0.05, rot=(0, 0, 0), nx=7, ny=5):
    """An upholstered cushion: a rounded block whose top and sides bulge a little in the middle."""
    bm = bmesh.new()
    M = Matrix.Translation(loc) @ Euler3(rot)
    def sup(u, e=3.2):                                              # -1..1 on a soft square
        return u
    grid = {}
    def vert(i, j, k):
        if (i, j, k) in grid: return grid[(i, j, k)]
        u, v, s = 2 * i / nx - 1, 2 * j / ny - 1, 2 * k / 3 - 1
        x, y, z = u * w / 2, v * d / 2, s * h / 2
        # pull the corners and edges in to a radius
        q = V((x, y, z)); inner = V((max(-w / 2 + r, min(w / 2 - r, x)), max(-d / 2 + r, min(d / 2 - r, y)), max(-h / 2 + min(r, h * .49), min(h / 2 - min(r, h * .49), z))))
        dv = q - inner
        if dv.length > 1e-6: q = inner + dv.normalized() * min(r, dv.length)
        b = (1 - u * u) * (1 - v * v)
        if abs(s) > 0.99: q.z += s * puff * b
        grid[(i, j, k)] = bm.verts.new(M @ q)
        return grid[(i, j, k)]
    for k in (0, 3):
        for i in range(nx):
            for j in range(ny):
                bm.faces.new((vert(i, j, k), vert(i + 1, j, k), vert(i + 1, j + 1, k), vert(i, j + 1, k)))
    for k in range(3):
        for i in range(nx):
            for j in (0, ny): bm.faces.new((vert(i, j, k), vert(i + 1, j, k), vert(i + 1, j, k + 1), vert(i, j, k + 1)))
        for j in range(ny):
            for i in (0, nx): bm.faces.new((vert(i, j, k), vert(i, j + 1, k), vert(i, j + 1, k + 1), vert(i, j, k + 1)))
    return raw(bm, m, 80)


def lathe(profile, loc, m, n=20, close=False):
    """A turned shape (pot, cup, vase): (radius, z) points from the bottom up."""
    bm = bmesh.new()
    rings = [[bm.verts.new(loc + V((math.cos(a) * r, math.sin(a) * r, z))) for a in (2 * math.pi * k / n for k in range(n))] for r, z in profile]
    for a, b in zip(rings, rings[1:]):
        for k in range(n): bm.faces.new((a[k], a[(k + 1) % n], b[(k + 1) % n], b[k]))
    bm.faces.new(rings[0][::-1])
    if close: bm.faces.new(rings[-1])
    return raw(bm, m, 45)


def leaves(items, m, across=2, along=5):
    """Leaves as curved blades with a folded midrib: (base, direction, length, width, droop, twist, shape) each, in one mesh."""
    bm = bmesh.new()
    for base, d, length, width, droop, twist, shape in items:
        d = d.normalized()
        side = d.cross(V((0, 0, 1)))
        side = side.normalized() if side.length > 0.05 else V((1, 0, 0))
        side = Matrix.Rotation(twist, 3, d) @ side
        prev = None; p = base.copy(); dirn = d.copy()
        for i in range(along + 1):
            t = i / along
            w = width * (math.sin(math.pi * min(1, t * 0.94 + 0.06) ** shape))
            up = side.cross(dirn).normalized()
            row = [bm.verts.new(p + side * (w / 2 * s) + up * abs(s) * w * 0.14) for s in (-1, 0, 1)]
            if prev:
                for j in range(2): bm.faces.new((prev[j], prev[j + 1], row[j + 1], row[j]))
            prev = row
            dirn = (dirn + V((0, 0, -droop / along))).normalized()
            p = p + dirn * length / along
    me = bpy.data.meshes.new('leaves'); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new('leaves', me); bpy.context.scene.collection.objects.link(ob)
    ob.data.materials.append(mat(m)); shade_smooth(ob)
    return ob


def screen(w, h, loc, m='screen_log', seed=0, rot=(0, 0, 0)):
    """A picture surface facing -Y with a 0..1 UV square, shifted by its seed (World/Screens.cs)."""
    bm = bmesh.new(); uv = bm.loops.layers.uv.new('UVMap')
    M = Matrix.Translation(loc) @ Euler3(rot)
    c = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    f = bm.faces.new([bm.verts.new(M @ V((x * w / 2, 0, z * h / 2))) for x, z in c])
    for l, (x, z) in zip(f.loops, c): l[uv].uv = (seed + (x + 1) / 2 * 0.998 + 0.001, (z + 1) / 2)
    me = bpy.data.meshes.new('scr'); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new('scr', me); bpy.context.scene.collection.objects.link(ob)
    ob.data.materials.append(mat(m))
    return ob


def castor(o, loc, r=0.028):
    """A twin-wheel castor; loc is where its stem meets the leg."""
    for dx in (-0.012, 0.012):
        o.append(cyl(r, 0.014, V((loc.x + dx, loc.y, r)), 'fu_black', 12, SIDE, 0))
    o.append(box((0.03, 0.04, 0.02), V((loc.x, loc.y, r * 1.9)), 'fu_dark', 0.006, segs=1))


def moved(parts, at, deg=0, tilt=0):
    """Turns parts about the vertical axis (after an optional tilt about X) and moves them."""
    bpy.context.view_layer.update()
    M = Matrix.Translation(at) @ Matrix.Rotation(R(deg), 4, 'Z') @ Matrix.Rotation(R(tilt), 4, 'X')
    for p in parts: p.matrix_world = M @ p.matrix_world
    return parts


def mug(at, m, full=True, h=0.085, r=0.037):
    o = [lathe([(r * 0.86, 0), (r, 0.006), (r, h), (r - 0.004, h), (r - 0.005, h * 0.82)], at, m, 14)]
    o.append(cyl(r - 0.005, 0.002, at + V((0, 0, h * 0.82)), 'coffee_dark' if full else m, 14, bevel=0))
    o.append(tube_path(smooth([at + V((r - 0.003, 0, h * 0.8)), at + V((r + 0.022, 0, h * 0.72)), at + V((r + 0.024, 0, h * 0.4)), at + V((r - 0.003, 0, h * 0.25))], 3), 0.0045, m, 6))
    return o


def keyboard(at, m='fu_dark', keys='fu_grey', w=0.42, d=0.125):
    """Keyboard with a tilted plate and rows of caps (one mesh of low caps)."""
    o = [slab(w, d, 0.014, at + V((0, 0, 0.009)), m, 0.01, 0.003, 2)]
    o.append(caps(w - 0.02, d - 0.016, at + V((0, 0, 0.0185)), keys, 15, 5))
    return o


def caps(w, d, at, m, nx, ny, h=0.005, gap=0.16):
    """A field of key caps: open-bottom boxes in one mesh, the last row with a space bar."""
    bm = bmesh.new()
    def cap(x0, x1, y0, y1):
        c = 0.0012
        a = [bm.verts.new(at + V(p)) for p in ((x0, y0, 0), (x1, y0, 0), (x1, y1, 0), (x0, y1, 0))]
        b = [bm.verts.new(at + V(p)) for p in ((x0 + c, y0 + c, h), (x1 - c, y0 + c, h), (x1 - c, y1 - c, h), (x0 + c, y1 - c, h))]
        bm.faces.new(b)
        for k in range(4): bm.faces.new((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]))
    pw, pd = w / nx, d / ny
    for j in range(ny):
        i = 0
        while i < nx:
            n = 6 if j == 0 and i == 4 else 1
            x0 = -w / 2 + i * pw + pw * gap / 2; y0 = -d / 2 + j * pd + pd * gap / 2
            cap(x0, x0 + n * pw - pw * gap, y0, y0 + pd * (1 - gap))
            i += n
    return raw(bm, m, 20)


def sheet(o, at, deg, lines=True, w=0.21, d=0.297, m='fu_paper'):
    """A sheet of paper with a few lines of print."""
    p = [box((w, d, 0.0016), V((0, 0, 0)), m, 0)]
    if lines:
        rnd = random.Random(int(deg * 10) + 3)
        for k in range(7):
            ww = w * rnd.uniform(0.35, 0.75)
            p.append(box((ww, 0.005, 0.0006), V((-w * 0.4 + ww / 2, d * 0.36 - k * 0.032, 0.0011)), 'fu_grey', 0))
    o += moved(p, at, deg)


def books(o, x0, x1, y, z, rnd, h=(0.2, 0.28), depth=0.2, mats=('fu_blue', 'fu_red', 'fu_green', 'fu_paper', 'fu_dark', 'fu_orange', 'fu_yellow')):
    """Books side by side on a shelf, spines towards the front; the last one leans."""
    x = x0
    while True:
        t = rnd.uniform(0.022, 0.05); hh = rnd.uniform(*h)
        if x + t > x1: break
        lean = R(rnd.uniform(6, 11)) if x + t + 0.05 > x1 else 0
        o.append(box((t * 0.94, depth, hh), V((x + t / 2 - (math.sin(lean) * hh / 2), y, z + hh / 2)), rnd.choice(mats), 0.003, (0, -lean, 0), segs=1))
        x += t


def binders(o, x0, n, y, z, rnd, mats=('fu_dark', 'fu_blue', 'fu_grey'), h=0.3, detail=None):
    """Lever-arch binders; spine label and finger ring go into the detail list."""
    for i in range(n):
        x = x0 + i * 0.079 + 0.038
        o.append(box((0.074, 0.25, h), V((x, y, z + h / 2)), rnd.choice(mats), 0.004, segs=1))
        if detail is not None:
            detail.append(box((0.05, 0.002, 0.13), V((x, y - 0.126, z + h * 0.62)), 'fu_paper', 0))
            for k in range(3): detail.append(box((0.034, 0.001, 0.005), V((x, y - 0.1275, z + h * 0.72 - k * 0.022)), 'fu_grey', 0))
            detail.append(torus(0.012, 0.003, V((x, y - 0.126, z + 0.06)), 'fu_chrome', FRONT, 14, 5))


# ------------------------------------------------------------------ desks and what stands on them
def desk():
    """Sit-stand desk, 1.9 m: oak top with a cable port, two lifting columns on feet, crossbar, cable tray with the power
    strip and leads, control box and a low fabric screen along the back edge."""
    reset(); o = []
    W, D = 1.9, 0.78
    o.append(slab(W, D, 0.026, V((0, 0, DESK - 0.013)), 'wood_light', 0.035, 0.004, 3))
    for x in (-0.72, 0.72):
        o.append(box((0.07, 0.68, 0.03), V((x, 0, 0.022)), 'fu_white', 0.01))                     # foot
        for y in (-0.31, 0.31): o.append(cyl(0.018, 0.01, V((x, y, 0.005)), 'fu_dark', 10, bevel=0))
        o.append(box((0.085, 0.06, 0.42), V((x, 0.02, 0.24)), 'fu_white', 0.008))                 # column, two stages
        o.append(box((0.068, 0.046, 0.3), V((x, 0.02, 0.58)), 'fu_alu', 0.005))
        o.append(box((0.06, 0.62, 0.022), V((x, 0, DESK - 0.038)), 'fu_white', 0.005))           # bearer
    o.append(box((1.42, 0.05, 0.03), V((0, 0.02, DESK - 0.045)), 'fu_white', 0.005))
    # cable tray under the back edge with a power strip, leads and the lift control box
    o.append(box((1.1, 0.11, 0.008), V((0, 0.3, 0.63)), 'fu_dark', 0.002))
    for y in (0.245, 0.355): o.append(box((1.1, 0.006, 0.06), V((0, y, 0.655)), 'fu_dark', 0.001))
    o.append(box((0.4, 0.05, 0.035), V((-0.2, 0.3, 0.655)), 'fu_white', 0.006))
    o.append(box((0.24, 0.09, 0.03), V((0.35, 0.16, DESK - 0.045)), 'fu_dark', 0.006))
    o.append(tube_path(smooth([V((0.1, 0.3, 0.64)), V((0.14, 0.3, 0.5)), V((0.1, 0.32, 0.25)), V((0.16, 0.33, 0.03)), V((0.3, 0.37, 0.008))], 4), 0.006, 'fu_black', 6))
    # fabric screen on the back edge with its clamps
    o.append(slab(W - 0.06, 0.36, 0.028, V((0, D / 2 - 0.01, DESK + 0.17)), 'cloth_grey', 0.05, 0.008, 4, FRONT))
    for x in (-0.6, 0.6): o.append(box((0.05, 0.05, 0.045), V((x, D / 2 - 0.03, DESK - 0.005)), 'fu_alu', 0.006))
    # cable port and the up/down switch at the front edge
    o.append(cyl(0.035, 0.006, V((0, 0.27, DESK + 0.001)), 'fu_dark', 20, bevel=0.002))
    o.append(box((0.11, 0.05, 0.016), V((0.78, -D / 2 + 0.03, DESK - 0.034)), 'fu_dark', 0.005))
    save(P('desk'), o)


def desk_exec():
    """Executive desk in walnut: panel ends, a bridge, a full modesty panel with brass lines and a leather writing pad."""
    reset(); o = []
    W, D = 1.94, 0.86
    o.append(slab(W, D, 0.045, V((0, 0, DESK - 0.0225)), 'wood_walnut', 0.02, 0.006, 3))
    for x in (-0.9, 0.9):
        o.append(box((0.05, D - 0.08, DESK - 0.055), V((x, 0, (DESK - 0.055) / 2 + 0.01)), 'wood_walnut', 0.006))
        o.append(box((0.054, D - 0.06, 0.02), V((x, 0, 0.012)), 'fu_brass', 0.003))
    o.append(box((1.76, 0.025, 0.56), V((0, 0.3, 0.43)), 'wood_walnut', 0.004))
    for x in (-0.44, 0, 0.44): o.append(box((0.008, 0.006, 0.52), V((x, 0.315, 0.43)), 'fu_brass', 0))
    o.append(box((1.76, 0.5, 0.07), V((0, 0.05, DESK - 0.08)), 'wood_walnut', 0.004))               # apron with a slim drawer
    o.append(box((0.5, 0.012, 0.05), V((0, -0.205, DESK - 0.08)), 'wood_walnut', 0.003))
    o.append(box((0.12, 0.012, 0.01), V((0, -0.216, DESK - 0.08)), 'fu_brass', 0.003))
    save(P('desk_exec'), o)


def pedestal(name, body, top, handle):
    """Mobile drawer unit under the desk: two drawers and a file drawer, lock, castors, a seat cushion on the white one."""
    reset(); o = []
    o.append(box((0.4, 0.54, 0.5), V((0, 0, 0.3)), body, 0.008))
    for z, h in ((0.475, 0.11), (0.355, 0.11), (0.18, 0.22)):
        o.append(box((0.384, 0.014, h), V((0, -0.276, z)), body, 0.004))
        o.append(box((0.13, 0.016, 0.012), V((0, -0.29, z + h / 2 - 0.025)), handle, 0.004))
    o.append(cyl(0.01, 0.006, V((0.15, -0.286, 0.5)), 'fu_chrome', 12, FRONT, 0))
    for x in (-0.15, 0.15):
        for y in (-0.2, 0.2): castor(o, V((x, y, 0)), 0.022)
    if top: o.append(cushion(0.4, 0.52, 0.045, V((0, 0, 0.572)), top, 0.008, 0.02, nx=5, ny=5))
    save(P(name), o)


def desk_drawers(): pedestal('desk_drawers', 'fu_white', 'cloth_teal', 'fu_alu')
def desk_drawers_exec(): pedestal('desk_drawers_exec', 'wood_walnut', None, 'fu_brass')


def laptop_parts(at, lid=72, seed=3, m='fu_alu', content='screen_doc'):
    """Open laptop: wedge base with keys and a trackpad, hinge, thin lid with the picture."""
    o = [slab(0.32, 0.22, 0.014, V((0, 0, 0.0075)), m, 0.012, 0.003, 3)]
    o.append(box((0.285, 0.1, 0.001), V((0, 0.03, 0.0147)), 'fu_black', 0))
    o.append(caps(0.28, 0.096, V((0, 0.03, 0.0146)), 'fu_dark', 14, 5, 0.0025))
    o.append(slab(0.11, 0.062, 0.001, V((0, -0.066, 0.0149)), 'fu_grey', 0.005, 0.0003, 2))
    o.append(cyl(0.005, 0.25, V((0, 0.107, 0.014)), 'fu_dark', 8, SIDE, 0))
    a = R(90 - lid)
    lidp = [slab(0.32, 0.21, 0.006, V((0, 0, 0.105)), m, 0.012, 0.002, 3, FRONT), slab(0.312, 0.202, 0.001, V((0, -0.0035, 0.105)), 'fu_black', 0.01, 0.0003, 2, FRONT),
            screen(0.298, 0.186, V((0, -0.0045, 0.106)), content, seed)]
    o += moved(lidp, V((0, 0.108, 0.014)), 0, -math.degrees(a))
    return moved(o, at)


def desk_laptop():
    """The laptop in front of the seat (x = 0), its keys where the typing hands are."""
    reset()
    o = laptop_parts(V((0, -0.19, DESK)))
    save(P('desk_laptop'), o)


def monitor(at, w=0.6, h=0.345, yaw=0, seed=1, content='screen_dash', arm=True, z=0.33):
    """Flat monitor, its back with a VESA plate; on a clamp arm or on its own foot. at = on the desk, under the pole."""
    o = [slab(w, h, 0.016, V((0, -0.07, z)), 'fu_black', 0.008, 0.003, 2, FRONT), box((w * 0.6, 0.03, h * 0.5), V((0, -0.05, z)), 'fu_dark', 0.012),
         screen(w - 0.014, h - 0.02, V((0, -0.0793, z + 0.003)), content, seed), box((w * 0.1, 0.002, 0.004), V((0, -0.0788, z - h / 2 + 0.005)), 'fu_grey', 0)]
    if not arm:
        o.append(box((0.045, 0.02, z), V((0, -0.025, z / 2)), 'fu_alu', 0.005))
        o.append(slab(0.24, 0.18, 0.01, V((0, -0.05, 0.005)), 'fu_alu', 0.02, 0.002, 3))
    return moved(o, at, yaw)


def arm(at, heads):
    """Clamp pole with a jointed arm to each screen."""
    o = [box((0.07, 0.09, 0.02), at + V((0, 0, 0.01)), 'fu_alu', 0.005), cyl(0.016, 0.36, at + V((0, 0, 0.19)), 'fu_alu', 14, bevel=0.003)]
    for x, y, z in heads:
        a, b = at + V((0, 0, z)), at + V((x, y, z))
        mid = a.lerp(b, 0.5) + V((0, 0.05, 0))
        for p, q in ((a, mid), (mid, b)):
            o.append(tube_path([p, q], 0.012, 'fu_alu', 8))
        for p in (a, mid): o.append(cyl(0.021, 0.035, p, 'fu_alu', 12, bevel=0.003))
    return o


def desk_monitor(name='desk_monitor', s=1):
    """Big monitor on an arm beside the laptop, turned to the seat (x = 0); the _left one stands on its other side."""
    reset(); o = []
    at = V((0.5 * s, 0.27, DESK))
    o += arm(at, [(0, -0.05, 0.33)])
    o += monitor(at + V((0, -0.045, 0)), yaw=-18 * s, seed=5, content='screen_dash')
    save(P(name), o)


def desk_monitor_left(): desk_monitor('desk_monitor_left', -1)


def desk_monitors():
    """The support and operations set: two monitors side by side on one pole, keyboard, mouse, headset. x = 0 is the seat."""
    reset(); o = []
    at = V((0, 0.29, DESK))
    o += arm(at, [(-0.3, -0.06, 0.33), (0.3, -0.06, 0.33)])
    o += monitor(at + V((-0.3, -0.055, 0)), 0.58, 0.34, 9, 11, 'screen_log')
    o += monitor(at + V((0.3, -0.055, 0)), 0.58, 0.34, -9, 12, 'screen_dash')
    o += keyboard(V((0, -0.2, DESK)))
    o.append(slab(0.23, 0.2, 0.003, V((0.34, -0.21, DESK + 0.0015)), 'fu_black', 0.01, 0.0005, 2))
    o.append(cushion(0.06, 0.105, 0.036, V((0.34, -0.2, DESK + 0.021)), 'fu_dark', 0.004, 0.018, nx=4, ny=5))
    save(P('desk_monitors'), o)


def desk_things(k):
    """What gathers on the free half of a desk (x = 0 in the middle of it), four mixes."""
    reset(); o = []
    T = DESK
    rnd = random.Random(70 + k)
    if k == 0:
        o += mug(V((-0.16, -0.16, T)), 'fu_orange')
        o.append(box((0.15, 0.21, 0.014), V((0.05, -0.12, T + 0.007)), 'fu_blue', 0.003, (0, 0, R(-9))))
        o.append(cyl(0.004, 0.14, V((0.06, -0.12, T + 0.018)), 'fu_black', 8, (0, Q, R(25)), 0))
        sheet(o, V((0.25, 0.08, T + 0.001)), 8)
    elif k == 1:                                                                         # letter tray, pen cup
        for z in (0.012, 0.075):
            o.append(box((0.25, 0.32, 0.004), V((0.18, 0.14, T + z)), 'fu_dark', 0))
            for x in (-0.124, 0.124): o.append(box((0.004, 0.32, 0.035), V((0.18 + x, 0.14, T + z + 0.017)), 'fu_dark', 0))
            for i in range(3): sheet(o, V((0.18 + 0.003 * i, 0.135, T + z + 0.005 + 0.004 * i)), rnd.uniform(-3, 3), i == 2)
        for x in (-0.12, 0.12): o.append(box((0.006, 0.006, 0.1), V((0.18 + x, 0.28, T + 0.05)), 'fu_dark', 0))
        o.append(lathe([(0.036, 0), (0.038, 0.1), (0.034, 0.1), (0.033, 0.02)], V((-0.08, 0.2, T)), 'fu_grey', 14))
        for i, m in enumerate(('fu_blue', 'fu_red', 'fu_black', 'fu_yellow')):
            a = i * 1.7
            o.append(tube_path([V((-0.08 + 0.01 * math.cos(a), 0.2 + 0.01 * math.sin(a), T + 0.01)), V((-0.08 + 0.03 * math.cos(a), 0.2 + 0.03 * math.sin(a), T + 0.16))], 0.0042, m, 6))
        o += mug(V((-0.18, -0.14, T)), 'fu_white')
    elif k == 2:                                                                         # a small succulent, water bottle, phone
        o.append(lathe([(0.045, 0), (0.06, 0.08), (0.055, 0.08), (0.052, 0.065)], V((0.22, 0.16, T)), 'pot_clay', 16))
        o.append(cyl(0.053, 0.004, V((0.22, 0.16, T + 0.066)), 'soil', 14, bevel=0))
        items = []
        for ring, (n, el, ln) in enumerate(((9, 20, 0.085), (7, 45, 0.075), (5, 70, 0.06))):
            for i in range(n):
                a = 2 * math.pi * (i + ring * 0.5) / n
                items.append((V((0.22, 0.16, T + 0.068)), V((math.cos(a) * math.cos(R(el)), math.sin(a) * math.cos(R(el)), math.sin(R(el)))), ln, 0.026, -0.4, 0, 0.8))
        o.append(leaves(items, 'plant_leaf2', along=4))
        o.append(lathe([(0.032, 0), (0.034, 0.005), (0.034, 0.16), (0.022, 0.19), (0.022, 0.2)], V((-0.1, 0.16, T)), 'cloth_teal', 16, True))
        o.append(cyl(0.024, 0.03, V((-0.1, 0.16, T + 0.212)), 'fu_dark', 16, bevel=0.004))
        o.append(slab(0.075, 0.155, 0.008, V((0.02, -0.18, T + 0.004)), 'fu_black', 0.012, 0.002, 3, (0, 0, R(14))))
        sheet(o, V((0.22, -0.12, T + 0.001)), -6)
    else:                                                                                # headset on its stand, sticky notes, books
        o.append(cyl(0.05, 0.012, V((0.2, 0.18, T + 0.006)), 'fu_dark', 18, bevel=0.003))
        o.append(cyl(0.008, 0.24, V((0.2, 0.18, T + 0.13)), 'fu_alu', 10, bevel=0))
        arc = [V((0.2 + 0.082 * math.cos(t), 0.18, T + 0.2 + 0.065 * math.sin(t))) for t in (math.pi * i / 10 for i in range(11))]
        o.append(tube_path(arc, 0.007, 'fu_black', 6))
        for s in (-1, 1): o.append(cyl(0.032, 0.026, V((0.2 + s * 0.076, 0.18, T + 0.185)), 'fu_dark', 16, SIDE, 0.006))
        o.append(tube_path(smooth([V((0.124, 0.18, T + 0.17)), V((0.12, 0.13, T + 0.12)), V((0.14, 0.09, T + 0.09))], 3), 0.003, 'fu_black', 6))
        for i, m in enumerate(('fu_green', 'fu_paper', 'fu_red')):
            o.append(box((0.16, 0.22, 0.022), V((-0.1, 0.14, T + 0.011 + i * 0.023)), m, 0.002, (0, 0, R(rnd.uniform(-8, 8)))))
        for i, m in enumerate(('fu_yellow', 'fu_orange')):
            o.append(box((0.075, 0.075, 0.008), V((0.06 + i * 0.1, -0.2, T + 0.004)), m, 0, (0, 0, R(6 - 14 * i))))
    save(P(f'desk_things_{k}'), o)


def desk_things_0(): desk_things(0)
def desk_things_1(): desk_things(1)
def desk_things_2(): desk_things(2)
def desk_things_3(): desk_things(3)


def desk_things_exec():
    """On the executive desk: leather pad in front of the seat (x = 0), pen in its stand, a framed photo, a small globe."""
    reset(); o = []
    T = DESK
    o.append(slab(0.62, 0.4, 0.005, V((0, -0.2, T + 0.0025)), 'leather_dark', 0.02, 0.001, 3))
    o.append(box((0.16, 0.07, 0.018), V((0.38, 0.14, T + 0.009)), 'wood_walnut', 0.004))
    o.append(tube_path([V((0.38, 0.14, T + 0.02)), V((0.42, 0.11, T + 0.15))], 0.005, 'fu_brass', 8))
    save(P('desk_things_exec'), o)


def lamp_parts(name, metal, shade):
    """Desk lamp with a jointed arm, springs and a turned shade; the bulb glows."""
    reset(); o = []
    T = 0
    o.append(cyl(0.075, 0.018, V((0, 0, 0.009)), metal, 24, bevel=0.005))
    a, b, c = V((0, 0, 0.02)), V((0, 0.07, 0.25)), V((0, -0.12, 0.42))
    for s in (-0.012, 0.012):
        o.append(tube_path([a + V((s, 0, 0)), b + V((s, 0, 0))], 0.0045, metal, 8))
        o.append(tube_path([b + V((s, 0, 0)), c + V((s, 0, 0))], 0.0045, metal, 8))
    for p in (a + V((0, 0, 0.01)), b, c): o.append(cyl(0.014, 0.04, p, 'fu_dark', 12, SIDE, 0.002))
    sh = [lathe([(0.02, 0.1), (0.032, 0.085), (0.04, 0.06), (0.085, 0.0), (0.081, 0.0), (0.036, 0.056)], V((0, 0, 0)), shade, 22)]
    o += moved(sh, c + V((0, -0.035, -0.085)), 0, -14)
    bm = [cyl(0.026, 0.045, V((0, 0, 0.022)), 'lamp', 12, bevel=0.01)]
    o += moved(bm, c + V((0, -0.035, -0.083)), 0, -14)
    save(P(name), o)


def desk_lamp(): lamp_parts('desk_lamp', 'fu_dark', 'fu_white')
def desk_lamp_brass(): lamp_parts('desk_lamp_brass', 'fu_brass', 'fu_green')


# ------------------------------------------------------------------ chairs
def chair():
    """Task chair: five-star base on castors, gas lift, tilt mechanism with levers, upholstered seat, mesh back in a frame
    with a lumbar pad and armrests."""
    reset(); o = []
    for k in range(5):
        a = R(90 + 72 * k)
        d = V((math.cos(a), math.sin(a), 0))
        o.append(tube_path([d * 0.03 + V((0, 0, 0.105)), d * 0.17 + V((0, 0, 0.092)), d * 0.285 + V((0, 0, 0.066))], 0.017, 'fu_dark', 8))
        castor(o, d * 0.285)
    o.append(cyl(0.034, 0.08, V((0, 0, 0.115)), 'fu_dark', 16, bevel=0.005))
    o.append(cyl(0.026, 0.14, V((0, 0, 0.21)), 'fu_black', 14, bevel=0.003))
    o.append(cyl(0.015, 0.13, V((0, 0, 0.32)), 'fu_chrome', 12, bevel=0))
    o.append(box((0.16, 0.26, 0.045), V((0, 0.02, 0.378)), 'fu_dark', 0.012))
    for s in (-1, 1): o.append(tube_path([V((s * 0.08, -0.02, 0.375)), V((s * 0.23, -0.04, 0.37))], 0.006, 'fu_black', 6))
    o.append(slab(0.46, 0.44, 0.02, V((0, -0.01, 0.405)), 'fu_dark', 0.08, 0.005, 4))
    o.append(cushion(0.5, 0.48, 0.07, V((0, -0.015, SEAT - 0.041)), 'cloth_rust', 0.008, 0.045, nx=8, ny=7))
    # back: a bar from the mechanism up to the frame; the frame a rounded loop that follows the spine, mesh stretched in it
    o.append(tube_path(smooth([V((0, 0.13, 0.375)), V((0, 0.235, 0.385)), V((0, 0.283, 0.46)), V((0, 0.285, 0.62)), V((0, 0.268, 0.72))], 4), 0.018, 'fu_dark', 8))
    line = [(0.235, 0.54), (0.222, 0.66), (0.232, 0.8), (0.262, 0.95), (0.285, 1.03)]
    o.append(shell(line, 0.47, 'fu_mesh', 0.004, 7, 0.035, (0.96, 0.86)))
    edge = []
    pt = along(line)
    pts = [p for p, _ in pt]
    for s in (1, -1):
        for p, t in pt if s == 1 else pt[::-1]:
            w = 0.47 * (0.96 - 0.1 * t) * outline(t)
            edge.append(p + V((s * w / 2, -0.035, 0)))
        if s == 1:
            edge += [V((x, pts[-1].y - 0.035 * (x / 0.2) ** 2, pts[-1].z + 0.008)) for x in (0.1, 0, -0.1)]
    edge += [V((x, pts[0].y - 0.035 * (x / 0.2) ** 2, pts[0].z - 0.008)) for x in (-0.1, 0, 0.1)] + [edge[0]]
    o.append(tube_path(edge, 0.011, 'fu_dark', 7))
    o.append(slab(0.3, 0.1, 0.02, V((0, 0.212, 0.66)), 'cloth_rust', 0.03, 0.006, 3, FRONT))
    for s in (-1, 1):                                                                    # armrests, low enough for the desk
        o.append(tube_path(smooth([V((s * 0.16, 0.03, 0.39)), V((s * 0.272, 0.03, 0.4)), V((s * 0.285, 0.03, 0.47)), V((s * 0.285, 0.03, 0.655))], 4), 0.014, 'fu_dark', 8))
        o.append(slab(0.075, 0.23, 0.024, V((s * 0.28, -0.005, 0.672)), 'fu_black', 0.03, 0.006, 4))
    save(P('chair'), o)


def chair_meeting():
    """Conference chair: one bent leather shell with stitched ribs, slim alu frame with loop armrests, four-star base."""
    reset(); o = []
    for k in range(4):
        a = R(45 + 90 * k)
        d = V((math.cos(a), math.sin(a), 0))
        o.append(tube_path([d * 0.02 + V((0, 0, 0.09)), d * 0.15 + V((0, 0, 0.07)), d * 0.31 + V((0, 0, 0.026))], 0.014, 'fu_chrome', 8))
        o.append(cyl(0.017, 0.016, d * 0.305 + V((0, 0, 0.008)), 'fu_black', 10, bevel=0))
    o.append(cyl(0.024, 0.34, V((0, 0, 0.25)), 'fu_chrome', 16, bevel=0.003))
    o.append(box((0.26, 0.2, 0.018), V((0, 0.0, 0.423)), 'fu_dark', 0.006))
    line = [(-0.25, 0.445), (-0.2, 0.468), (0.02, 0.452), (0.16, 0.455), (0.23, 0.5), (0.262, 0.62), (0.29, 0.8), (0.33, 0.96)]
    o.append(shell(line, 0.48, 'leather_dark', 0.026, 9, 0.028, (1, 0.94)))
    for s in (-1, 1):                                                                    # side rails and arm loops
        pt = along(line); rail = []                                                      # follows the edge of the shell
        for i, (p, t) in enumerate(pt):
            d = (pt[min(i + 1, len(pt) - 1)][0] - pt[max(i - 1, 0)][0]).normalized()
            n = V((0, -d.z, d.y)); n = n if n.z > -0.01 else -n
            rail.append(p + n * 0.016 + V((s * (0.24 * (1 - 0.06 * t) * outline(t) + 0.003), 0, 0)))
        o.append(tube_path(rail, 0.009, 'fu_chrome', 7))
        o.append(tube_path(smooth([V((s * 0.25, -0.13, 0.465)), V((s * 0.285, -0.15, 0.56)), V((s * 0.29, -0.12, 0.655)), V((s * 0.29, 0.08, 0.66)), V((s * 0.27, 0.255, 0.64))], 4), 0.009, 'fu_chrome', 7))
        o.append(slab(0.045, 0.2, 0.018, V((s * 0.29, -0.02, 0.668)), 'leather_dark', 0.018, 0.005, 3))
    pts = smooth([V((0, y, z)) for y, z in line], 3)
    for i in range(2, len(pts) - 1, 2):                                                   # stitched ribs across the shell
        d = (pts[i + 1] - pts[i - 1]).normalized(); n = V((0, -d.z, d.y)); n = n if n.z > -0.01 else -n
        o.append(tube_path([pts[i] + n * (0.0015 + 0.028 * (x / 0.23) ** 2) + V((x, 0, 0)) for x in (-0.2, -0.13, -0.06, 0, 0.06, 0.13, 0.2)], 0.003, 'fu_black', 4))
    save(P('chair_meeting'), o)


def chair_canteen():
    """Canteen chair: a white moulded shell with a seat pad on four splayed oak legs with a steel cross frame."""
    reset(); o = []
    line = [(-0.235, 0.425), (-0.2, 0.455), (0.0, 0.442), (0.13, 0.45), (0.2, 0.5), (0.232, 0.62), (0.262, 0.84)]
    o.append(shell(line, 0.47, 'shell_white', 0.01, 9, 0.05, (1, 0.88)))
    o.append(cushion(0.34, 0.33, 0.026, V((0, -0.045, 0.46)), 'cloth_rust', 0.004, 0.013, nx=6, ny=6))
    for sx in (-1, 1):
        for sy in (-1, 1):
            a, b = V((sx * 0.13, sy * 0.12, 0.425)), V((sx * 0.215, sy * 0.205, 0.0))
            o.append(stick(a, b, 0.016, 0.011, 'wood_leg'))
        o.append(tube_path([V((sx * 0.17, -0.155, 0.25)), V((sx * 0.17, 0.155, 0.25))], 0.005, 'fu_dark', 6))
    for sy in (-1, 1): o.append(tube_path([V((-0.135, sy * 0.12, 0.415)), V((0.135, sy * 0.12, 0.415))], 0.007, 'fu_dark', 6))
    o.append(tube_path([V((-0.17, 0, 0.25)), V((0.17, 0, 0.25))], 0.005, 'fu_dark', 6))
    save(P('chair_canteen'), o)


def stick(a, b, ra, rb, m, n=10):
    """A tapered round leg from a (top) to b."""
    bm = bmesh.new(); d = (b - a).normalized()
    u = d.orthogonal().normalized(); v = d.cross(u)
    rings = [[bm.verts.new(p + (u * math.cos(t) + v * math.sin(t)) * r) for t in (2 * math.pi * k / n for k in range(n))] for p, r in ((a, ra), (b, rb))]
    for k in range(n): bm.faces.new((rings[0][k], rings[0][(k + 1) % n], rings[1][(k + 1) % n], rings[1][k]))
    bm.faces.new(rings[0][::-1]); bm.faces.new(rings[1])
    return raw(bm, m)


# ------------------------------------------------------------------ tables (3 x 2 cells, pushed together they join up)
def table_meeting():
    """Boardroom table, 3.0 x 1.55 m: a walnut top in two leaves round a power rail, on two panel feet with a cable spine."""
    reset(); o = []; d = []
    W, D = 2.99, 1.55
    for s in (-1, 1): o.append(box((W, D / 2 - 0.055, 0.04), V((0, s * (D / 4 + 0.0275), TABLE - 0.02)), 'wood_walnut', 0.008))
    o.append(box((W, 0.11, 0.026), V((0, 0, TABLE - 0.018)), 'fu_dark', 0.002))                   # cable channel with lids
    for x in (-0.95, 0, 0.95):
        o.append(box((0.34, 0.085, 0.01), V((x, 0, TABLE - 0.002)), 'fu_alu', 0.003))
        for k in range(4):
            d.append(cyl(0.02, 0.002, V((x - 0.12 + k * 0.05, 0, TABLE + 0.0035)), 'fu_black', 14, bevel=0))
            for s in (-1, 1): d.append(cyl(0.0028, 0.0025, V((x - 0.12 + k * 0.05 + s * 0.008, 0, TABLE + 0.004)), 'fu_grey', 6, bevel=0))
        for k in range(3): d.append(box((0.012, 0.005, 0.002), V((x + 0.09 + k * 0.02, 0, TABLE + 0.0035)), 'fu_blue', 0))
    for x in (-0.95, 0.95):
        o.append(box((0.09, 0.8, TABLE - 0.07), V((x, 0, TABLE / 2 - 0.015)), 'wood_walnut', 0.01))
        o.append(box((0.16, 0.92, 0.03), V((x, 0, 0.016)), 'fu_dark', 0.008))
        o.append(box((0.1, 1.1, 0.03), V((x, 0, TABLE - 0.055)), 'fu_dark', 0.004))
    o.append(box((1.84, 0.1, 0.16), V((0, 0, TABLE - 0.13)), 'fu_dark', 0.006))
    o.append(box((0.1, 0.06, TABLE - 0.2), V((0, 0, (TABLE - 0.2) / 2)), 'fu_dark', 0.006))
    # conference phone in the middle
    o.append(lathe([(0.12, 0.0), (0.13, 0.006), (0.115, 0.022), (0.05, 0.036), (0.0005, 0.038)], V((0.42, 0.12, TABLE)), 'fu_black', 24))
    d.append(screen(0.06, 0.035, V((0.42, 0.06, TABLE + 0.034)), 'screen_doc', 2, (R(-68), 0, 0)))
    for k in range(6): d.append(cyl(0.007, 0.003, V((0.395 + (k % 3) * 0.025, 0.035 - (k // 3) * 0.02, TABLE + 0.0255 - (k // 3) * 0.006)), 'fu_grey', 8, (R(16), 0, 0), 0))
    # carafe with glasses on a tray; notepads and pens at some places
    o.append(slab(0.36, 0.22, 0.012, V((-0.45, 0.02, TABLE + 0.006)), 'wood_light', 0.03, 0.003, 4))
    d.append(lathe([(0.045, 0), (0.05, 0.01), (0.05, 0.1), (0.028, 0.17), (0.034, 0.21), (0.031, 0.21), (0.025, 0.17)], V((-0.54, 0.02, TABLE + 0.012)), 'aisle_glass', 20))
    d.append(cyl(0.046, 0.09, V((-0.54, 0.02, TABLE + 0.06)), 'aisle_glass', 18, bevel=0.003))
    for dx, dy in ((0.06, 0.05), (0.06, -0.05), (0.14, 0.0)):
        d.append(lathe([(0.027, 0), (0.032, 0.09), (0.029, 0.09), (0.025, 0.006)], V((-0.48 + dx, 0.02 + dy, TABLE + 0.012)), 'aisle_glass', 14))
    for x, s, deg in ((-1.0, -1, 4), (0.0, -1, -6), (1.0, 1, 176), (0.0, 1, 186)):
        sheet(d, V((x + 0.05, s * 0.56, TABLE + 0.002)), deg, True, 0.15, 0.21)
        d.append(cyl(0.0042, 0.14, V((x + 0.16 * (1 if s < 0 else -1), s * 0.56, TABLE + 0.005)), 'fu_blue' if x else 'fu_black', 8, (Q, 0, R(deg + 8)), 0))
    save(P('table_meeting'), o)
    save(P('table_meeting_detail'), d)


def table_canteen():
    """Canteen table, 2.9 x 1.5 m: light top with a multiplex edge on a black steel frame, condiments and a fruit bowl."""
    reset(); o = []; d = []
    W, D = 2.9, 1.5
    o.append(slab(W, D, 0.022, V((0, 0, TABLE - 0.011)), 'wood_light', 0.06, 0.003, 4))
    o.append(slab(W - 0.01, D - 0.01, 0.014, V((0, 0, TABLE - 0.029)), 'wood_light', 0.055, 0.002, 4))
    for x in (-1.0, 1.0):
        for y in (-0.36, 0.36): o.append(tube_path([V((x * 1.12, y * 1.25, 0.012)), V((x, y, TABLE - 0.045))], 0.02, 'fu_black', 8))
        o.append(box((0.05, 1.1, 0.025), V((x, 0, TABLE - 0.048)), 'fu_black', 0.004))
        o.append(tube_path([V((x * 1.12, -0.45, 0.014)), V((x * 1.12, 0.45, 0.014))], 0.014, 'fu_black', 8))
    o.append(box((2.0, 0.05, 0.04), V((0, 0, TABLE - 0.056)), 'fu_black', 0.004))
    # fruit bowl
    c = V((0.1, 0.03, TABLE))
    o.append(lathe([(0.05, 0), (0.06, 0.006), (0.14, 0.07), (0.134, 0.072), (0.055, 0.014)], c, 'pot_ceramic', 24))
    for k, m in enumerate(('fu_green', 'fu_orange', 'fu_red', 'fu_orange', 'fu_green', 'fu_yellow')):
        a = k * 1.05
        r = 0.062 if k < 5 else 0
        d.append(lathe([(0.008, 0.0), (0.028, 0.012), (0.036, 0.034), (0.028, 0.058), (0.007, 0.064)], c + V((r * math.cos(a), r * math.sin(a), 0.03 if k < 5 else 0.07)), m, 12, True))
        d.append(cyl(0.0018, 0.014, c + V((r * math.cos(a), r * math.sin(a), 0.1 if k < 5 else 0.14)), 'plant_stem', 5, bevel=0))
    # napkin holder, salt and pepper, a tray somebody left
    o.append(box((0.13, 0.05, 0.1), V((-0.28, 0.0, TABLE + 0.05)), 'fu_alu', 0.006))
    d.append(box((0.115, 0.03, 0.02), V((-0.28, 0.0, TABLE + 0.108)), 'fu_paper', 0.004))
    for s, m in ((-1, 'fu_white'), (1, 'fu_dark')):
        d.append(lathe([(0.018, 0), (0.019, 0.004), (0.014, 0.06), (0.016, 0.075), (0.008, 0.084)], V((-0.42 + s * 0.022, 0.0, TABLE)), m, 12, True))
    d.append(slab(0.42, 0.3, 0.01, V((0.92, -0.45, TABLE + 0.005)), 'fu_grey', 0.03, 0.003, 4))
    d.append(lathe([(0.06, 0), (0.115, 0.014), (0.113, 0.017), (0.06, 0.005)], V((0.87, -0.45, TABLE + 0.01)), 'fu_white', 24, True))
    d += mug(V((1.06, -0.4, TABLE + 0.01)), 'fu_teal')
    for k, x in enumerate((0.735, 0.752)): d.append(box((0.008, 0.17, 0.003), V((x, -0.45, TABLE + 0.012)), 'fu_chrome', 0.001))
    save(P('table_canteen'), o)
    save(P('table_canteen_detail'), d)


kit.PALETTE['fu_teal'] = ((0.12, 0.42, 0.44, 1), 0.0, 0.4)
kit.PALETTE['fu_mesh'] = ((0.16, 0.17, 0.19, 1), 0.0, 0.8)


# ------------------------------------------------------------------ cabinet, sofa, plants
def cabinet():
    """Office cabinet, 0.96 m: two doors below, three open shelves with binders, books, a box and a small plant above."""
    reset(); o = []; d = []
    rnd = random.Random(8)
    W, D, H, yc = 0.96, 0.44, 1.92, 0.24
    f = yc - D / 2
    o.append(box((W - 0.04, D - 0.04, 0.07), V((0, yc + 0.01, 0.035)), 'fu_dark', 0.003))
    for s in (-1, 1): o.append(box((0.022, D, H - 0.07), V((s * (W / 2 - 0.011), yc, 0.07 + (H - 0.07) / 2)), 'wood_leg', 0.003))
    shelves = (0.081, 0.78, 1.15, 1.52, H - 0.011)
    for z in shelves: o.append(box((W - 0.044, D - 0.01, 0.022), V((0, yc, z)), 'wood_light', 0.003))
    o.append(box((W - 0.04, 0.012, H - 0.09), V((0, yc + D / 2 - 0.008, 0.08 + (H - 0.09) / 2)), 'wood_white', 0))
    for s in (-1, 1):
        o.append(box((W / 2 - 0.016, 0.02, 0.69), V((s * (W / 4 - 0.003), f - 0.008, 0.43)), 'wood_white', 0.004))
        o.append(box((0.012, 0.022, 0.2), V((s * 0.045, f - 0.028, 0.55)), 'fu_alu', 0.004))
        for z in (0.16, 0.7): d.append(box((0.008, 0.024, 0.05), V((s * (W / 2 - 0.014), f - 0.004, z)), 'fu_chrome', 0.002))
    d.append(cyl(0.009, 0.006, V((0.045, f - 0.02, 0.4)), 'fu_chrome', 12, FRONT, 0))
    y = yc - 0.06
    binders(o, -0.45, 7, y, 0.791, rnd, detail=d)
    d.append(lathe([(0.04, 0), (0.05, 0.07), (0.046, 0.07), (0.044, 0.055)], V((0.3, y, 0.791)), 'pot_ceramic', 14))
    items = [(V((0.3, y, 0.85)), V((math.cos(a), math.sin(a), e)), 0.17, 0.018, 2.4, 0, 0.8) for a, e in ((k * 0.55, 0.9 + 0.35 * (k % 3)) for k in range(12))]
    d.append(leaves(items, 'plant_leaf2', along=6))
    books(o, -0.45, -0.06, y, 1.161, rnd)
    o.append(box((0.34, 0.27, 0.2), V((0.24, y, 1.262)), 'cloth_sand', 0.008))
    d.append(box((0.07, 0.003, 0.035), V((0.24, y - 0.137, 1.28)), 'fu_paper', 0))
    d.append(torus(0.014, 0.0025, V((0.24, y - 0.137, 1.21)), 'fu_brass', FRONT, 14, 5))
    binders(o, -0.02, 5, y, 1.531, rnd, ('fu_red', 'fu_dark', 'fu_dark'), detail=d)
    for k in range(4): o.append(box((0.23, 0.3, 0.025), V((-0.27, y, 1.544 + k * 0.026)), ('fu_paper', 'fu_grey', 'fu_blue', 'fu_paper')[k], 0.002, (0, 0, R(rnd.uniform(-4, 4)))))
    d.append(lathe([(0.03, 0), (0.05, 0.03), (0.02, 0.1), (0.026, 0.14), (0.022, 0.14)], V((-0.27, y, 1.636)), 'fu_teal', 16))
    save(P('cabinet'), o)
    save(P('cabinet_detail'), d)


def sofa():
    """Two-seat lounge sofa in the teal of the armchair: loose seat and back cushions, scatter cushions, piping, oak legs."""
    reset(); o = []
    W, D, yb = 1.94, 0.84, 0.0
    for x in (-0.86, 0.86):
        for y in (-0.33, 0.33): o.append(stick(V((x, y, 0.15)), V((x * 1.02, y * 1.06, 0)), 0.024, 0.015, 'wood_leg'))
    o.append(cushion(W - 0.06, D - 0.02, 0.17, V((0, 0, 0.23)), 'cloth_teal', 0, 0.03, nx=8, ny=6))
    for s in (-1, 1):
        o.append(cushion(0.15, D, 0.44, V((s * (W / 2 - 0.075), 0, 0.4)), 'cloth_teal', 0.012, 0.06, nx=4, ny=8))
        o.append(cushion(0.81, 0.66, 0.15, V((s * 0.41, -0.085, 0.385)), 'cloth_teal', 0.028, 0.055, nx=9, ny=8))
        o.append(cushion(0.79, 0.44, 0.17, V((s * 0.405, 0.2, 0.66)), 'cloth_teal', 0.035, 0.07, (R(76), 0, 0), nx=9, ny=6))
    o.append(cushion(W - 0.1, 0.56, 0.13, V((0, D / 2 - 0.09, 0.52)), 'cloth_teal', 0, 0.05, (R(84), 0, 0), nx=9, ny=6))
    o.append(cushion(0.4, 0.4, 0.13, V((-0.66, 0.02, 0.62)), 'cloth_rust', 0.045, 0.06, (R(66), R(8), R(-14)), nx=8, ny=8))
    o.append(cushion(0.38, 0.38, 0.12, V((0.68, 0.03, 0.61)), 'cloth_sand', 0.045, 0.055, (R(68), R(-10), R(16)), nx=8, ny=8))
    save(P('sofa'), o)


def pot(o, r, h, m, feet=True):
    o.append(lathe([(r * 0.72, 0.0), (r * 0.78, 0.012), (r, h * 0.92), (r, h), (r * 0.9, h), (r * 0.87, h * 0.86)], V((0, 0, 0.0)), m, 28))
    o.append(cyl(r * 0.88, 0.01, V((0, 0, h * 0.88)), 'soil', 24, bevel=0))


def plant_ficus():
    """Fiddle-leaf fig: two thin trunks that fork, big stiff leaves in a loose crown."""
    reset(); o = []
    rnd = random.Random(21)
    pot(o, 0.19, 0.34, 'pot_ceramic')
    la, lb = [], []
    for base, top, n in ((V((-0.03, 0.01, 0.3)), V((-0.1, 0.06, 1.55)), 27), (V((0.05, -0.02, 0.3)), V((0.13, -0.05, 1.3)), 21)):
        pts = smooth([base, base.lerp(top, 0.35) + V((rnd.uniform(-.03, .03), rnd.uniform(-.03, .03), 0)), base.lerp(top, 0.7), top], 5)
        o.append(tube_path(pts, 0.011, 'plant_stem', 7))
        for i in range(n):
            t = 0.36 + 0.64 * i / (n - 1)
            p = pts[min(len(pts) - 1, int(t * (len(pts) - 1)))]
            a = i * 2.4 + rnd.uniform(-0.3, 0.3)
            el = R(12 + 55 * max(0, (t - 0.6) / 0.4) + rnd.uniform(-8, 12))
            d = V((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el), math.sin(el)))
            (la if rnd.random() < 0.68 else lb).append((p, d, rnd.uniform(0.2, 0.27), rnd.uniform(0.12, 0.155), rnd.uniform(0.3, 0.9), rnd.uniform(-0.5, 0.5), 1.35))
    o.append(leaves(la, 'plant_leaf', along=6)); o.append(leaves(lb, 'plant_leaf2', along=6))
    save(P('plant_ficus'), o)


def plant_palm():
    """Kentia palm: arching fronds with narrow leaflets, in a dark planter."""
    reset(); o = []
    rnd = random.Random(33)
    pot(o, 0.2, 0.36, 'pot_dark')
    la, lb = [], []
    for k in range(9):
        a = k * 2.4
        out = 0.36 + 0.1 * rnd.random() if k < 6 else 0.16
        h = 1.35 + 0.3 * rnd.random() if k >= 6 else 1.05 + 0.3 * rnd.random()
        c = V((math.cos(a), math.sin(a), 0))
        pts = smooth([c * 0.03 + V((0, 0, 0.3)), c * (out * 0.3) + V((0, 0, h * 0.7)), c * (out * 0.72) + V((0, 0, h)), c * out * 1.12 + V((0, 0, h * 0.9))], 7)
        o.append(tube_path(pts, 0.006, 'plant_leaf', 5))
        n = len(pts)
        for i in range(int(n * 0.45), n):
            d = (pts[min(i + 1, n - 1)] - pts[i - 1]).normalized()
            side = d.cross(V((0, 0, 1))).normalized()
            t = (i - n * 0.45) / (n * 0.55)
            ln = 0.25 * (0.55 + 0.45 * math.sin(math.pi * min(1, t + 0.15)))
            for s in (-1, 1): (la if k % 3 else lb).append((pts[i], side * s * 0.9 + d * 0.65 + V((0, 0, 0.12)), ln, 0.032, 0.9, 0, 0.75))
    o.append(leaves(la, 'plant_leaf', along=5)); o.append(leaves(lb, 'plant_leaf2', along=5))
    save(P('plant_palm'), o)


def plant_sansevieria():
    """Snake plants in a long-legged clay pot: upright pointed blades with a light edge."""
    reset(); o = []
    rnd = random.Random(44)
    for k in range(4):
        a = R(45 + 90 * k); c = V((math.cos(a), math.sin(a), 0))
        o.append(stick(c * 0.15 + V((0, 0, 0.3)), c * 0.2, 0.013, 0.01, 'wood_leg'))
    o.append(torus(0.165, 0.008, V((0, 0, 0.2)), 'wood_light', major=28, minor=6))
    parts = []
    pot(parts, 0.17, 0.3, 'pot_clay')
    o += moved(parts, V((0, 0, 0.21)))
    la, lb = [], []
    for k in range(17):
        a = k * 2.4; r = 0.115 * math.sqrt((k + 0.5) / 17)
        d = V((math.cos(a) * 0.13 * r / 0.11, math.sin(a) * 0.13 * r / 0.11, 1))
        h = rnd.uniform(0.5, 0.85) * (1 - r * 2.2)
        p = V((math.cos(a) * r, math.sin(a) * r, 0.47))
        tw = rnd.uniform(-1.5, 1.5)
        lb.append((p, d, h, 0.072, -0.02, tw, 0.62)); la.append((p + V((math.cos(a), math.sin(a), 0)) * 0.0015, d, h * 0.985, 0.054, -0.02, tw, 0.62))
        la.append((p - V((math.cos(a), math.sin(a), 0)) * 0.0015, d, h * 0.985, 0.054, -0.02, tw, 0.62))
    o.append(leaves(la, 'plant_leaf', along=7)); o.append(leaves(lb, 'plant_leaf2', along=7))
    save(P('plant_sansevieria'), o)


# ------------------------------------------------------------------ pantry and vending
def counter(o, d, drawers=False):
    """Pantry base unit, 1 m: plinth, two doors or drawers with pulls, stone top and a tiled splash. Front at y = -0.3."""
    W, D, yc = 0.998, 0.62, 0.15
    f = yc - D / 2
    o.append(box((W, D - 0.06, 0.1), V((0, yc + 0.03, 0.05)), 'fu_dark', 0))
    o.append(box((W, D, 0.76), V((0, yc, 0.48)), 'fu_white', 0.002))
    for s in (-1, 1):
        if drawers and s < 0:
            for z, h in ((0.775, 0.15), (0.55, 0.28), (0.25, 0.28)):
                o.append(box((W / 2 - 0.006, 0.02, h), V((s * W / 4, f - 0.01, z)), 'wood_light', 0.003))
                o.append(box((0.16, 0.018, 0.012), V((s * W / 4, f - 0.028, z + h / 2 - 0.03)), 'fu_black', 0.004))
        else:
            o.append(box((W / 2 - 0.006, 0.02, 0.745), V((s * W / 4, f - 0.01, 0.48)), 'wood_light', 0.003))
            o.append(box((0.012, 0.018, 0.16), V((s * 0.05, f - 0.028, 0.72)), 'fu_black', 0.004))
    o.append(box((W, D + 0.04, 0.035), V((0, yc - 0.02, 0.878)), 'fu_stone', 0.005))
    o.append(box((W, 0.015, 0.5), V((0, yc + D / 2 - 0.008, 1.145)), 'fu_white', 0))
    for k in range(1, 5): d.append(box((W, 0.002, 0.004), V((0, yc + D / 2 - 0.0165, 0.895 + k * 0.1)), 'fu_grey', 0))
    for j in range(5):
        for k in range(6):
            x = -W / 2 + (k + (0.5 if j % 2 else 0)) * 0.2
            if abs(x) < W / 2 - 0.01: d.append(box((0.004, 0.002, 0.1), V((x, yc + D / 2 - 0.0165, 0.945 + j * 0.1)), 'fu_grey', 0))
    return 0.896


def coffee():
    """Pantry unit with a bean-to-cup machine: bean hoppers, touch screen, spouts over a drip tray, milk cooler, a rack of
    cups, a knock-out bin and a coffee in the making."""
    reset(); o = []; d = []
    T = counter(o, d, True)
    x, y = 0.1, 0.12
    o.append(box((0.34, 0.44, 0.09), V((x, y, T + 0.055)), 'fu_black', 0.012))                     # base and drip tray
    o.append(box((0.34, 0.27, 0.42), V((x, y + 0.085, T + 0.3)), 'fu_black', 0.014))
    o.append(box((0.34, 0.44, 0.19), V((x, y, T + 0.425)), 'fu_black', 0.014))
    o.append(box((0.3, 0.006, 0.2), V((x, y - 0.052, T + 0.215)), 'fu_alu', 0.002))
    o.append(screen(0.2, 0.125, V((x, y - 0.2215, T + 0.435)), 'screen_doc', 7))
    o.append(box((0.09, 0.08, 0.05), V((x, y - 0.13, T + 0.31)), 'fu_alu', 0.01))                # spout block
    for s in (-1, 1): o.append(cyl(0.008, 0.03, V((x + s * 0.018, y - 0.14, T + 0.275)), 'fu_chrome', 10, bevel=0))
    for s in (-1, 1):                                                                      # bean hoppers with a lid
        o.append(box((0.145, 0.2, 0.11), V((x + s * 0.08, y + 0.08, T + 0.572)), 'coffee_dark', 0.01))
        o.append(box((0.152, 0.207, 0.016), V((x + s * 0.08, y + 0.08, T + 0.634)), 'fu_dark', 0.005))
    for k in range(9): d.append(box((0.27, 0.005, 0.004), V((x, y - 0.19 + k * 0.014, T + 0.102)), 'fu_chrome', 0))
    o += mug(V((x, y - 0.14, T + 0.104)), 'fu_white')
    for s in (-1, 1): d.append(cyl(0.0022, 0.08, V((x + s * 0.018, y - 0.14, T + 0.225)), 'coffee_dark', 6, bevel=0))
    d.append(box((0.02, 0.003, 0.02), V((x + 0.135, y - 0.222, T + 0.38)), 'fu_alu', 0.001))
    d.append(cyl(0.006, 0.02, V((x - 0.13, y - 0.1, T + 0.32)), 'fu_chrome', 8, bevel=0))           # steam wand
    d.append(tube_path(smooth([V((x - 0.13, y - 0.1, T + 0.31)), V((x - 0.135, y - 0.115, T + 0.24)), V((x - 0.13, y - 0.13, T + 0.17))], 3), 0.005, 'fu_chrome', 7))
    o.append(box((0.17, 0.3, 0.33), V((x + 0.285, y + 0.05, T + 0.165)), 'fu_alu', 0.01))          # milk cooler
    o.append(box((0.14, 0.004, 0.2), V((x + 0.285, y - 0.102, T + 0.19)), 'fu_glass', 0))
    d.append(box((0.012, 0.014, 0.16), V((x + 0.225, y - 0.108, T + 0.19)), 'fu_chrome', 0.003))
    d.append(screen(0.04, 0.02, V((x + 0.285, y - 0.1025, T + 0.06)), 'screen_meter', 3))
    d.append(tube_path(smooth([V((x + 0.21, y - 0.02, T + 0.28)), V((x + 0.185, y - 0.06, T + 0.33)), V((x + 0.05, y - 0.13, T + 0.33))], 4), 0.004, 'fu_white', 6))
    # cups: stacks upside down on a mat, a glass jar of sugar sticks, a box of tea
    o.append(slab(0.2, 0.34, 0.006, V((-0.28, 0.14, T + 0.003)), 'fu_black', 0.015, 0.001, 3))
    for i in range(2):
        for j in range(4):
            c = V((-0.325 + i * 0.09, 0.02 + j * 0.083, T + 0.006))
            for k in range(2 if (i + j) % 3 else 1): o.append(lathe([(0.039, 0), (0.039, 0.05), (0.028, 0.08), (0.001, 0.081)], c + V((0, 0, k * 0.082)), ('fu_white', 'fu_teal')[(i * 3 + j) % 4 == 0], 12))
    save(P('coffee'), o)
    save(P('coffee_detail'), d)


def microwave():
    """Pantry unit with a sink and tap, a microwave on a shelf, a kettle and the washing-up things."""
    reset(); o = []; d = []
    T = counter(o, d)
    # microwave with its window, handle and keypad
    x, y, z = 0.2, 0.2, T + 0.155
    o.append(box((0.5, 0.36, 0.29), V((x, y, z)), 'fu_alu', 0.012))
    o.append(box((0.49, 0.012, 0.275), V((x, y - 0.183, z)), 'fu_black', 0.006))
    o.append(box((0.27, 0.004, 0.17), V((x - 0.055, y - 0.19, z)), 'fu_glass', 0.002))
    o.append(box((0.016, 0.024, 0.22), V((x + 0.115, y - 0.205, z)), 'fu_chrome', 0.006))
    d.append(screen(0.07, 0.03, V((x + 0.185, y - 0.1895, z + 0.09)), 'screen_meter', 5))
    for k in range(12): d.append(box((0.018, 0.004, 0.014), V((x + 0.161 + (k % 3) * 0.024, y - 0.19, z + 0.045 - (k // 3) * 0.022)), 'fu_grey', 0.001))
    d.append(cyl(0.016, 0.012, V((x + 0.185, y - 0.194, z - 0.085)), 'fu_chrome', 16, FRONT, 0.002))
    for s in (-1, 1):
        for yy in (-0.12, 0.12): o.append(cyl(0.014, 0.014, V((x + s * 0.2, y + yy, T + 0.007)), 'fu_black', 8, bevel=0))
    # sink with rim, drain and a swan-neck tap
    sx, sy = -0.27, 0.08
    o.append(slab(0.38, 0.38, 0.006, V((sx, sy, T + 0.002)), 'fu_chrome', 0.04, 0.001, 4))
    o.append(slab(0.33, 0.33, 0.006, V((sx, sy, T + 0.003)), 'fu_grey', 0.03, 0.001, 4))
    o.append(slab(0.25, 0.25, 0.003, V((sx, sy, T + 0.0055)), 'fu_dark', 0.03, 0.001, 4))
    d.append(cyl(0.03, 0.004, V((sx, sy, T + 0.008)), 'fu_chrome', 18, bevel=0.001))
    o.append(tube_path(smooth([V((sx, 0.31, T)), V((sx, 0.31, T + 0.26)), V((sx, 0.28, T + 0.34)), V((sx, 0.19, T + 0.34)), V((sx, 0.15, T + 0.27))], 5), 0.011, 'fu_chrome', 10))
    o.append(cyl(0.022, 0.03, V((sx, 0.31, T + 0.015)), 'fu_chrome', 16, bevel=0.003))
    d.append(tube_path([V((sx + 0.015, 0.31, T + 0.09)), V((sx + 0.07, 0.29, T + 0.12))], 0.006, 'fu_chrome', 7))
    # soap bottle, sponge, tea towel over the door pull
    d.append(lathe([(0.03, 0), (0.032, 0.006), (0.032, 0.1), (0.012, 0.125), (0.012, 0.14)], V((sx + 0.15, 0.33, T)), 'fu_green', 14, True))
    d.append(tube_path([V((sx + 0.15, 0.33, T + 0.14)), V((sx + 0.15, 0.33, T + 0.17)), V((sx + 0.15, 0.29, T + 0.168))], 0.004, 'fu_white', 6))
    d.append(box((0.09, 0.055, 0.03), V((sx - 0.14, 0.32, T + 0.015)), 'fu_yellow', 0.006)); d.append(box((0.09, 0.055, 0.008), V((sx - 0.14, 0.32, T + 0.034)), 'fu_green', 0.003))
    o.append(box((0.15, 0.012, 0.3), V((-0.3, -0.178, 0.68)), 'cloth_rust', 0.004))
    # kettle on top of the microwave
    k0 = V((x + 0.1, y, z + 0.146))
    o.append(lathe([(0.075, 0), (0.08, 0.008), (0.076, 0.1), (0.055, 0.17), (0.02, 0.18), (0.001, 0.19)], k0, 'fu_chrome', 20))
    o.append(tube_path(smooth([k0 + V((0.06, 0, 0.155)), k0 + V((0.13, 0, 0.16)), k0 + V((0.13, 0, 0.06)), k0 + V((0.08, 0, 0.03))], 4), 0.01, 'fu_black', 8))
    save(P('microwave'), o)
    save(P('microwave_detail'), d)


def vending():
    """Vending machine: lit glass front with six shelves of snacks, cans and bottles behind spirals, touch panel with card
    reader and coin slot, delivery hatch."""
    reset(); o = []; d = []
    rnd = random.Random(12)
    W, D, H = 0.94, 0.82, 1.88
    f = -D / 2
    for x in (-0.38, 0.38):
        for y in (-0.33, 0.33): o.append(cyl(0.025, 0.06, V((x, y, 0.03)), 'fu_black', 10, bevel=0))
    # body as a frame round the lit box
    gx0, gx1, gz0, gz1 = -0.43, 0.2, 0.56, 1.72
    o.append(box((W, D - 0.24, H - 0.06), V((0, 0.12, 0.06 + (H - 0.06) / 2)), 'fu_red', 0.012))
    o.append(box((W, 0.25, gz0 - 0.06), V((0, f + 0.125, (gz0 + 0.06) / 2)), 'fu_red', 0.012))
    o.append(box((W, 0.25, H - gz1), V((0, f + 0.125, (H + gz1) / 2)), 'fu_red', 0.012))
    o.append(box((gx0 + W / 2, 0.25, gz1 - gz0), V(((gx0 - W / 2) / 2, f + 0.125, (gz0 + gz1) / 2)), 'fu_red', 0.006))
    o.append(box((W / 2 - gx1, 0.25, gz1 - gz0), V(((gx1 + W / 2) / 2, f + 0.125, (gz0 + gz1) / 2)), 'fu_red', 0.012))
    o.append(box((gx1 - gx0, 0.004, gz1 - gz0), V(((gx0 + gx1) / 2, f + 0.246, (gz0 + gz1) / 2)), 'fu_white', 0))
    for x in (gx0 + 0.008, gx1 - 0.008): o.append(box((0.01, 0.01, gz1 - gz0 - 0.03), V((x, f + 0.03, (gz0 + gz1) / 2)), 'glow_shelf', 0))
    o.append(box((gx1 - gx0, 0.03, 0.012), V(((gx0 + gx1) / 2, f + 0.04, gz1 - 0.008)), 'glow_shelf', 0))
    o.append(box((W - 0.08, 0.008, 0.1), V((0, f - 0.002, H - 0.085)), 'fu_white', 0.002))             # lit header
    o.append(box((0.3, 0.004, 0.03), V((-0.24, f - 0.007, H - 0.085)), 'fu_red', 0)); o.append(box((0.16, 0.004, 0.012), V((0.1, f - 0.007, H - 0.085)), 'fu_dark', 0))
    cols = ('fu_orange', 'fu_blue', 'fu_green', 'fu_yellow', 'fu_red', 'fu_teal', 'fu_dark')
    for s in range(6):
        z = gz0 + 0.01 + s * 0.19
        o.append(box((gx1 - gx0, 0.2, 0.01), V(((gx0 + gx1) / 2, f + 0.14, z)), 'fu_alu', 0))
        d.append(box((gx1 - gx0, 0.004, 0.022), V(((gx0 + gx1) / 2, f + 0.04, z + 0.004)), 'fu_dark', 0))
        n = 7 if s < 2 else 5
        for k in range(n):
            x = gx0 + (k + 0.5) * (gx1 - gx0) / n
            m = cols[(k + s * 3) % len(cols)]
            d.append(box((0.03, 0.002, 0.012), V((x, f + 0.037, z + 0.004)), 'fu_paper', 0))
            if s < 2:                                                                       # cans and bottles
                if s == 0: o.append(lathe([(0.026, 0), (0.03, 0.006), (0.03, 0.105), (0.026, 0.115), (0.001, 0.115)], V((x, f + 0.09, z + 0.006)), m, 10))
                else:
                    o.append(lathe([(0.028, 0), (0.03, 0.01), (0.03, 0.1), (0.012, 0.135), (0.012, 0.155), (0.001, 0.156)], V((x, f + 0.09, z + 0.006)), m, 10))
                    d.append(cyl(0.0135, 0.016, V((x, f + 0.09, z + 0.157)), 'fu_white', 10, bevel=0))
            else:                                                                            # bags and bars in a spiral
                w, h = (0.09, 0.13) if s < 5 else (0.055, 0.11)
                o.append(cushion(w, h, 0.035, V((x, f + 0.085, z + 0.008 + h / 2)), m, 0.01, 0.012, FRONT, 3, 3))
                d.append(box((w * 0.6, 0.001, h * 0.25), V((x, f + 0.056, z + 0.02 + h / 2)), cols[(k + s * 3 + 3) % len(cols)], 0))
                sp = [V((x + 0.04 * math.cos(t), f + 0.05 + 0.024 * t / 2, z + 0.05 + 0.04 * math.sin(t))) for t in (i * math.pi / 5 for i in range(28))]
                d.append(tube_path(sp, 0.0022, 'fu_alu', 4))
    o.append(box((gx1 - gx0 + 0.02, 0.008, gz1 - gz0 + 0.02), V(((gx0 + gx1) / 2, f + 0.006, (gz0 + gz1) / 2)), 'aisle_glass', 0))
    # control column
    cx = (gx1 + W / 2) / 2
    o.append(box((0.2, 0.014, 0.9), V((cx, f - 0.004, 1.2)), 'fu_black', 0.006))
    o.append(screen(0.15, 0.2, V((cx, f - 0.0125, 1.5)), 'screen_doc', 9))
    for k in range(12): d.append(box((0.03, 0.006, 0.026), V((cx - 0.045 + (k % 3) * 0.045, f - 0.013, 1.34 - (k // 3) * 0.038)), 'fu_grey', 0.003))
    o.append(box((0.12, 0.03, 0.09), V((cx, f - 0.018, 1.1)), 'fu_dark', 0.008))
    d.append(box((0.07, 0.004, 0.006), V((cx, f - 0.035, 1.085)), 'glow_ok', 0))
    d.append(box((0.004, 0.006, 0.03), V((cx + 0.05, f - 0.0125, 0.98)), 'fu_chrome', 0)); d.append(box((0.03, 0.005, 0.045), V((cx + 0.05, f - 0.0115, 0.98)), 'fu_alu', 0.002))
    d.append(box((0.09, 0.02, 0.05), V((cx - 0.02, f - 0.014, 0.84)), 'fu_alu', 0.004))
    # delivery hatch and toe grille
    o.append(box((0.56, 0.012, 0.22), V((-0.115, f - 0.004, 0.38)), 'fu_black', 0.006)); o.append(box((0.5, 0.012, 0.15), V((-0.115, f - 0.012, 0.375)), 'fu_dark', 0.004, (R(-3), 0, 0)))
    d.append(box((0.16, 0.003, 0.02), V((-0.115, f - 0.022, 0.42)), 'fu_grey', 0.001))
    for k in range(5): d.append(box((W - 0.16, 0.006, 0.008), V((0, f - 0.002, 0.11 + k * 0.022)), 'fu_black', 0))
    save(P('vending'), o)
    save(P('vending_detail'), d)


# ------------------------------------------------------------------ security, halls and lab
def terminal():
    """Security workstation in one cell: a small desk with a camera screen, a second screen, keyboard, PTZ joystick, desk
    phone and the PC in a holder."""
    reset(); o = []; d = []
    W, D = 0.96, 0.7
    o.append(slab(W, D, 0.026, V((0, 0, 0.747)), 'wood_white', 0.02, 0.004, 3))
    for x in (-0.44, 0.44):
        o.append(box((0.04, 0.56, 0.03), V((x, 0, 0.016)), 'fu_dark', 0.006)); o.append(box((0.04, 0.05, 0.7), V((x, 0.1, 0.38)), 'fu_dark', 0.006))
    o.append(box((0.84, 0.02, 0.4), V((0, 0.16, 0.5)), 'fu_dark', 0.004))
    o.append(box((0.17, 0.4, 0.38), V((0.31, -0.02, 0.5)), 'fu_black', 0.008))
    for k in range(6): d.append(box((0.11, 0.003, 0.006), V((0.31, -0.222, 0.62 - k * 0.016)), 'fu_grey', 0))
    d.append(cyl(0.008, 0.005, V((0.37, -0.222, 0.66)), 'glow_ok', 10, FRONT, 0))
    o += arm(V((0, 0.25, 0.76)), [(-0.24, -0.04, 0.3), (0.24, -0.04, 0.3)])
    o += monitor(V((-0.235, 0.215, 0.76)), 0.46, 0.28, 10, 2, 'screen_cctv', z=0.3)
    o += monitor(V((0.235, 0.215, 0.76)), 0.46, 0.28, -10, 6, 'screen_log', z=0.3)
    o += keyboard(V((-0.08, -0.16, 0.76)), w=0.36)
    o.append(box((0.13, 0.13, 0.03), V((0.24, -0.16, 0.775)), 'fu_dark', 0.008)); o.append(cyl(0.01, 0.06, V((0.24, -0.15, 0.815)), 'fu_black', 10, (R(8), 0, 0), 0.002)); o.append(cyl(0.018, 0.02, V((0.24, -0.154, 0.85)), 'fu_black', 12, (R(8), 0, 0), 0.006))
    for k in range(4): d.append(cyl(0.007, 0.006, V((0.195 + k * 0.03, -0.205, 0.792)), ('fu_grey', 'fu_grey', 'fu_grey', 'fu_red')[k], 10, bevel=0.001))
    o.append(box((0.15, 0.17, 0.035), V((-0.38, -0.1, 0.778)), 'fu_black', 0.008, (R(6), 0, 0))); o.append(box((0.045, 0.18, 0.03), V((-0.42, -0.1, 0.805)), 'fu_dark', 0.01, (R(6), 0, 0)))
    for k in range(12): d.append(box((0.014, 0.011, 0.004), V((-0.375 + (k % 3) * 0.02, -0.07 - (k // 3) * 0.018, 0.799 - (k // 3) * 0.0015)), 'fu_grey', 0.001))
    d.append(tube_path(smooth([V((-0.42, -0.18, 0.79)), V((-0.43, -0.25, 0.768)), V((-0.36, -0.26, 0.766)), V((-0.33, -0.2, 0.768))], 4), 0.004, 'fu_black', 6))
    d += mug(V((0.42, 0.06, 0.76)), 'fu_blue')
    save(P('terminal'), o)
    save(P('terminal_detail'), d)


def crash_cart():
    """Crash cart for the halls: trolley with a monitor on a pole, keyboard tray, drawers with spare parts, a hook with
    cables and a bin, big castors with brakes."""
    reset(); o = []; d = []
    W, D = 0.62, 0.5
    for x in (-0.27, 0.27):
        for y in (-0.21, 0.21):
            o.append(box((0.03, 0.03, 0.84), V((x, y, 0.54)), 'fu_alu', 0.005))
            for dx in (-0.012, 0.012): o.append(cyl(0.05, 0.016, V((x + dx, y, 0.05)), 'fu_black', 16, SIDE, 0.004))
            o.append(box((0.045, 0.05, 0.03), V((x, y, 0.11)), 'fu_chrome', 0.005))
            if y < 0: d.append(box((0.03, 0.05, 0.008), V((x, y - 0.05, 0.085)), 'fu_red', 0.002, (R(-15), 0, 0)))
    for z in (0.2, 0.96): o.append(slab(W, D, 0.03, V((0, 0, z)), 'fu_dark' if z > 0.5 else 'fu_grey', 0.03, 0.005, 3))
    for z in (0.24,): o.append(box((W - 0.05, 0.01, 0.05), V((0, -D / 2 + 0.01, z)), 'fu_alu', 0.002))
    o.append(box((W - 0.08, D - 0.06, 0.34), V((0, 0, 0.77)), 'fu_grey', 0.006))
    for k in range(3):
        z = 0.66 + k * 0.11
        o.append(box((W - 0.1, 0.014, 0.1), V((0, -D / 2 + 0.024, z)), 'fu_blue', 0.004)); o.append(box((0.2, 0.014, 0.014), V((0, -D / 2 + 0.01, z + 0.025)), 'fu_alu', 0.004))
        d.append(box((0.09, 0.002, 0.024), V((-0.18, -D / 2 + 0.016, z - 0.02)), 'fu_paper', 0))
    # monitor on a pole, its VGA and USB leads in a loop, keyboard and mouse
    o.append(cyl(0.017, 0.34, V((0, 0.17, 1.14)), 'fu_alu', 14, bevel=0.003)); o.append(cyl(0.04, 0.012, V((0, 0.17, 0.98)), 'fu_alu', 18, bevel=0.003))
    o += monitor(V((0, 0.19, 0.975)), 0.5, 0.31, 0, 8, 'screen_log', z=0.34)
    o += keyboard(V((-0.05, -0.12, 0.975)), w=0.38); o.append(cushion(0.055, 0.095, 0.033, V((0.22, -0.11, 0.992)), 'fu_black', 0.004, 0.016, nx=4, ny=5))
    for k, (m, r) in enumerate((('fu_blue', 0.075), ('fu_black', 0.068), ('fu_yellow', 0.06))):
        c = V((0.305 + 0.012 * k, 0.05, 0.74 - 0.01 * k))
        for j in range(2): d.append(torus(r - 0.008 * j, 0.0045, c + V((0.006 * j, 0, 0)), m, SIDE, 24, 5))
    d.append(tube_path(smooth([V((0.285, 0.05, 0.84)), V((0.345, 0.05, 0.84)), V((0.35, 0.05, 0.86))], 3), 0.005, 'fu_chrome', 6))
    d.append(tube_path(smooth([V((0.06, 0.16, 1.3)), V((0.12, 0.2, 1.18)), V((0.16, 0.22, 1.02)), V((0.26, 0.22, 0.98)), V((0.31, 0.12, 0.86)), V((0.31, 0.06, 0.82))], 4), 0.005, 'fu_black', 6))
    # lower shelf: a box of spare drives and a tool case
    o.append(box((0.24, 0.3, 0.16), V((-0.15, 0, 0.295)), 'cloth_sand', 0.004)); o.append(box((0.24, 0.3, 0.14), V((0.14, 0, 0.285)), 'fu_orange', 0.014))
    o.append(box((0.1, 0.03, 0.02), V((0.14, -0.155, 0.31)), 'fu_black', 0.005))
    for k in range(5): d.append(box((0.022, 0.15, 0.1), V((-0.235 + k * 0.042, 0.0, 0.34)), 'fu_alu', 0.002))
    o.append(tube_path(smooth([V((-0.27, 0.235, 0.94)), V((-0.27, 0.3, 0.95)), V((0, 0.305, 0.95)), V((0.27, 0.3, 0.95)), V((0.27, 0.235, 0.94))], 4), 0.011, 'fu_chrome', 8))
    save(P('crash_cart'), o)
    save(P('crash_cart_detail'), d)


def camera_dome():
    """Ceiling dome camera on a short pendant: mount plate, trim ring, smoked dome with the camera module inside its edge."""
    reset(); o = []
    o.append(cyl(0.06, 0.012, V((0, 0, 2.79)), 'fu_white', 20, bevel=0.003))
    o.append(cyl(0.018, 0.42, V((0, 0, 2.58)), 'fu_white', 14, bevel=0))
    o.append(lathe([(0.03, 0.1), (0.07, 0.085), (0.115, 0.05), (0.122, 0.0), (0.1, -0.006)], V((0, 0, 2.3)), 'fu_white', 28))
    o.append(cyl(0.118, 0.006, V((0, 0, 2.297)), 'fu_grey', 28, bevel=0.002))
    o.append(lathe([(0.001, -0.098), (0.035, -0.092), (0.066, -0.072), (0.088, -0.04), (0.095, 0)], V((0, 0, 2.295)), 'fu_glass', 26))
    o.append(cyl(0.032, 0.02, V((0.05, -0.045, 2.245)), 'fu_black', 14, (R(125), 0, R(48)), 0.004))
    o.append(box((0.008, 0.004, 0.008), V((0, -0.123, 2.312)), 'glow_alert', 0))
    for k in range(3):
        a = R(30 + 120 * k); o.append(cyl(0.005, 0.004, V((0.108 * math.cos(a), 0.108 * math.sin(a), 2.293)), 'fu_chrome', 8, bevel=0))
    save(P('camera_dome'), o)


def glass_lodge():
    """Security lodge, 3 x 2 cells: a glazed booth on a panelled base, counter with a pass tray and an intercom, desk with
    two screens, guard's chair, downlights in the roof and a red line round it."""
    reset(); o = []; d = []
    W, D, H = 2.94, 1.9, 2.42
    hx, hy = W / 2, D / 2
    o.append(box((W - 0.02, D - 0.02, 0.03), V((0, 0, 0.015)), 'fu_dark', 0.004))
    # base panels on three sides, the back (door side) open on the left
    for c, s in ((V((0, -hy + 0.04, 0.53)), (W, 0.08, 1.0)), (V((-hx + 0.04, 0, 0.53)), (0.08, D, 1.0)), (V((hx - 0.04, 0, 0.53)), (0.08, D, 1.0)), (V((0.5, hy - 0.04, 0.53)), (W - 1.0, 0.08, 1.0))):
        o.append(box(s, c, 'wood_walnut', 0.006))
    for k in range(9): o.append(box((0.012, 0.006, 0.88), V((-hx + 0.3 + k * 0.293, -hy - 0.002, 0.55)), 'fu_brass', 0))
    # posts, rails, roof with a red line and downlights
    for x in (-hx + 0.03, hx - 0.03):
        for y in (-hy + 0.03, hy - 0.03): o.append(box((0.05, 0.05, H - 0.1), V((x, y, H / 2)), 'fu_dark', 0.005))
    for x in (-0.49, 0.49): o.append(box((0.035, 0.035, H - 1.1), V((x, -hy + 0.03, 1.66)), 'fu_dark', 0.004))
    o.append(box((0.05, 0.05, H - 0.1), V((-0.5, hy - 0.03, H / 2)), 'fu_dark', 0.005))
    for s in (-1, 1):
        o.append(box((W + 0.06, 0.12, 0.09), V((0, s * (hy - 0.03), H - 0.03)), 'fu_dark', 0.008)); o.append(box((0.12, D + 0.06, 0.09), V((s * (hx - 0.03), 0, H - 0.03)), 'fu_dark', 0.008))
        o.append(box((W + 0.066, 0.006, 0.014), V((0, s * (hy + 0.031), H - 0.05)), 'glow_alert', 0)); o.append(box((0.006, D + 0.066, 0.014), V((s * (hx + 0.031), 0, H - 0.05)), 'glow_alert', 0))
    for x in (-0.49, 0.49):
        o.append(box((0.07, D - 0.1, 0.06), V((x, 0, H - 0.03)), 'fu_dark', 0.006))
        for y in (-0.45, 0.45): o.append(box((0.04, 0.5, 0.008), V((x, y, H - 0.064)), 'lamp', 0))
    o.append(box((W - 0.16, D - 0.16, 0.012), V((0, 0, H - 0.01)), 'aisle_glass', 0))
    # glass: front with a speak-through, sides, back
    zg, hg = (1.03 + H - 0.1) / 2, H - 0.1 - 1.03
    for x in (-0.98, 0, 0.98): o.append(box((0.94, 0.014, hg - (0.16 if x == 0 else 0)), V((x, -hy + 0.03, zg + (0.08 if x == 0 else 0))), 'aisle_glass', 0))
    for s in (-1, 1): o.append(box((0.014, D - 0.1, hg), V((s * (hx - 0.03), 0, zg)), 'aisle_glass', 0))
    o.append(box((W - 1.03, 0.014, hg), V((0.5, hy - 0.03, zg)), 'aisle_glass', 0))
    # counter over the front panel, pass tray, intercom, badge reader
    o.append(slab(W, 0.34, 0.035, V((0, -hy + 0.06, 1.045)), 'fu_stone', 0.02, 0.005, 3)); o.append(box((0.42, 0.3, 0.008), V((0, -hy + 0.04, 1.066)), 'fu_chrome', 0.003))
    d.append(cyl(0.06, 0.012, V((-0.28, -hy + 0.02, 1.5)), 'fu_chrome', 22, FRONT, 0.003))
    for k in range(12):
        a = k * 2.4; r = 0.045 * math.sqrt((k + 0.5) / 12); d.append(cyl(0.005, 0.003, V((-0.28 + r * math.cos(a), -hy + 0.0125, 1.5 + r * math.sin(a))), 'fu_black', 8, FRONT, 0))
    d.append(box((0.09, 0.03, 0.14), V((0.32, -hy - 0.05, 1.135)), 'fu_black', 0.008, (R(-12), 0, 0))); d.append(box((0.05, 0.004, 0.006), V((0.32, -hy - 0.07, 1.18)), 'glow_cooling', 0))
    # desk inside with two screens, keyboard, phone; visitor badges on a board at the side
    o.append(slab(1.7, 0.56, 0.028, V((0.3, -hy + 0.4, 0.747)), 'wood_light', 0.03, 0.004, 3)); 
    for x in (-0.48, 1.08): o.append(box((0.04, 0.48, 0.72), V((x, -hy + 0.4, 0.37)), 'fu_dark', 0.004))
    inner = []
    inner += monitor(V((-0.33, 0.13, 0)), 0.54, 0.32, 12, 3, 'screen_cctv', False, 0.3); inner += monitor(V((0.33, 0.13, 0)), 0.54, 0.32, -12, 4, 'screen_cctv', False, 0.3)
    inner += keyboard(V((0, -0.13, 0)))
    o += moved(inner, V((0.3, -hy + 0.42, 0.761)), 180)
    d += mug(V((1.0, -hy + 0.45, 0.761)), 'fu_white')
    bd = [box((0.5, 0.02, 0.36), V((0, 0, 1.45)), 'wood_white', 0.004)]
    for i in range(5):
        for j in range(2): bd += [box((0.055, 0.004, 0.08), V((-0.19 + i * 0.095, -0.014, 1.52 - j * 0.15)), ('fu_teal', 'fu_orange')[j], 0.001), box((0.035, 0.002, 0.02), V((-0.19 + i * 0.095, -0.017, 1.53 - j * 0.15)), 'fu_paper', 0)]
    d += moved(bd, V((hx - 0.06, 0.15, 0)), -90)
    # guard's chair: simple version of the task chair
    ch = [cushion(0.48, 0.46, 0.07, V((0, 0, 0.43)), 'cloth_grey', 0.008, 0.03, nx=6, ny=6), cushion(0.44, 0.5, 0.06, V((0, 0.22, 0.78)), 'cloth_grey', 0.01, 0.03, (R(82), 0, 0), nx=6, ny=6),
          cyl(0.025, 0.3, V((0, 0, 0.25)), 'fu_black', 12, bevel=0), box((0.05, 0.03, 0.3), V((0, 0.25, 0.53)), 'fu_dark', 0.005)]
    for k in range(5):
        a = R(90 + 72 * k); ch.append(tube_path([V((0, 0, 0.1)), V((0.27 * math.cos(a), 0.27 * math.sin(a), 0.06))], 0.016, 'fu_dark', 6)); ch.append(cyl(0.026, 0.03, V((0.27 * math.cos(a), 0.27 * math.sin(a), 0.026)), 'fu_black', 10, SIDE, 0))
    o += moved(ch, V((0.3, 0.28, 0.03)), 0 + 180)
    save(P('glass_lodge'), o)
    save(P('glass_lodge_detail'), d)


def lab_bench():
    """Research bench, 1.96 m: ESD top on a steel frame with an upright for lights and sockets, an opened server under test,
    oscilloscope, soldering station with a lens lamp, laptop, trays of parts and a cold plate with its hoses."""
    reset(); o = []; d = []
    T = DESK                                                   # people work at it from an office chair
    o.append(slab(1.94, 0.78, 0.035, V((0, 0, T - 0.0175)), 'fu_grey', 0.02, 0.004, 3)); o.append(slab(1.3, 0.5, 0.003, V((-0.2, -0.1, T + 0.0015)), 'fu_teal', 0.02, 0.0005, 3))
    for x in (-0.9, 0.9):
        o.append(box((0.05, 0.05, T - 0.04), V((x, -0.33, (T - 0.04) / 2)), 'fu_alu', 0.005)); o.append(box((0.05, 0.05, 1.78), V((x, 0.34, 0.89)), 'fu_alu', 0.005)); o.append(box((0.04, 0.64, 0.04), V((x, 0, 0.14)), 'fu_alu', 0.004))
    o.append(box((1.76, 0.5, 0.02), V((0, 0.08, 0.17)), 'fu_grey', 0.003))
    o.append(box((1.76, 0.24, 0.02), V((0, 0.24, 1.42)), 'fu_grey', 0.003)); o.append(box((1.7, 0.06, 0.03), V((0, 0.1, 1.74)), 'fu_alu', 0.006)); o.append(box((1.6, 0.035, 0.008), V((0, 0.09, 1.722)), 'lamp', 0))
    for x in (-0.9, 0.9): o.append(box((0.03, 0.28, 0.03), V((x, 0.22, 1.74)), 'fu_alu', 0.004))
    o.append(box((1.7, 0.03, 0.08), V((0, 0.33, 1.1)), 'fu_white', 0.005))                          # socket rail
    for k in range(9): d.append(cyl(0.021, 0.004, V((-0.72 + k * 0.18, 0.314, 1.1)), 'fu_dark', 14, FRONT, 0))
    # opened 2U server: tray, drives, fans, two sockets, memory
    sx, sy = -0.42, 0.02
    o.append(box((0.45, 0.6, 0.006), V((sx, sy, T + 0.008)), 'fu_alu', 0)); 
    for x in (-0.224, 0.224): o.append(box((0.004, 0.6, 0.08), V((sx + x, sy, T + 0.045)), 'fu_alu', 0))
    o.append(box((0.45, 0.004, 0.08), V((sx, sy + 0.3, T + 0.045)), 'fu_alu', 0)); o.append(box((0.43, 0.4, 0.004), V((sx, sy + 0.08, T + 0.016)), 'fu_green', 0))
    for k in range(8): o.append(box((0.05, 0.1, 0.07), V((sx - 0.19 + k * 0.0543, sy - 0.25, T + 0.045)), 'fu_dark', 0.002)); d.append(box((0.036, 0.003, 0.012), V((sx - 0.19 + k * 0.0543, sy - 0.301, T + 0.06)), 'fu_grey', 0)); d.append(box((0.006, 0.003, 0.006), V((sx - 0.205 + k * 0.0543, sy - 0.3015, T + 0.025)), 'glow_ok' if k % 3 else 'glow_cooling', 0))
    for k in range(5): o.append(box((0.07, 0.03, 0.07), V((sx - 0.17 + k * 0.085, sy - 0.16, T + 0.05)), 'fu_black', 0.002)); d.append(cyl(0.029, 0.033, V((sx - 0.17 + k * 0.085, sy - 0.16, T + 0.05)), 'fu_grey', 14, FRONT, 0))
    for s in (-1, 1):
        for k in range(6): o.append(box((0.075, 0.0035, 0.045), V((sx + s * 0.11, sy + 0.0 + k * 0.014, T + 0.045)), 'fu_alu', 0))
        for k in range(8): d.append(box((0.0035, 0.12, 0.03), V((sx + s * 0.11 + (k - 3.5) * 0.009 + (0.07 if k > 3 else -0.07) * 0.6, sy + 0.04, T + 0.034)), 'fu_dark', 0))
    d.append(box((0.12, 0.08, 0.02), V((sx + 0.12, sy + 0.22, T + 0.03)), 'fu_dark', 0.002)); d.append(box((0.03, 0.03, 0.01), V((sx - 0.1, sy + 0.2, T + 0.024)), 'fu_black', 0))
    for k, m in enumerate(('fu_red', 'fu_yellow', 'fu_black')): d.append(tube_path(smooth([V((sx + 0.15 + k * 0.01, sy + 0.18, T + 0.04)), V((sx + 0.05 + k * 0.01, sy + 0.16, T + 0.08)), V((sx - 0.05 + k * 0.01, sy + 0.14, T + 0.05))], 3), 0.0025, m, 5))
    # oscilloscope on the shelf with a probe lead down to the server
    o.append(box((0.36, 0.16, 0.19), V((-0.5, 0.24, 1.53)), 'fu_white', 0.012)); o.append(screen(0.2, 0.13, V((-0.565, 0.1585, 1.54)), 'screen_dash', 21))
    for i in range(3):
        for j in range(3): d.append(cyl(0.009, 0.012, V((-0.42 + i * 0.033, 0.154, 1.58 - j * 0.04)), 'fu_grey', 12, FRONT, 0.002))
    for k, m in enumerate(('fu_yellow', 'fu_teal', 'fu_red', 'fu_blue')): d.append(cyl(0.008, 0.016, V((-0.63 + k * 0.045, 0.152, 1.452)), m, 10, FRONT, 0))
    d.append(tube_path(smooth([V((-0.63, 0.145, 1.452)), V((-0.64, 0.05, 1.38)), V((-0.66, 0.0, 1.1)), V((-0.55, 0.05, T + 0.1)), V((-0.5, 0.06, T + 0.06))], 5), 0.003, 'fu_black', 6))
    # power supply unit and a tray rack on the other half of the shelf
    o.append(box((0.24, 0.17, 0.13), V((-0.05, 0.24, 1.5)), 'fu_dark', 0.008)); d.append(screen(0.09, 0.05, V((-0.1, 0.1545, 1.52)), 'screen_meter', 4))
    for k, m in enumerate(('fu_red', 'fu_black', 'fu_green')): d.append(cyl(0.009, 0.018, V((-0.08 + k * 0.03, 0.147, 1.46)), m, 10, FRONT, 0))
    for i in range(5):
        for j in range(2): o.append(box((0.1, 0.15, 0.07), V((0.3 + i * 0.112, 0.24, 1.47 + j * 0.078)), ('fu_blue', 'fu_orange')[(i + j) % 2], 0.004)); d.append(box((0.05, 0.002, 0.022), V((0.3 + i * 0.112, 0.164, 1.46 + j * 0.078)), 'fu_paper', 0))
    # laptop, soldering station, lens lamp
    o += moved(laptop_parts(V((0, 0, 0)), seed=17, content='screen_log'), V((0.38, -0.06, T)), -8)
    o.append(box((0.11, 0.14, 0.1), V((0.8, 0.12, T + 0.05)), 'fu_blue', 0.008)); d.append(screen(0.06, 0.03, V((0.8, 0.0485, T + 0.07)), 'screen_meter', 8)); d.append(cyl(0.012, 0.014, V((0.8, 0.045, T + 0.03)), 'fu_black', 14, FRONT, 0.002))
    d.append(tube_path([V((0.8, -0.1, T + 0.03)), V((0.8, -0.02, T + 0.09))], 0.016, 'fu_dark', 10)); d.append(tube_path([V((0.8, -0.16, T + 0.0)), V((0.8, -0.04, T + 0.075))], 0.006, 'fu_orange', 8))
    d.append(tube_path(smooth([V((0.88, 0.34, 1.3)), V((0.84, 0.2, 1.42)), V((0.72, 0.0, 1.36)), V((0.68, -0.06, 1.28))], 4), 0.008, 'fu_white', 8)); d.append(torus(0.07, 0.014, V((0.68, -0.1, 1.27)), 'fu_white', (R(25), 0, 0), 24, 8)); d.append(cyl(0.062, 0.006, V((0.68, -0.1, 1.27)), 'aisle_glass', 20, (R(25), 0, 0), 0))
    # lower shelf: a cold-plate loop test rig and boxes
    o.append(box((0.4, 0.34, 0.26), V((-0.55, 0.08, 0.31)), 'fu_dark', 0.01)); d.append(screen(0.1, 0.06, V((-0.62, -0.0925, 0.36)), 'screen_meter', 12))
    for k, m in enumerate(('pipe_blue', 'pipe_red')): o.append(tube_path(smooth([V((-0.42 + k * 0.05, -0.09, 0.3)), V((-0.42 + k * 0.05, -0.2, 0.32)), V((-0.2 + k * 0.05, -0.2, 0.5)), V((-0.12 + k * 0.05, -0.05, 0.6)), V((-0.1 + k * 0.05, 0.34, 0.75))], 5), 0.011, m, 8))
    o.append(box((0.42, 0.34, 0.24), V((0.22, 0.08, 0.3)), 'cloth_sand', 0.005)); o.append(box((0.36, 0.3, 0.3), V((0.68, 0.08, 0.33)), 'cloth_sand', 0.005))
    for x in (0.22, 0.68): d.append(box((0.05, 0.305 if x > 0.5 else 0.345, 0.002), V((x, 0.08, 0.481 if x > 0.5 else 0.421)), 'fu_paper', 0))
    save(P('lab_bench'), o)
    save(P('lab_bench_detail'), d)


kit.PALETTE['pipe_blue'] = ((0.1, 0.3, 0.7, 1), 0.0, 0.5)
kit.PALETTE['pipe_red'] = ((0.7, 0.14, 0.1, 1), 0.0, 0.5)

ALL = (desk, desk_exec, desk_drawers, desk_drawers_exec, desk_laptop, desk_monitor, desk_monitor_left, desk_monitors, desk_things_0, desk_things_1, desk_things_2, desk_things_3,
       desk_things_exec, desk_lamp, desk_lamp_brass, chair, chair_meeting, chair_canteen, table_meeting, table_canteen, cabinet, sofa, plant_ficus, plant_palm,
       plant_sansevieria, coffee, microwave, vending, terminal, crash_cart, camera_dome, glass_lodge, lab_bench)

if __name__ == '__main__':
    only = set(os.environ.get('ONLY', '').split(',')) - {''}
    for f in ALL:
        if not only or f.__name__ in only: f()
