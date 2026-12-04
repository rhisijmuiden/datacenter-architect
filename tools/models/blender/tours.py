"""Builds the models of round Z1 (audits and tours) as .glb files (own models, CC0 like the game).

    python3 tools/models/blender/tours.py game/assets/models/made

Godot coordinates through g()/gs() as in vehicles.py: +Y up, the front faces +Z, every item stands on its footprint
centred on the origin (1 cell = 1 m).

- coach (12 x 2.55 m): a touring coach for school trips: white body with a cyan band and a grey skirt, tinted window
  band with pillars, raked windscreen, destination display, mirrors on arms, roof air conditioning, the entrance door
  on the right (Dutch side), luggage hatches, three axles (twin rear wheels), head- and tail lamps.
- info_stand (1 x 1): an exhibit stand for the viewing gallery and the lobby: a weighted plinth, a slanted column with a
  portrait screen (material screen_dash, which the game animates) and a cyan light strip.
- finding_flag: the auditor's marker: a weighted rubber foot, a thin white pole and a red pennant with a white stripe.
- tier_plaque: the certification plaque beside the lobby entrance: a brushed steel plate with a dark inset band.
- tier_star: one gold star for the plaque (the game puts three or four on it).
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
    'coach_white': ((0.92, 0.93, 0.94, 1), 0.1, 0.28),
    'coach_band': ((0.12, 0.55, 0.7, 1), 0.1, 0.35),
    'coach_skirt': ((0.32, 0.34, 0.37, 1), 0.2, 0.45),
    'trim_black': ((0.03, 0.03, 0.035, 1), 0.0, 0.55),
    'chrome': ((0.85, 0.86, 0.88, 1), 1.0, 0.08),
    'tinted': ((0.06, 0.08, 0.1, 1), 0.3, 0.06),
    'display': ((1.0, 0.62, 0.15, 1), 0.0, 0.4),
    'tail': ((0.85, 0.1, 0.08, 1), 0.0, 0.35),
    'screen_dash': ((0.1, 0.14, 0.2, 1), 0.0, 0.2),
    'flag_red': ((0.82, 0.12, 0.1, 1), 0.0, 0.7),
    'gold': ((0.95, 0.72, 0.28, 1), 1.0, 0.25),
    'brushed': ((0.7, 0.72, 0.74, 1), 0.9, 0.32),
})


def coach():
    reset(); o = []
    L, Wd, H = 12.0, 2.55, 3.45
    zf, zr = L / 2, -L / 2
    # skirt, body and roof
    o.append(box(gs(Wd, 0.75, L - 0.1), g(0, 0.85, 0), 'coach_skirt', 0.06))
    o.append(box(gs(Wd, 2.25, L), g(0, 2.3, 0), 'coach_white', 0.12))
    o.append(box(gs(Wd - 0.12, 0.1, L - 0.3), g(0, 3.45, 0), 'coach_white', 0.05))
    # roof air conditioning pod and escape hatches
    o.append(box(gs(1.6, 0.22, 2.6), g(0, 3.56, 1.2), 'coach_white', 0.08))
    o.append(box(gs(1.5, 0.04, 2.4), g(0, 3.68, 1.2), 'dark_steel', 0.01))
    for z in (-2.5, -4.6):
        o.append(box(gs(0.7, 0.05, 0.7), g(0, 3.52, z), 'paint_light', 0.02))
    # window band with pillars, both sides (the door on the right, -x)
    for sx in (1, -1):
        x = sx * (Wd / 2 + 0.005)
        o.append(box(gs(0.03, 1.0, L - 2.4), g(x, 2.62, -0.5), 'tinted', 0.01))
        for k in range(8):
            o.append(box(gs(0.035, 1.0, 0.09), g(x, 2.62, -0.5 - (L - 2.4) / 2 + 0.6 + k * 1.3), 'trim_black', 0.005))
        # the cyan band under the windows and the luggage hatches
        o.append(box(gs(0.03, 0.16, L - 0.4), g(x, 1.92, 0), 'coach_band', 0.004))
        for k in range(3):
            z = -3.8 + k * 2.4
            o.append(box(gs(0.025, 0.62, 1.9), g(sx * (Wd / 2 + 0.012), 1.0, z), 'coach_skirt', 0.01))
            o.append(box(gs(0.03, 0.04, 0.3), g(sx * (Wd / 2 + 0.03), 1.15, z), 'chrome', 0.005))
    # entrance door on the right at the front, and a second door in the middle
    for z in (zf - 1.0, -0.6):
        o.append(box(gs(0.04, 2.3, 1.0), g(-(Wd / 2 + 0.012), 1.75, z), 'tinted', 0.01))
        o.append(box(gs(0.05, 2.3, 0.05), g(-(Wd / 2 + 0.02), 1.75, z), 'trim_black', 0.005))
    # front: raked windscreen, destination display, grille, lamps, bumper; mirrors on arms
    o.append(box(gs(Wd - 0.12, 1.55, 0.06), g(0, 2.45, zf + 0.02), 'tinted', 0.02, (math.radians(-6), 0, 0)))
    o.append(box(gs(1.6, 0.2, 0.04), g(0, 3.25, zf + 0.04), 'trim_black', 0.01))
    o.append(box(gs(1.4, 0.12, 0.03), g(0, 3.25, zf + 0.06), 'glow_power', 0.005))
    o.append(box(gs(1.5, 0.35, 0.03), g(0, 1.2, zf + 0.02), 'trim_black', 0.01))
    o.append(box(gs(Wd + 0.02, 0.3, 0.16), g(0, 0.62, zf + 0.02), 'coach_skirt', 0.04))
    for sx in (1, -1):
        o.append(box(gs(0.42, 0.14, 0.04), g(sx * 0.92, 0.95, zf + 0.02), 'lamp', 0.02))
        o.append(box(gs(0.05, 0.05, 0.55), g(sx * (Wd / 2 + 0.05), 3.05, zf - 0.15), 'trim_black', 0.01, (0, math.radians(sx * 20), 0)))
        o.append(box(gs(0.08, 0.45, 0.18), g(sx * (Wd / 2 + 0.15), 2.75, zf + 0.12), 'trim_black', 0.02))
    # back: engine grille, tail lamps, rear window, number plate
    o.append(box(gs(Wd - 0.3, 0.9, 0.04), g(0, 2.7, zr - 0.02), 'tinted', 0.01))
    o.append(box(gs(1.8, 0.7, 0.03), g(0, 1.25, zr - 0.02), 'dark_steel', 0.01))
    for r in range(6):
        o.append(box(gs(1.7, 0.02, 0.035), g(0, 0.98 + r * 0.1, zr - 0.035), 'trim_black', 0.002))
    o.append(box(gs(0.52, 0.11, 0.02), g(0, 0.7, zr - 0.03), 'label', 0.004))
    for sx in (1, -1):
        o.append(box(gs(0.16, 0.55, 0.04), g(sx * 1.08, 1.3, zr - 0.02), 'tail', 0.02))
    # wheels: front single, a twin drive axle and a single tag axle
    for sx in (1, -1):
        wheel(o, sx * 1.0, zf - 2.3, 0.52, 0.32)
        wheel(o, sx * 0.98, zr + 3.1, 0.52, 0.32)
        wheel(o, sx * 0.66, zr + 3.1, 0.52, 0.28)
        wheel(o, sx * 1.0, zr + 1.75, 0.5, 0.3)
    save(P('coach'), o)


def info_stand():
    reset(); o = []
    o.append(box(gs(0.62, 0.1, 0.5), g(0, 0.05, 0), 'paint_dark', 0.02))
    o.append(box(gs(0.36, 1.25, 0.16), g(0, 0.72, -0.06), 'paint_dark', 0.03, (math.radians(-6), 0, 0)))
    o.append(box(gs(0.42, 0.66, 0.04), g(0, 1.08, 0.04), 'trim_black', 0.015, (math.radians(-6), 0, 0)))
    o.append(box(gs(0.36, 0.58, 0.01), g(0, 1.08, 0.065), 'screen_dash', 0.003, (math.radians(-6), 0, 0)))
    o.append(box(gs(0.04, 1.1, 0.02), g(0.19, 0.7, 0.03), 'glow_cooling', 0.004, (math.radians(-6), 0, 0)))
    o.append(box(gs(0.3, 0.05, 0.02), g(0, 0.62, 0.05), 'label', 0.004, (math.radians(-6), 0, 0)))
    save(P('info_stand'), o)


def finding_flag():
    reset(); o = []
    o.append(cyl(0.13, 0.05, g(0, 0.025, 0), 'rubber', 18, bevel=0.012))
    o.append(cyl(0.011, 1.55, g(0, 0.8, 0), 'paint_white', 8, bevel=0))
    o.append(box(gs(0.006, 0.26, 0.4), g(0, 1.42, 0.2), 'flag_red', 0.002))
    o.append(box(gs(0.008, 0.04, 0.4), g(0, 1.42, 0.2), 'paint_white', 0.001))
    o.append(cyl(0.02, 0.03, g(0, 1.59, 0), 'flag_red', 10, bevel=0.005))
    save(P('finding_flag'), o)


def tier_plaque():
    reset(); o = []
    o.append(box(gs(0.62, 0.42, 0.025), g(0, 0, 0), 'brushed', 0.008))
    o.append(box(gs(0.56, 0.11, 0.006), g(0, -0.12, 0.014), 'paint_dark', 0.002))
    o.append(box(gs(0.4, 0.025, 0.006), g(0, -0.12, 0.018), 'label', 0.001))
    for sx in (1, -1):
        for sy in (1, -1):
            o.append(cyl(0.012, 0.01, g(sx * 0.27, sy * 0.17, 0.015), 'chrome', 10, (math.radians(90), 0, 0), 0.002))
    save(P('tier_plaque'), o)


def tier_star():
    reset()
    pts = []
    for k in range(10):
        a = math.pi / 2 + k * math.pi / 5
        r = 0.05 if k % 2 == 0 else 0.021
        pts.append((math.cos(a) * r, math.sin(a) * r))
    me = bpy.data.meshes.new('star')
    bm = bmesh.new()
    front = [bm.verts.new((x, -0.006, y)) for x, y in pts]
    back = [bm.verts.new((x, 0.004, y)) for x, y in pts]
    cf = bm.verts.new((0, -0.012, 0)); cb = bm.verts.new((0, 0.004, 0))
    for i in range(10):
        j = (i + 1) % 10
        bm.faces.new((cf, front[i], front[j]))
        bm.faces.new((cb, back[j], back[i]))
        bm.faces.new((front[i], back[i], back[j], front[j]))
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new('star', me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mat('gold'))
    save(P('tier_star'), [ob])


if __name__ == '__main__':
    coach()
    info_stand()
    finding_flag()
    tier_plaque()
    tier_star()
