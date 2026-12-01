"""Builds the gates, solar panels and wind turbine (gatehouse, barrier and intercom are in outdoor.py) as .glb files (own models, CC0).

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
})






def ped_gate():
    reset(); o = []
    for x in (-0.45, 0.45):
        o.append(box(gs(0.1, 2.2, 0.1), g(x, 1.1, 0), 'paint_dark', 0.02))
    o.append(box(gs(1.0, 0.08, 0.08), g(0, 2.16, 0), 'paint_dark', 0.02))
    o.append(box(gs(0.8, 0.04, 0.04), g(0, 0.15, 0.03), 'paint_dark', 0.01))                   # door frame
    o.append(box(gs(0.8, 0.04, 0.04), g(0, 2.0, 0.03), 'paint_dark', 0.01))
    for i in range(9):
        o.append(box(gs(0.025, 1.85, 0.025), g(-0.36 + i * 0.09, 1.07, 0.03), 'paint_dark', 0))
    o.append(box(gs(0.14, 0.22, 0.08), g(-0.45, 1.3, 0.09), 'paint_grey', 0.02))               # card reader
    o.append(box(gs(0.08, 0.04, 0.01), g(-0.45, 1.36, 0.135), 'glow_ok', 0))
    o.append(box(gs(0.03, 0.03, 0.14), g(0.32, 1.05, 0.1), 'steel', 0.008))                    # handle
    save(P('ped_gate'), o)






def sliding_gate(cells):
    half = cells / 2; span = cells - 0.12; h = 2.6 if cells > 3 else 2.4
    reset(); o = []
    for x in (-half + 0.07, half - 0.07):
        o.append(box(gs(0.16, h, 0.16), g(x, h / 2, 0), 'paint_dark', 0.02))
        o.append(box(gs(0.2, 0.04, 0.2), g(x, h + 0.02, 0), 'paint_dark', 0.01))
    o.append(box(gs(0.35, 0.7, 0.3), g(half + 0.25, 0.35, 0.25), 'paint_grey', 0.04))        # motor housing
    o.append(box(gs(0.22, 0.14, 0.22), g(half - 0.07, h + 0.1, 0), 'glow_power', 0.03))      # warning light
    o.append(box(gs(span * 2, 0.06, 0.1), g(span / 2, 0.03, 0.12), 'galvanised', 0.01))       # ground rail
    save(P(f'gate_posts_{cells}'), o)
    reset(); o = []
    o.append(box(gs(span, 0.1, 0.08), g(0, h - 0.2, 0.12), 'paint_dark', 0.02))
    o.append(box(gs(span, 0.16, 0.1), g(0, 0.18, 0.12), 'paint_dark', 0.02))
    bars = int(span / 0.2)
    for i in range(bars + 1):
        o.append(box(gs(0.04, h - 0.4, 0.04), g(-span / 2 + i * span / bars, (h - 0.1) / 2 + 0.1, 0.12), 'paint_dark', 0.008))
    a = math.atan2(h - 0.4, span)
    o.append(box(gs(math.hypot(span, h) * 0.9, 0.06, 0.05), g(0, (h - 0.1) / 2 + 0.1, 0.12), 'paint_dark', 0.01, (0, a, 0)))
    o.append(box(gs(span, 0.06, 0.09), g(0, h - 0.1, 0.12), 'accent_power', 0.01))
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








if __name__ == '__main__':
    only = set(os.environ.get('ONLY', '').split(',')) - {''}
    fns = [ped_gate, lambda: sliding_gate(3), lambda: sliding_gate(6),
           solar_panel, wind_tower, wind_rotor, roof_unit]
    for f in fns:
        if not only or f.__name__ in only:
            f()
