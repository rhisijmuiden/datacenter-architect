"""Builds the game's own road vehicles as .glb files (CC0 like the game): staff cars, EVs, a delivery van and wheels.

    python3 tools/models/blender/cars.py game/assets/models/made          (ONLY=car_hatch,car_wheel to pick some)

How a car is made:
- The body is one box-modelled control cage lofted through stations along the car (rear to front). Every station is a
  ring of 9 points per side (sill, side, belt, shoulder, roof), so one cage holds bumpers, bonnet, glasshouse and roof.
  A level-2 subdivision surface turns the cage into smooth panels; wheel arches are cut with a boolean afterwards and
  lined with black wheel-house tubs.
- Cage faces get their material from where they are: glass between the pillars, paint on the roof and pillars, black
  trim on the B pillar and along the window line.
- Lamps, grille, number plates (Dutch yellow), door seams and handles are 'decals' shrink-wrapped onto the finished
  body with ray casts, so they follow its curves exactly instead of floating next to it.
- Wheels are separate models (one file per wheel style, axle along x, outer face +x, radius 1): the game scales them
  to the car's tyre size, spins them and steers the front pair.

Materials the game swaps by name: 'body' (paint colour per car, with clearcoat), lamps 'headlight', 'drl',
'taillight', 'brake', 'indicator_l', 'indicator_r', 'reverse' (one lamp shader driven per car), 'car_glass'.
Positions are written in Godot coordinates (y up) through g(); a car's origin is the middle of the ground under it and
it faces +z, so +x is the car's left side ('indicator_l' sits there).
"""
import os, sys, math
sys.path.insert(0, os.path.dirname(__file__))
import bpy, bmesh
import kit
from kit import *
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

kit.PALETTE.update({
    'body': ((0.62, 0.64, 0.66, 1), 0.5, 0.3),
    'car_glass': ((0.05, 0.07, 0.09, 1), 0.3, 0.05),
    'trim_black': ((0.03, 0.03, 0.035, 1), 0.0, 0.55),
    'trim_gloss': ((0.015, 0.015, 0.02, 1), 0.2, 0.12),
    'chrome': ((0.85, 0.86, 0.88, 1), 1.0, 0.08),
    'grille': ((0.02, 0.02, 0.025, 1), 0.3, 0.4),
    'lamp_housing': ((0.25, 0.26, 0.28, 1), 0.9, 0.15),
    'headlight': ((0.9, 0.92, 0.95, 1), 0.2, 0.05),
    'drl': ((0.92, 0.95, 1.0, 1), 0.0, 0.1),
    'taillight': ((0.45, 0.02, 0.03, 1), 0.0, 0.1),
    'brake': ((0.55, 0.03, 0.04, 1), 0.0, 0.1),
    'indicator_l': ((0.7, 0.38, 0.05, 1), 0.0, 0.1),
    'indicator_r': ((0.7, 0.38, 0.05, 1), 0.0, 0.1),
    'reverse': ((0.85, 0.85, 0.85, 1), 0.0, 0.1),
    'plate_nl': ((0.96, 0.78, 0.1, 1), 0.0, 0.4),
    'plate_eu': ((0.05, 0.2, 0.6, 1), 0.0, 0.4),
    'plate_text': ((0.03, 0.03, 0.03, 1), 0.0, 0.5),
    'seam': ((0.01, 0.01, 0.012, 1), 0.0, 0.8),
    'tyre': ((0.035, 0.035, 0.038, 1), 0.0, 0.88),
    'tyre_wall': ((0.05, 0.05, 0.055, 1), 0.0, 0.75),
    'rim_alloy': ((0.72, 0.74, 0.76, 1), 0.95, 0.22),
    'rim_dark': ((0.12, 0.125, 0.13, 1), 0.8, 0.3),
    'rim_steel': ((0.5, 0.52, 0.54, 1), 0.7, 0.45),
    'brake_disc': ((0.42, 0.42, 0.42, 1), 0.9, 0.45),
    'wheel_house': ((0.02, 0.02, 0.02, 1), 0.0, 0.95),
    'interior': ((0.04, 0.04, 0.045, 1), 0.0, 0.8),
})

GLASS, PAINT, TRIM = 'car_glass', 'body', 'trim_black'


def g(x, y, z):
    """A Godot position as a Blender one."""
    return V((x, -z, y))


def gd(x, y, z):
    """A Godot direction as a Blender one."""
    return V((x, -z, y)).normalized()


# ---------------------------------------------------------------- body cage

class Station:
    """One ring of the cage at Godot z: bottom, belt line, top (roof, or bonnet/boot where there is no glass),
    half widths at the belt and at the top, and the material zone of the glasshouse behind this station."""
    def __init__(self, z, bottom, belt, top, hw, hw_top=None, zone=None, sill=None):
        self.z, self.b, self.belt, self.top, self.hw = z, bottom, belt, top, hw
        self.hw_top = hw_top if hw_top is not None else hw * 0.86
        self.zone = zone
        self.sill = sill if sill is not None else bottom + 0.12


def ring(s):
    """Right half of a station ring from the bottom centre round to the top centre (Godot x, y)."""
    b, belt, top, hw, ht = s.b, s.belt, s.top, s.hw, s.hw_top
    glass = top - belt > 0.12
    if glass:
        shoulder = top - min(0.07, (top - belt) * 0.25)
        pts = [(0, b), (hw * 0.93, b), (hw * 0.995, s.sill), (hw * 1.008, (s.sill + belt) / 2), (hw, belt),
               (hw - 0.05, belt + 0.012), (ht, shoulder), (ht * 0.82, top), (0, top + 0.01)]
    else:
        # bonnet or boot: the side rounds over into the lid
        mid = (s.sill + top) / 2
        pts = [(0, b), (hw * 0.93, b), (hw * 0.995, s.sill), (hw * 1.008, mid), (hw, top - 0.035),
               (hw * 0.955, top - 0.008), (hw * 0.84, top), (hw * 0.45, top + 0.01), (0, top + 0.015)]
    return pts


# segment index (between ring points k and k+1): 0 floor, 1 sill, 2 lower side, 3 upper side, 4 side glass, 5 shoulder, 6 roof edge, 7 roof
LEDGE, SIDE_GLASS, ROOF_EDGE, ROOF = 4, 5, 6, 7


def zone_material(zone, seg, roof_glass):
    """Material for a cage face of the glasshouse between two stations, by the zone behind the station."""
    if zone is None or seg < SIDE_GLASS:
        return PAINT
    side = seg == SIDE_GLASS
    if zone == 'c_pillar':
        return PAINT
    if zone in ('windscreen', 'backlight', 'tailgate'):
        return PAINT if side else GLASS                       # A / C / D pillar on the side, glass across the top
    if zone in ('front_door', 'rear_door', 'quarter', 'cab_side'):
        if side:
            return GLASS
        return GLASS if roof_glass and seg == ROOF else PAINT
    if zone == 'b_pillar':
        return 'trim_gloss' if side else (GLASS if roof_glass and seg == ROOF else PAINT)
    if zone == 'blind':                                       # van load space: no windows
        return PAINT
    return PAINT


def cage(stations, roof_glass=False):
    """The control cage as a closed mesh object with per-face materials."""
    bm = bmesh.new()
    mats = [PAINT, GLASS, TRIM, 'trim_gloss']
    rings = []
    for s in stations:
        half = ring(s)
        full = [(-x, y) for (x, y) in reversed(half[1:-1])]
        # order: bottom centre, right side up, top centre, left side down
        pts = half + [(-x, y) for (x, y) in reversed(half[1:-1])]
        rings.append([bm.verts.new(g(x, y, s.z)) for (x, y) in pts])
    n = len(rings[0])
    nh = 9  # points in a half ring incl. both centres
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(n):
            f = bm.faces.new((r0[k], r1[k], r1[(k + 1) % n], r0[(k + 1) % n]))
            # which segment of the half ring this face belongs to (mirror for the left side)
            seg = k if k < nh - 1 else (n - 1 - k)
            m = zone_material(stations[i].zone, seg, roof_glass)
            if m not in mats: mats.append(m)
            f.material_index = mats.index(m)
    for r in (rings[0], rings[-1]):
        f = bm.faces.new(r if r is rings[-1] else list(reversed(r)))
        f.material_index = 0
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new('cage'); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new('cage', me); bpy.context.scene.collection.objects.link(ob)
    for m in mats:
        ob.data.materials.append(mat(m))
    return ob


def wheel_cut(ob, axles, r, width):
    """Cuts round wheel arches through the body at every axle (Godot z), a little bigger than the tyre."""
    for z in axles:
        bpy.ops.mesh.primitive_cylinder_add(vertices=48, radius=r + 0.055, depth=width * 2 + 1, location=g(0, r + 0.01, z),
                                            rotation=(0, math.radians(90), 0))
        cutter = bpy.context.view_layer.objects.active
        mod = ob.modifiers.new('arch', 'BOOLEAN'); mod.operation = 'DIFFERENCE'; mod.object = cutter; mod.solver = 'EXACT'
        apply_all(ob)
        bpy.data.objects.remove(cutter, do_unlink=True)


def make_body(stations, axles, r, width, roof_glass=False, levels=2):
    ob = cage(stations, roof_glass)
    sub = ob.modifiers.new('sub', 'SUBSURF'); sub.levels = levels; sub.render_levels = levels
    apply_all(ob)
    wheel_cut(ob, axles, r, width)
    shade_smooth(ob, 50)
    return ob


# ---------------------------------------------------------------- decals shrink-wrapped onto the body

class Surface:
    def __init__(self, ob):
        dg = bpy.context.evaluated_depsgraph_get()
        self.tree = BVHTree.FromObject(ob, dg)

    def hit(self, origin, direction):
        loc, nrm, _, _ = self.tree.ray_cast(origin, direction, 20)
        return loc, nrm


def decal(surf, corners, axis, m, lift=0.004, depth=0.012, res=(8, 4), bevel=True):
    """
    A thin shell on the body inside the quad 'corners' (four Godot points, counter-clockwise seen from outside),
    projected onto the body along -axis (the Godot direction the decal faces). Returns the object, or None.
    """
    # project straight along the dominant axis (a tilted ray would land the decal off its spot)
    k = max(range(3), key=lambda i: abs(axis[i]))
    d = gd(*[(1 if axis[i] > 0 else -1) if i == k else 0 for i in range(3)])
    c = [g(*p) for p in corners]
    nu, nv = res
    top, back = [], []
    for j in range(nv + 1):
        rowt, rowb = [], []
        for i in range(nu + 1):
            u, v = i / nu, j / nv
            p = c[0].lerp(c[1], u).lerp(c[3].lerp(c[2], u), v)
            loc, nrm = surf.hit(p + d * 3, -d)
            if loc is None:
                return None
            n = nrm if nrm.dot(d) > 0 else -nrm
            rowt.append(loc + n * lift)
            rowb.append(loc - n * depth)
        top.append(rowt); back.append(rowb)
    bm = bmesh.new()
    T = [[bm.verts.new(p) for p in row] for row in top]
    B = [[bm.verts.new(p) for p in row] for row in back]
    for j in range(nv):
        for i in range(nu):
            bm.faces.new((T[j][i], T[j][i + 1], T[j + 1][i + 1], T[j + 1][i]))
    # side walls round the border
    border = [(0, i) for i in range(nu)] + [(j, nu) for j in range(nv)] + [(nv, i) for i in range(nu, 0, -1)] + [(j, 0) for j in range(nv, 0, -1)]
    for idx in range(len(border)):
        j0, i0 = border[idx]; j1, i1 = border[(idx + 1) % len(border)]
        bm.faces.new((T[j0][i0], B[j0][i0], B[j1][i1], T[j1][i1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new('decal'); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new('decal', me); bpy.context.scene.collection.objects.link(ob)
    ob.data.materials.append(mat(m))
    shade_smooth(ob, 35)
    return ob


def front_quad(x0, x1, y0, y1, z=0, slant=0.0):
    """Quad facing +z (front), slant moves the top edge inwards (towards x=0) for swept lamp shapes."""
    return [(x0, y0, z), (x1, y0, z), (x1 - slant, y1, z), (x0 - slant, y1, z)]


def mirror_x(q):
    return [(-x, y, z) for (x, y, z) in reversed(q)]


def side_quad(x, z0, z1, y0, y1, slant=0.0):
    """Quad on the right side (+x), from z0 to z1 (rear to front), slant moves the top front corner back."""
    return [(x, y0, z0), (x, y0, z1), (x, y1, z1 - slant), (x, y1, z0)]


def keep(o, ob):
    if ob is not None:
        o.append(ob)


# ---------------------------------------------------------------- shared details

def plate(o, surf, y, z_dir, w=0.52, h=0.12):
    """Dutch yellow number plate with the blue EU band and a row of dark characters."""
    ax = (0, 0, z_dir)
    zz = 0
    q = [(-w / 2, y - h / 2, zz), (w / 2, y - h / 2, zz), (w / 2, y + h / 2, zz), (-w / 2, y + h / 2, zz)]
    if z_dir < 0: q = mirror_x(q)
    keep(o, decal(surf, q, ax, 'plate_nl', 0.012, 0.02, (4, 1)))
    s = 1 if z_dir > 0 else -1
    eu = [(-w / 2 * s, y - h / 2 + 0.01, 0), (-w / 2 * s + 0.055 * s, y - h / 2 + 0.01, 0), (-w / 2 * s + 0.055 * s, y + h / 2 - 0.01, 0), (-w / 2 * s, y + h / 2 - 0.01, 0)]
    if s < 0: eu = list(reversed(eu))
    keep(o, decal(surf, eu, ax, 'plate_eu', 0.0135, 0.0, (1, 1)))
    for k in range(6):
        x0 = -w / 2 + 0.09 + k * 0.066 + (0.02 if k > 1 else 0) + (0.02 if k > 3 else 0)
        ch = [(x0, y - 0.035, 0), (x0 + 0.04, y - 0.035, 0), (x0 + 0.04, y + 0.035, 0), (x0, y + 0.035, 0)]
        if s < 0: ch = mirror_x(ch)
        keep(o, decal(surf, ch, ax, 'plate_text', 0.0138, 0.0, (1, 1)))


def mirrors(o, x, y, z, paint=PAINT):
    """Door mirrors: a stalk and a rounded housing with the glass facing back, both sides."""
    for s in (-1, 1):
        o.append(box((0.07, 0.05, 0.05), g(s * (x + 0.02), y - 0.03, z), 'trim_black', 0.015))
        h = box((0.2, 0.11, 0.13), g(s * (x + 0.13), y, z - 0.02), paint, 0.045, segs=3)
        o.append(h)
        o.append(box((0.17, 0.012, 0.1), g(s * (x + 0.135), y, z - 0.087), GLASS, 0.004))
        o.append(box((0.08, 0.02, 0.015), g(s * (x + 0.16), y - 0.045, z + 0.02), 'indicator_r' if s < 0 else 'indicator_l', 0.004))


def wipers(o, y, z, hw, slope_deg):
    for x in (-hw * 0.45, hw * 0.12):
        o.append(box((hw * 0.75, 0.012, 0.02), g(x, y, z), 'trim_black', 0.004, (math.radians(-slope_deg * 0.3), 0, math.radians(8))))


def door_details(o, surf, hw, belt, sill, splits, handle_y):
    """Door seams (thin dark grooves) at the given z positions and a handle behind each front edge."""
    for z in splits:
        for s in (-1, 1):
            q = side_quad(s * (hw + 0.3), z - 0.003, z + 0.003, sill + 0.04, belt - 0.015)
            if s < 0: q = [(x, y, zz) for (x, y, zz) in reversed(q)]
            keep(o, decal(surf, q, (s, 0, 0), 'seam', 0.0015, 0.004, (1, 6)))
    for z in splits[1:]:
        for s in (-1, 1):
            q = side_quad(s * (hw + 0.3), z - 0.3, z - 0.15, handle_y - 0.018, handle_y + 0.018)
            if s < 0: q = [(x, y, zz) for (x, y, zz) in reversed(q)]
            keep(o, decal(surf, q, (s, 0, 0), 'chrome', 0.01, 0.01, (3, 1)))


def wheel_houses(o, axles, r, hw, wheel_w):
    """Black tubs inside the arches so the gap round the tyre is dark, not see-through."""
    for z in axles:
        o.append(cyl(r + 0.05, hw * 2 - 0.5, g(0, r + 0.01, z), 'wheel_house', 32, (0, math.radians(90), 0), 0))


def under(o, length, hw, y, z=0):
    o.append(box((hw * 1.8, length * 0.92, 0.04), g(0, y, z), 'trim_black', 0.01))


def headlamps(o, surf, x_in, x_out, y0, y1, z, slant, drl='strip'):
    """Headlight units both sides: a dark chrome housing, the lens, a DRL strip and the front indicator."""
    for s in (1, -1):
        q = front_quad(x_in, x_out, y0, y1, z, slant)
        if s < 0: q = mirror_x(q)
        keep(o, decal(surf, q, (0, 0.15, 1), 'lamp_housing', 0.004, 0.02, (6, 3)))
        w = x_out - x_in
        lens = front_quad(x_in + w * 0.18, x_out - w * 0.1, y0 + (y1 - y0) * 0.22, y1 - (y1 - y0) * 0.2, z, slant * 0.8)
        if s < 0: lens = mirror_x(lens)
        keep(o, decal(surf, lens, (0, 0.15, 1), 'headlight', 0.007, 0.0, (4, 2)))
        if drl == 'strip':
            st = front_quad(x_in + w * 0.05, x_out - w * 0.04, y0 + 0.006, y0 + 0.022, z, 0)
        else:
            st = front_quad(x_out - w * 0.2, x_out - w * 0.06, y0 + 0.01, y1 - 0.01, z, slant * 0.2)
        if s < 0: st = mirror_x(st)
        keep(o, decal(surf, st, (0, 0.1, 1), 'drl', 0.0085, 0.0, (4, 1)))
        ind = front_quad(x_in + w * 0.02, x_in + w * 0.16, y0 + (y1 - y0) * 0.3, y1 - (y1 - y0) * 0.25, z, slant * 0.3)
        if s < 0: ind = mirror_x(ind)
        keep(o, decal(surf, ind, (0, 0.1, 1), 'indicator_l' if s > 0 else 'indicator_r', 0.0085, 0.0, (1, 2)))


def taillamps(o, surf, x_in, x_out, y0, y1, z, wrap=0.0):
    """Rear lights both sides: tail lens, a brake bar inside it, indicator and reversing light."""
    for s in (1, -1):
        q = [(x_out, y0, z), (x_in, y0, z), (x_in, y1, z), (x_out, y1, z)]
        if s < 0: q = mirror_x(q)
        keep(o, decal(surf, q, (0, 0.05, -1), 'taillight', 0.005, 0.02, (5, 2)))
        w = x_out - x_in; h = y1 - y0
        br = [(x_out - w * 0.08, y0 + h * 0.45, z), (x_in + w * 0.35, y0 + h * 0.45, z), (x_in + w * 0.35, y1 - h * 0.12, z), (x_out - w * 0.08, y1 - h * 0.12, z)]
        if s < 0: br = mirror_x(br)
        keep(o, decal(surf, br, (0, 0.05, -1), 'brake', 0.0075, 0.0, (3, 1)))
        ind = [(x_out - w * 0.08, y0 + h * 0.1, z), (x_in + w * 0.5, y0 + h * 0.1, z), (x_in + w * 0.5, y0 + h * 0.38, z), (x_out - w * 0.08, y0 + h * 0.38, z)]
        if s < 0: ind = mirror_x(ind)
        keep(o, decal(surf, ind, (0, 0.05, -1), 'indicator_l' if s > 0 else 'indicator_r', 0.0075, 0.0, (3, 1)))
        rv = [(x_in + w * 0.45, y0 + h * 0.1, z), (x_in + w * 0.08, y0 + h * 0.1, z), (x_in + w * 0.08, y0 + h * 0.38, z), (x_in + w * 0.45, y0 + h * 0.38, z)]
        if s < 0: rv = mirror_x(rv)
        keep(o, decal(surf, rv, (0, 0.05, -1), 'reverse', 0.0075, 0.0, (2, 1)))
        if wrap > 0:   # the lamp runs round the corner onto the side
            sq = side_quad(s * 3, -10, -10 + wrap, y0, y1)
            zr = None


def side_lamp_wrap(o, surf, z0, z1, y0, y1, m='taillight'):
    for s in (1, -1):
        q = side_quad(s * 3, z0, z1, y0, y1)
        if s < 0: q = [(x, y, z) for (x, y, z) in reversed(q)]
        keep(o, decal(surf, q, (s, 0, 0), m, 0.005, 0.02, (2, 2)))


def light_bar_rear(o, surf, hw, y0, y1, z):
    q = [(hw, y0, z), (-hw, y0, z), (-hw, y1, z), (hw, y1, z)]
    keep(o, decal(surf, q, (0, 0.05, -1), 'taillight', 0.006, 0.0, (12, 1)))


def light_bar_front(o, surf, hw, y0, y1, z):
    q = front_quad(-hw, hw, y0, y1, z)
    keep(o, decal(surf, q, (0, 0.1, 1), 'drl', 0.006, 0.0, (12, 1)))


def grille(o, surf, w, y0, y1, slats=5, chrome_frame=True, m='grille'):
    q = front_quad(-w / 2, w / 2, y0, y1)
    keep(o, decal(surf, q, (0, 0.05, 1), m, 0.006, 0.02, (8, 3)))
    if chrome_frame:
        for (a, b) in ((y1 - 0.012, y1), (y0, y0 + 0.012)):
            keep(o, decal(surf, front_quad(-w / 2, w / 2, a, b), (0, 0.05, 1), 'chrome', 0.009, 0.0, (8, 1)))
    for k in range(slats):
        yy = y0 + (y1 - y0) * (k + 0.5) / slats
        keep(o, decal(surf, front_quad(-w / 2 + 0.03, w / 2 - 0.03, yy - 0.005, yy + 0.005), (0, 0.05, 1), 'trim_gloss', 0.0095, 0.0, (8, 1)))


def lower_intake(o, surf, w, y0, y1):
    keep(o, decal(surf, front_quad(-w / 2, w / 2, y0, y1), (0, -0.05, 1), 'grille', 0.004, 0.02, (8, 2)))


def bumper_strip(o, surf, hw, y0, y1, z_dir, m='trim_black'):
    q = [(-hw, y0, 0), (hw, y0, 0), (hw, y1, 0), (-hw, y1, 0)]
    if z_dir < 0: q = mirror_x(q)
    keep(o, decal(surf, q, (0, 0, z_dir), m, 0.004, 0.02, (10, 1)))


def sills(o, surf, hw, z0, z1, y0, y1):
    for s in (1, -1):
        q = side_quad(s * 3, z0, z1, y0, y1)
        if s < 0: q = [(x, y, z) for (x, y, z) in reversed(q)]
        keep(o, decal(surf, q, (s, -0.15, 0), 'trim_black', 0.004, 0.02, (8, 1)))


def belt_trim(o, surf, z0, z1, y, m='chrome'):
    for s in (1, -1):
        q = side_quad(s * 3, z0, z1, y - 0.008, y + 0.008)
        if s < 0: q = [(x, yy, z) for (x, yy, z) in reversed(q)]
        keep(o, decal(surf, q, (s, 0.1, 0), m, 0.004, 0.006, (10, 1)))


def roof_rails(o, x, y, z0, z1):
    for s in (-1, 1):
        o.append(tube_path([g(s * x, y - 0.03, z0), g(s * x, y + 0.035, z0 + 0.12), g(s * x, y + 0.04, z1 - 0.12), g(s * x, y - 0.03, z1)], 0.016, 'rim_dark', 8))


def shark_fin(o, y, z):
    o.append(box((0.05, 0.16, 0.06), g(0, y + 0.03, z), 'body', 0.025, (math.radians(-12), 0, 0), segs=3))


def exhaust(o, x, y, z):
    o.append(cyl(0.035, 0.12, g(x, y, z), 'chrome', 16, (math.radians(90), 0, 0), 0.006))
    o.append(cyl(0.026, 0.13, g(x, y, z), 'trim_black', 12, (math.radians(90), 0, 0), 0))


def interior(o, hw, belt, top, z0, z1):
    """A dark cabin block so the dark glass never shows the sky through the car from low angles."""
    o.append(box((hw * 1.35, z1 - z0, top - belt - 0.1), g(0, (belt + top) / 2 - 0.08, (z0 + z1) / 2), 'interior', 0.05))


# ---------------------------------------------------------------- the cars

def body_stations(L, hw, H, belt, clear, nose, tail, ws_base, ws_top, roof_end, b_z, rear='hatch', deck_end=None, c_w=0.22, hwt=0.82, cowl=None):
    """
    Stations for a car body from its key lines (Godot z rear to front): clearance, bonnet nose and boot/tail heights,
    the windscreen from its base to its top, where the roof ends at the back, the B pillar and the kind of rear
    ('hatch' with a near-upright tailgate, 'notch' with a boot lid, 'fast' with a long sloping rear window).
    Support stations next to every crease keep the subdivided panels crisp where a real car has an edge.
    """
    zr, zf = -L / 2, L / 2
    S = Station
    cowl = cowl if cowl is not None else belt - 0.03
    st = [S(zr, clear + 0.13, belt, tail - 0.03, hw * 0.93, sill=clear + 0.24),
          S(zr + 0.018, clear + 0.09, belt, tail - 0.008, hw * 0.955, sill=clear + 0.21),
          S(zr + 0.06, clear + 0.06, belt, tail, hw * 0.975, sill=clear + 0.2)]
    if rear == 'hatch':
        st += [S(zr + 0.13, clear + 0.03, belt, belt + 0.14, hw * 0.985, hw * 0.9, zone='tailgate', sill=clear + 0.18)]
    else:
        de = deck_end
        st += [S(zr + 0.2, clear + 0.02, belt, tail + 0.01, hw * 0.985, sill=clear + 0.18),
               S(de - 0.12, clear, belt, tail + 0.015, hw, sill=clear + 0.18),
               S(de, clear, belt, belt + 0.13, hw, hw * 0.88, zone='backlight', sill=clear + 0.18)]
        if rear == 'fast':
            st += [S((de + roof_end) / 2, clear, belt, belt + 0.13 + (H - belt - 0.13) * 0.62, hw, hw * 0.84, zone='backlight', sill=clear + 0.18)]
    pillar = 'c_pillar' if rear == 'hatch' else 'rear_door'
    st += [S(roof_end, clear, belt, H - 0.02, hw, hw * hwt, zone=pillar, sill=clear + 0.18),
           S(roof_end + 0.06, clear, belt, H, hw, hw * hwt, zone=pillar, sill=clear + 0.18)]
    if rear == 'hatch':
        st += [S(roof_end + c_w, clear, belt, H, hw, hw * hwt, zone='rear_door', sill=clear + 0.18)]
    st += [S(b_z - 0.05, clear, belt, H, hw, hw * hwt, zone='b_pillar', sill=clear + 0.18),
           S(b_z + 0.05, clear, belt - 0.005, H, hw, hw * hwt, zone='front_door', sill=clear + 0.18),
           S(ws_top - 0.07, clear, belt - 0.015, H - 0.004, hw, hw * hwt, zone='front_door', sill=clear + 0.18),
           S(ws_top, clear, belt - 0.02, H - 0.012, hw, hw * (hwt - 0.01), zone='windscreen', sill=clear + 0.18),
           S((ws_top + ws_base) / 2, clear, belt - 0.025, (H - 0.012 + belt + 0.13) / 2 + 0.015, hw, hw * (hwt - 0.03), zone='windscreen', sill=clear + 0.18),
           S(ws_base, clear, cowl, cowl + 0.13, hw, hw * (hwt + 0.04), zone=None, sill=clear + 0.18),
           S(ws_base + 0.07, clear + 0.005, cowl, cowl - 0.005, hw * 0.995, sill=clear + 0.18),
           S((ws_base + zf) / 2, clear + 0.01, cowl, (cowl + nose) / 2 + 0.015, hw * 0.99, sill=clear + 0.19),
           S(zf - 0.2, clear + 0.04, cowl, nose + 0.012, hw * 0.975, sill=clear + 0.2),
           S(zf - 0.06, clear + 0.07, cowl, nose, hw * 0.95, sill=clear + 0.21),
           S(zf - 0.018, clear + 0.1, cowl, nose - 0.012, hw * 0.925, sill=clear + 0.23),
           S(zf, clear + 0.13, cowl, nose - 0.035, hw * 0.89, sill=clear + 0.25)]
    return st


def stations_between(z0, z1, n, fn):
    return [fn(z0 + (z1 - z0) * i / (n - 1)) for i in range(n)]


# dark bits that look the same share one material, and wheels keep two (tyre, rim)
BODY_ALIAS = {'seam': 'trim_black', 'wheel_house': 'trim_black', 'interior': 'trim_black', 'plate_text': 'trim_black', 'grille': 'trim_gloss'}


def wheel_alias(rim):
    return {'tyre_wall': 'tyre', 'trim_black': 'tyre', 'chrome': rim, 'brake_disc': rim}


def build(name, spec):
    reset(); o = []
    st = spec['stations']
    body = make_body(st, spec['axles'], spec['r'], spec['hw'], spec.get('roof_glass', False))
    o.append(body)
    wheel_houses(o, spec['axles'], spec['r'], spec['hw'], 0.22)
    surf = Surface(body)
    spec['details'](o, surf)
    merge_materials(o, BODY_ALIAS)
    save(P(name), o)


CARS = {
    # name: length, half width, roof, belt, clearance, nose, tail, windscreen base/top, roof end, B pillar, rear, deck end, C pillar,
    #       tyre radius, axles (rear, front), style
    'car_hatch': dict(L=4.25, hw=0.895, H=1.46, belt=0.95, clear=0.17, nose=0.73, tail=0.88, ws_base=1.32, ws_top=0.55, roof_end=-1.8,
                      b_z=-0.32, rear='hatch', c_w=0.24, r=0.32, axles=(-1.345, 1.275), grille='slim', exhaust=1),
    'car_sedan': dict(L=4.85, hw=0.92, H=1.45, belt=0.97, clear=0.16, nose=0.72, tail=0.99, ws_base=1.4, ws_top=0.5, roof_end=-0.95,
                      deck_end=-1.68, b_z=-0.2, rear='notch', r=0.33, axles=(-1.365, 1.495), grille='big', exhaust=2, chrome=True),
    'car_estate': dict(L=4.78, hw=0.915, H=1.49, belt=0.96, clear=0.16, nose=0.72, tail=0.9, ws_base=1.38, ws_top=0.48, roof_end=-2.12,
                       b_z=-0.18, rear='hatch', c_w=0.2, r=0.33, axles=(-1.43, 1.4), grille='big', exhaust=1, rails=True, chrome=True),
    'car_suv': dict(L=4.62, hw=0.94, H=1.68, belt=1.08, clear=0.23, nose=0.92, tail=1.02, ws_base=1.28, ws_top=0.5, roof_end=-1.98,
                    b_z=-0.22, rear='hatch', c_w=0.28, r=0.37, axles=(-1.36, 1.39), grille='tall', exhaust=2, rails=True, cladding=True),
    'car_ev': dict(L=4.72, hw=0.925, H=1.44, belt=0.97, clear=0.15, nose=0.66, tail=0.99, ws_base=1.42, ws_top=0.32, roof_end=-0.78,
                   deck_end=-1.9, b_z=-0.28, rear='fast', r=0.34, axles=(-1.5, 1.38), grille=None, ev=True, roof_glass=True),
    'car_ev_suv': dict(L=4.58, hw=0.93, H=1.62, belt=1.05, clear=0.2, nose=0.82, tail=1.0, ws_base=1.32, ws_top=0.38, roof_end=-1.95,
                       b_z=-0.25, rear='hatch', c_w=0.32, r=0.36, axles=(-1.33, 1.44), grille=None, ev=True, roof_glass=True, cladding=True),
}


def car_details(o, surf, c):
    L, hw, belt, nose, tail, r = c['L'], c['hw'], c['belt'], c['nose'], c['tail'], c['r']
    zf, zr = L / 2, -L / 2
    clear = c['clear']
    ev = c.get('ev', False)
    # front: lamps sweep back over the corners, grille or a closed EV nose with a light bar, lower intake, plate
    hl0, hl1 = nose - 0.15, nose - 0.025
    headlamps(o, surf, hw * 0.42, hw * 0.94, hl0, hl1, zf, 0.08, drl='strip' if c.get('grille') != 'big' else 'edge')
    if ev:
        light_bar_front(o, surf, hw * 0.5, hl1 - 0.022, hl1 - 0.01, zf)
        lower_intake(o, surf, hw * 1.0, clear + 0.17, clear + 0.25)
    else:
        gs_ = c['grille']
        if gs_ == 'slim':
            grille(o, surf, hw * 0.72, hl0 + 0.01, hl1 - 0.01, 2)
            lower_intake(o, surf, hw * 1.1, clear + 0.16, clear + 0.29)
        elif gs_ == 'big':
            grille(o, surf, hw * 0.82, clear + 0.3, hl1 - 0.02, 6)
            lower_intake(o, surf, hw * 1.15, clear + 0.14, clear + 0.24)
        else:
            grille(o, surf, hw * 0.95, clear + 0.34, hl1 - 0.005, 4)
            lower_intake(o, surf, hw * 1.25, clear + 0.17, clear + 0.29)
    bumper_strip(o, surf, hw * 0.93, clear + 0.13, clear + 0.17, 1)
    plate(o, surf, clear + 0.3 if c.get('grille') != 'big' else clear + 0.24, 1)
    # rear: lamps on the corners and wrapping round the side, plate, black diffuser strip
    tl1 = tail - 0.03 if c['rear'] != 'hatch' else belt + 0.1
    tl0 = tl1 - 0.12
    if ev:
        light_bar_rear(o, surf, hw * 0.9, tl1 - 0.04, tl1 - 0.025, zr)
    taillamps(o, surf, hw * 0.55, hw * 0.95, tl0, tl1, zr)
    side_lamp_wrap(o, surf, zr + 0.03, zr + 0.2, tl0 + 0.02, tl1)
    plate(o, surf, tl0 - 0.17, -1)
    bumper_strip(o, surf, hw * 0.9, clear + 0.12, clear + 0.2, -1)
    # sides: mirrors, doors, sills, wipers
    mirrors(o, hw - 0.07, belt + 0.07, c['ws_base'] - 0.32)
    door_details(o, surf, hw, belt, clear + 0.22, [c['ws_base'] - 0.2, c['b_z'], c['roof_end'] + (0.5 if c['rear'] == 'hatch' else 0.0)], belt - 0.08)
    belt_trim(o, surf, c['roof_end'] + (c.get('c_w', 0.22) if c['rear'] == 'hatch' else 0.05), c['ws_top'] - 0.03, belt + 0.02,
              'chrome' if c.get('chrome') else 'trim_gloss')
    sills(o, surf, hw, c['axles'][0] + r + 0.12, c['axles'][1] - r - 0.12, clear + 0.04, clear + 0.14)
    if c.get('cladding'):
        sills(o, surf, hw, c['axles'][0] - r - 0.15, c['axles'][0] + r + 0.15, clear + 0.04, clear + 0.18)
        sills(o, surf, hw, c['axles'][1] - r - 0.15, c['axles'][1] + r + 0.15, clear + 0.04, clear + 0.18)
    wipers(o, belt + 0.0, c['ws_base'] - 0.12, hw, 28)
    if c.get('rails'):
        roof_rails(o, hw * 0.7, c['H'], c['roof_end'] + 0.15, c['ws_top'] - 0.25)
    elif not c.get('roof_glass'):
        shark_fin(o, c['H'] - 0.01, c['roof_end'] + 0.3)
    for k in range(c.get('exhaust', 0)):
        exhaust(o, (-0.55 if k == 0 else 0.55) * hw, clear + 0.1, zr + 0.06)
    interior(o, hw, belt, c['H'] - 0.08, c['roof_end'] + 0.15, c['ws_top'] - 0.15)


def make_car(name):
    c = CARS[name]
    st = body_stations(c['L'], c['hw'], c['H'], c['belt'], c['clear'], c['nose'], c['tail'], c['ws_base'], c['ws_top'], c['roof_end'],
                       c['b_z'], c['rear'], c.get('deck_end'), c.get('c_w', 0.22))
    reset(); o = []
    body = make_body(st, c['axles'], c['r'], c['hw'], c.get('roof_glass', False))
    o.append(body)
    wheel_houses(o, c['axles'], c['r'], c['hw'], 0.22)
    car_details(o, Surface(body), c)
    merge_materials(o, BODY_ALIAS)
    save(P(name), o)


def car_hatch(): make_car('car_hatch')
def car_sedan(): make_car('car_sedan')
def car_estate(): make_car('car_estate')
def car_suv(): make_car('car_suv')
def car_ev(): make_car('car_ev')
def car_ev_suv(): make_car('car_ev_suv')


def van_delivery():
    """A mid-size panel van like the service vans of contractors (5 m, fits a parking bay): short bonnet, blind load space."""
    L, hw, r, H, belt = 5.05, 0.99, 0.35, 1.98, 1.1
    axles = [-1.36, 1.6]
    zr, zf = -L / 2, L / 2
    S = Station
    st = [
        S(zr, 0.5, belt, H - 0.04, hw * 0.96, hw * 0.92, zone='blind', sill=0.62),
        S(zr + 0.05, 0.44, belt, H, hw, hw * 0.95, zone='blind', sill=0.56),
        S(0.3, 0.42, belt, H, hw, hw * 0.95, zone='blind', sill=0.55),
        S(0.4, 0.42, belt, H, hw, hw * 0.94, zone='front_door', sill=0.55),
        S(1.1, 0.42, belt - 0.01, H - 0.01, hw, hw * 0.93, zone='front_door', sill=0.55),
        S(1.2, 0.42, belt - 0.02, H - 0.05, hw, hw * 0.9, zone='windscreen', sill=0.55),
        S(1.5, 0.43, belt - 0.05, (H + belt) / 2 - 0.04, hw, hw * 0.9, zone='windscreen', sill=0.55),
        S(1.78, 0.44, belt - 0.09, belt + 0.11, hw * 0.99, hw * 0.94, sill=0.56),
        S(1.86, 0.44, belt - 0.11, belt - 0.09, hw * 0.98, sill=0.56),
        S(zf - 0.2, 0.45, 0.98, 0.96, hw * 0.96, sill=0.57),
        S(zf - 0.04, 0.47, 0.9, 0.9, hw * 0.92, sill=0.6),
        S(zf, 0.5, 0.86, 0.85, hw * 0.86, sill=0.62),
    ]

    def details(o, surf):
        headlamps(o, surf, 0.46, 0.92, 0.74, 0.86, zf, 0.06)
        grille(o, surf, 0.86, 0.56, 0.72, 4)
        bumper_strip(o, surf, 0.99, 0.4, 0.55, 1)
        plate(o, surf, 0.47, 1)
        # rear: tall light clusters on the pillars, two doors with a centre seam and handles
        for s in (1, -1):
            q = [(0.86, 0.7, zr), (0.72, 0.7, zr), (0.72, 1.2, zr), (0.86, 1.2, zr)]
            if s < 0: q = mirror_x(q)
            keep(o, decal(surf, q, (0, 0, -1), 'taillight', 0.005, 0.02, (1, 4)))
            for (y0, y1, m) in ((0.72, 0.84, 'indicator_l' if s > 0 else 'indicator_r'), (0.86, 0.98, 'reverse'), (1.0, 1.18, 'brake')):
                q = [(0.85, y0, zr), (0.73, y0, zr), (0.73, y1, zr), (0.85, y1, zr)]
                if s < 0: q = mirror_x(q)
                keep(o, decal(surf, q, (0, 0, -1), m, 0.0075, 0.0, (1, 1)))
        keep(o, decal(surf, [(0.004, 0.55, zr), (-0.004, 0.55, zr), (-0.004, H - 0.08, zr), (0.004, H - 0.08, zr)], (0, 0, -1), 'seam', 0.002, 0.004, (1, 8)))
        keep(o, decal(surf, [(0.0, 1.38, zr), (-0.14, 1.38, zr), (-0.14, 1.42, zr), (0.0, 1.42, zr)], (0, 0, -1), 'trim_black', 0.01, 0.01, (2, 1)))
        keep(o, decal(surf, [(-0.15, H - 0.06, zr), (-0.45, H - 0.06, zr), (-0.45, H - 0.03, zr), (-0.15, H - 0.03, zr)], (0, 0.3, -1), 'brake', 0.006, 0.01, (3, 1)))
        plate(o, surf, 0.5, -1)
        bumper_strip(o, surf, 0.98, 0.42, 0.58, -1)
        mirrors(o, hw - 0.04, 1.3, 1.22)
        # sliding side door with its rail and seams
        door_details(o, surf, hw, belt + 0.6, 0.62, [1.22, 0.4, -0.9], 1.08)
        for s in (1, -1):
            q = side_quad(s * 3, -1.0, 0.3, 1.48, 1.5)
            if s < 0: q = [(x, y, zz) for (x, y, zz) in reversed(q)]
            keep(o, decal(surf, q, (s, 0, 0), 'trim_black', 0.006, 0.006, (8, 1)))
        sills(o, surf, hw, axles[0] + 0.42, axles[1] - 0.42, 0.42, 0.6)
        wipers(o, belt - 0.02, 1.68, hw, 30)
        o.append(box((1.4, 2.6, 0.04), g(0, H + 0.03, -0.9), 'rim_dark', 0.01))  # roof rack
        for z in (-2.0, -1.3, -0.6, 0.1):
            o.append(box((1.5, 0.04, 0.04), g(0, H + 0.065, z), 'rim_dark', 0.008))
        o.append(tube_path([g(0.6, H + 0.09, -2.1), g(0.6, H + 0.09, 0.2)], 0.012, 'galvanised', 6))   # ladder on the rack
        o.append(tube_path([g(0.2, H + 0.09, -2.1), g(0.2, H + 0.09, 0.2)], 0.012, 'galvanised', 6))
        for z in range(8):
            o.append(box((0.42, 0.3 / 10, 0.02), g(0.4, H + 0.09, -2.0 + z * 0.3), 'galvanised', 0.004))
        interior(o, hw, belt, H - 0.2, 0.45, 1.2)
    build('van_delivery', dict(stations=st, axles=axles, r=r, hw=hw, details=details))


# ---------------------------------------------------------------- wheels (radius 1, axle along x, outer face +x)

def lathe(profile, m, segs=40, name='lathe'):
    """Revolves (radius, x) pairs round the x axis."""
    bm = bmesh.new()
    rings = []
    for (rr, x) in profile:
        rings.append([bm.verts.new(V((x, math.cos(2 * math.pi * k / segs) * rr, math.sin(2 * math.pi * k / segs) * rr))) for k in range(segs)])
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(segs):
            bm.faces.new((r0[k], r0[(k + 1) % segs], r1[(k + 1) % segs], r1[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    ob.data.materials.append(mat(m))
    shade_smooth(ob, 40)
    return ob


def tyre(o, width=0.66, rim=0.62, wall='tyre_wall'):
    """Tyre of outer radius 1: tread with grooves, rounded shoulders, sidewalls down to the rim."""
    w = width / 2
    prof = [(rim, -w * 0.92), (rim + 0.06, -w), (0.88, -w * 1.02), (0.97, -w * 0.9), (1.0, -w * 0.7), (1.0, w * 0.7), (0.97, w * 0.9), (0.88, w * 1.02), (rim + 0.06, w), (rim, w * 0.92)]
    o.append(lathe(prof, 'tyre', 36, 'tyre'))
    # sidewall lettering ring and tread grooves
    for x in (-w * 1.0, w * 1.0):
        o.append(torus(0.8, 0.012, V((x * 1.02, 0, 0)), wall, (0, math.radians(90), 0), 36, 3))
    for x in (-w * 0.35, w * 0.35):
        o.append(torus(1.0, 0.018, V((x, 0, 0)), 'trim_black', (0, math.radians(90), 0), 36, 3))


def rim_spokes(o, rim, spokes, m, face=0.2, dish=0.08, spoke_w=0.12):
    o.append(lathe([(rim + 0.02, -0.22), (rim + 0.02, face - 0.02), (rim - 0.04, face), (rim - 0.08, face - dish * 0.3)], m, 40, 'barrel'))
    o.append(lathe([(0.2, face + 0.01), (0.16, face + 0.03), (0.0, face + 0.035)], m, 24, 'hub'))
    o.append(cyl(0.05, 0.02, V((face + 0.045, 0, 0)), 'chrome', 16, (0, math.radians(90), 0), 0.005))
    for k in range(spokes):
        a = 2 * math.pi * k / spokes
        c = V((face - dish * 0.5, math.cos(a) * (rim * 0.5 + 0.08), math.sin(a) * (rim * 0.5 + 0.08)))
        o.append(box((0.06, spoke_w, rim - 0.2), c, m, 0.02, (a - math.pi / 2, 0, 0), segs=2))
    for k in range(5):  # wheel nuts
        a = 2 * math.pi * k / 5 + 0.3
        o.append(cyl(0.025, 0.04, V((face + 0.03, math.cos(a) * 0.12, math.sin(a) * 0.12)), 'chrome', 6, (0, math.radians(90), 0), 0))
    o.append(cyl(rim - 0.08, 0.04, V((-0.05, 0, 0)), 'brake_disc', 32, (0, math.radians(90), 0), 0.01))   # disc behind the spokes


def car_wheel():
    reset(); o = []
    tyre(o, 0.66, 0.64)
    rim_spokes(o, 0.64, 5, 'rim_alloy', spoke_w=0.16)
    merge_materials(o, wheel_alias('rim_alloy'))
    save(P('car_wheel'), o)


def car_wheel_dark():
    reset(); o = []
    tyre(o, 0.66, 0.66)
    rim_spokes(o, 0.66, 10, 'rim_dark', spoke_w=0.07)
    merge_materials(o, wheel_alias('rim_dark'))
    save(P('car_wheel_dark'), o)


def car_wheel_aero():
    """EV wheel: a nearly closed aero disc in two tones."""
    reset(); o = []
    tyre(o, 0.68, 0.66)
    o.append(lathe([(0.68, -0.2), (0.68, 0.18), (0.62, 0.21), (0.3, 0.24), (0.0, 0.25)], 'rim_dark', 40, 'disc'))
    for k in range(5):
        a = 2 * math.pi * k / 5
        o.append(box((0.03, 0.22, 0.3), V((0.235, math.cos(a) * 0.42, math.sin(a) * 0.42)), 'rim_alloy', 0.02, (a - math.pi / 2, 0, 0)))
    o.append(cyl(0.08, 0.03, V((0.255, 0, 0)), 'chrome', 16, (0, math.radians(90), 0), 0.005))
    merge_materials(o, wheel_alias('rim_dark'))
    save(P('car_wheel_aero'), o)


def van_wheel():
    """Steel wheel with a plastic hub cap, for the van."""
    reset(); o = []
    tyre(o, 0.62, 0.6)
    o.append(lathe([(0.62, -0.2), (0.62, 0.12), (0.58, 0.14), (0.4, 0.1), (0.3, 0.16), (0.0, 0.17)], 'rim_steel', 40, 'steel'))
    for k in range(8):
        a = 2 * math.pi * k / 8
        o.append(cyl(0.05, 0.03, V((0.115, math.cos(a) * 0.5, math.sin(a) * 0.5)), 'trim_black', 12, (0, math.radians(90), 0), 0))
    o.append(lathe([(0.32, 0.15), (0.3, 0.19), (0.0, 0.21)], 'trim_black', 32, 'cap'))
    merge_materials(o, wheel_alias('rim_steel'))
    save(P('van_wheel'), o)


def truck_wheel():
    """Lorry wheel: deep tyre, polished aluminium rim with ten nuts and a hub cap."""
    reset(); o = []
    tyre(o, 0.76, 0.58)
    o.append(lathe([(0.6, -0.3), (0.6, 0.24), (0.55, 0.27), (0.42, 0.2), (0.3, 0.27), (0.0, 0.29)], 'rim_alloy', 40, 'rim'))
    for k in range(10):
        a = 2 * math.pi * k / 10
        o.append(cyl(0.035, 0.07, V((0.27, math.cos(a) * 0.38, math.sin(a) * 0.38)), 'chrome', 6, (0, math.radians(90), 0), 0))
    for k in range(8):
        a = 2 * math.pi * k / 8 + 0.2
        o.append(cyl(0.045, 0.05, V((0.215, math.cos(a) * 0.5, math.sin(a) * 0.5)), 'trim_black', 10, (0, math.radians(90), 0), 0))
    o.append(lathe([(0.2, 0.27), (0.17, 0.36), (0.06, 0.4), (0.0, 0.4)], 'chrome', 24, 'cap'))
    merge_materials(o, wheel_alias('rim_alloy'))
    save(P('truck_wheel'), o)


if __name__ == '__main__':
    only = set(os.environ.get('ONLY', '').split(',')) - {''}
    for f in (car_hatch, car_sedan, car_estate, car_suv, car_ev, car_ev_suv, van_delivery,
              car_wheel, car_wheel_dark, car_wheel_aero, van_wheel, truck_wheel):
        if not only or f.__name__ in only:
            f()
