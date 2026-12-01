"""Builds the lobby furniture: the reception counter, the logo wall, the speed gate (body + glass flap), the check-in
kiosk and the guard podium.

    python3 tools/models/blender/lobby.py game/assets/models/made

Models face -Y in Blender (+Z, the front, in Godot) and are centred on their footprint. The counter (3 x 1 cells)
has the receptionist's work top at the front and the high visitor ledge at the back; the logo wall (3 x 1) is a
walnut slat wall with an empty dark plate where the game puts the company logo and name; the speed gate (1 x 1) is
two stainless cabinets with the passage along Y, its glass flaps are a separate model hinged at their origin
(speed_gate_flap, swinging open by turning about Z); the kiosk and the podium (1 x 1) are used from the front.
"""
import os, sys, math
sys.path.insert(0, os.path.dirname(__file__))
from kit import *
from mathutils import Vector as V

PALETTE.update({
    'oak': ((0.62, 0.45, 0.28, 1), 0.0, 0.55),
    'walnut': ((0.3, 0.19, 0.11, 1), 0.0, 0.5),
    'solid_white': ((0.93, 0.92, 0.9, 1), 0.0, 0.3),
    'satin_steel': ((0.7, 0.71, 0.72, 1), 0.9, 0.28),
    'aisle_glass': ((0.62, 0.86, 0.95, 1), 0.0, 0.05),   # the game swaps in a see-through material
})

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

_screen_no = [0]


def screen(w, h, loc, kind, yaw=0.0, tilt=0.0):
    """A lit screen surface facing -Y (turned by yaw about Z and tilted back by tilt)."""
    bpy.ops.mesh.primitive_plane_add(size=1, location=loc, rotation=(math.radians(90) - tilt, 0, yaw))
    ob = bpy.context.view_layer.objects.active
    ob.scale = (w, h, 1)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    n = _screen_no[0]; _screen_no[0] += 1
    for d in ob.data.uv_layers.active.data:
        d.uv = (d.uv[0] + n, d.uv[1])
    ob.data.materials.append(material('screen_' + kind, (0.05, 0.08, 0.1, 1), 0, 0.2))
    return ob


def monitor(o, w, h, loc, kind, yaw=0.0, tilt=0.0, stand=None):
    fwd = V((math.sin(yaw), -math.cos(yaw), 0))
    o.append(box((w + 0.024, 0.03, h + 0.024), loc, 'paint_dark', 0.004, (-tilt, 0, yaw)))
    o.append(screen(w, h, loc + fwd * 0.016, kind, yaw, tilt))
    if stand is not None:
        back = loc - fwd * 0.035
        o.append(box((0.04, 0.03, loc.z - stand), V((back.x, back.y, (loc.z + stand) / 2)), 'dark_steel', 0.005, (0, 0, yaw)))
        o.append(box((0.2, 0.15, 0.012), V((back.x, back.y, stand + 0.006)), 'dark_steel', 0.004, (0, 0, yaw)))


def reception_desk():
    """Two-tier counter, 3 m: the receptionist works at the low top on the front (-Y), visitors lean on the high ledge
    at the back (+Y). Oak slat front towards the visitors with an amber kick light, white solid-surface tops, two
    monitors, a badge printer with cards, a desk phone, a visitor sign-in tablet on the ledge and a bell."""
    reset(); o = []; _screen_no[0] = 0
    W = 2.9
    # low work top for the receptionist
    o.append(box((W, 0.62, 0.04), V((0, -0.14, 0.74)), 'solid_white', 0.01))
    o.append(box((W - 0.06, 0.04, 0.7), V((0, 0.15, 0.37)), 'paint_light', 0.004))                       # inner panel
    for x in (-W / 2 + 0.03, W / 2 - 0.03):
        o.append(box((0.04, 0.6, 0.72), V((x, -0.14, 0.36)), 'paint_light', 0.006))
    o.append(box((0.45, 0.5, 0.6), V((W / 2 - 0.3, -0.12, 0.33)), 'paint_light', 0.006))                 # drawer pedestal
    for k in range(3):
        o.append(box((0.4, 0.01, 0.17), V((W / 2 - 0.3, -0.375, 0.15 + k * 0.19)), 'paint_white', 0.003))
        o.append(box((0.12, 0.012, 0.012), V((W / 2 - 0.3, -0.385, 0.2 + k * 0.19)), 'satin_steel', 0.003))
    # high front towards the visitors: oak slats on a walnut core, white ledge on top, amber kick light
    o.append(box((W + 0.06, 0.18, 1.06), V((0, 0.3, 0.55)), 'walnut', 0.01))
    n = 29
    for k in range(n):
        x = -W / 2 + (k + 0.5) * (W / n)
        o.append(box((W / n - 0.03, 0.03, 0.92), V((x, 0.405, 0.58)), 'oak', 0.004))
    o.append(box((W + 0.14, 0.36, 0.05), V((0, 0.29, 1.105)), 'solid_white', 0.012))
    o.append(box((W + 0.02, 0.02, 0.018), V((0, 0.42, 0.07)), 'glow_power', 0))
    o.append(box((W, 0.06, 0.08), V((0, 0.37, 0.04)), 'paint_dark', 0.004))                                # plinth
    # monitors and keyboards for two receptionists
    for x in (-0.75, 0.55):
        monitor(o, 0.5, 0.29, V((x, -0.02, 1.0)), 'dash', 0, math.radians(8), stand=0.76)
        o.append(box((0.42, 0.14, 0.02), V((x, -0.28, 0.77)), 'paint_dark', 0.004))
        o.append(box((0.06, 0.1, 0.024), V((x + 0.32, -0.28, 0.772)), 'paint_dark', 0.012))
    # badge printer with a stack of cards and a card in the tray
    o.append(box((0.24, 0.32, 0.2), V((-0.1, -0.05, 0.86)), 'paint_grey', 0.02))
    o.append(box((0.18, 0.02, 0.05), V((-0.1, -0.215, 0.83)), 'paint_dark', 0.004))
    o.append(box((0.085, 0.055, 0.004), V((-0.1, -0.25, 0.80)), 'paint_white', 0.001))
    o.append(led((0.01, 0.006, 0.01), V((-0.02, -0.212, 0.92)), 'led_status'))
    o.append(box((0.09, 0.06, 0.03), V((0.12, -0.2, 0.775)), 'paint_white', 0.002))
    # desk phone
    o.append(box((0.2, 0.18, 0.05), V((1.05, -0.2, 0.785)), 'paint_dark', 0.015, (math.radians(-10), 0, 0)))
    o.append(box((0.05, 0.18, 0.04), V((0.98, -0.2, 0.83)), 'rubber', 0.015))
    # on the visitor ledge: a sign-in tablet on a stand, a service bell and a small plant
    o.append(box((0.26, 0.04, 0.18), V((0.2, 0.3, 1.22)), 'paint_dark', 0.01, (math.radians(-20), 0, math.radians(180))))
    tab = screen(0.22, 0.14, V((0.2, 0.32, 1.225)), 'dash', math.radians(180), math.radians(20))
    o.append(tab)
    o.append(cyl(0.05, 0.012, V((-0.6, 0.3, 1.136)), 'satin_steel', 20))
    o.append(cyl(0.045, 0.045, V((-0.6, 0.3, 1.165)), 'satin_steel', 20, bevel=0.02, r2=0.012))
    o.append(cyl(0.06, 0.1, V((1.2, 0.3, 1.18)), 'paint_white', 20))
    o.append(cyl(0.085, 0.12, V((1.2, 0.3, 1.29)), 'paint_green', 10, bevel=0.03))
    save(P('reception_desk'), o)


def logo_wall():
    """Logo wall, 3 m: vertical walnut slats on a dark backing, LED strips top and bottom, a matt dark plate in the
    middle for the company logo, two downlights on a bar above. Stands against the room wall (+Y), facing -Y."""
    reset(); o = []
    W, H = 2.96, 2.55
    y = 0.35
    o.append(box((W, 0.06, H), V((0, y, H / 2)), 'paint_dark', 0.005))
    n = 37
    for k in range(n):
        x = -W / 2 + (k + 0.5) * (W / n)
        o.append(box((W / n - 0.03, 0.04, H - 0.12), V((x, y - 0.05, H / 2)), 'walnut' if k % 5 else 'oak', 0.004))
    # the plate the logo goes on (the game adds the logo and the name in front of it)
    o.append(box((2.3, 0.03, 0.95), V((0, y - 0.085, 1.62)), 'paint_dark', 0.01))
    o.append(box((2.34, 0.01, 0.012), V((0, y - 0.1, 1.105)), 'glow_power', 0))
    # LED washers top and bottom
    o.append(box((W, 0.05, 0.03), V((0, y - 0.09, 0.03)), 'glow_power', 0))
    o.append(box((W, 0.08, 0.06), V((0, y - 0.05, H + 0.03)), 'paint_dark', 0.005))
    o.append(box((W - 0.04, 0.01, 0.015), V((0, y - 0.095, H - 0.005)), 'lamp', 0))
    # two spot lights on short arms
    for x in (-0.75, 0.75):
        o.append(box((0.03, 0.4, 0.03), V((x, y - 0.25, H + 0.02)), 'dark_steel', 0.004))
        o.append(cyl(0.045, 0.12, V((x, y - 0.45, H - 0.02)), 'paint_dark', 16, (math.radians(-35), 0, 0)))
        o.append(cyl(0.035, 0.005, V((x, y - 0.49, H - 0.07)), 'lamp', 16, (math.radians(-35), 0, 0), bevel=0))
    # a low planter bench in front
    o.append(box((W - 0.2, 0.3, 0.32), V((0, y - 0.27, 0.16)), 'oak', 0.01))
    for x in (-1.1, -0.4, 0.35, 1.05):
        o.append(cyl(0.12, 0.16, V((x, y - 0.27, 0.39)), 'paint_green', 10, bevel=0.05))
    save(P('logo_wall'), o)


def speed_gate():
    """Speed gate lane, 1 m: two narrow stainless cabinets along the passage (Y) with black glass tops, a badge reader
    and green/red arrows on both ends. The flaps are separate (speed_gate_flap)."""
    reset(); o = []
    L, Hc = 0.9, 1.0
    for s in (-1, 1):
        x = s * 0.43
        o.append(box((0.12, L, Hc), V((x, 0, Hc / 2)), 'satin_steel', 0.02))
        o.append(box((0.13, L + 0.01, 0.02), V((x, 0, Hc + 0.005)), 'glass', 0.004))
        # sensors along the inner face
        for k in range(5):
            o.append(box((0.004, 0.03, 0.03), V((x - s * 0.062, -0.3 + k * 0.15, 0.72)), 'paint_dark', 0))
        # badge reader on the entry end, arrow lamps on both ends
        o.append(box((0.08, 0.1, 0.015), V((x, -0.3, Hc + 0.022)), 'paint_dark', 0.004))
        o.append(box((0.05, 0.05, 0.004), V((x, -0.3, Hc + 0.031)), 'glow_cooling', 0))
        for e in (-1, 1):
            o.append(box((0.06, 0.004, 0.06), V((x, e * (L / 2 + 0.003), 0.85)), 'glow_ok' if e < 0 else 'glow_alert', 0))
    save(P('speed_gate'), o)
    # one glass flap, hinged at its origin, reaching 0.33 m along +X
    reset(); o = []
    o.append(box((0.33, 0.012, 0.7), V((0.165, 0, 0.62)), 'aisle_glass', 0.004))
    o.append(box((0.02, 0.03, 0.72), V((0.01, 0, 0.62)), 'satin_steel', 0.004))
    save(P('speed_gate_flap'), o)


def checkin_kiosk():
    """Self check-in kiosk: a slim white column with a tilted touch screen at the front, a card reader, a slot where
    the printed visitor badge comes out, and the amber brand light down the side."""
    reset(); o = []; _screen_no[0] = 0
    o.append(box((0.42, 0.3, 0.04), V((0, 0.05, 0.02)), 'paint_dark', 0.01))
    o.append(box((0.36, 0.22, 1.05), V((0, 0.06, 0.56)), 'paint_white', 0.03))
    o.append(box((0.46, 0.1, 0.36), V((0, -0.02, 1.28)), 'paint_white', 0.03, (math.radians(25), 0, 0)))
    o.append(screen(0.38, 0.26, V((0, -0.075, 1.29)), 'dash', 0, math.radians(25)))
    o.append(box((0.12, 0.01, 0.08), V((0.08, -0.06, 0.92)), 'paint_dark', 0.004))
    o.append(box((0.06, 0.006, 0.04), V((0.08, -0.066, 0.92)), 'glow_cooling', 0))
    o.append(box((0.14, 0.02, 0.015), V((-0.08, -0.055, 0.86)), 'paint_dark', 0.003))
    o.append(box((0.085, 0.004, 0.055), V((-0.08, -0.06, 0.82)), 'paint_white', 0.001))
    for s in (-1, 1):
        o.append(box((0.008, 0.18, 0.9), V((s * 0.181, 0.06, 0.55)), 'glow_power', 0))
    save(P('checkin_kiosk'), o)


def guard_podium():
    """Guard podium beside the speed gates: a standing desk with a slanted top, a small CCTV monitor, a radio in its
    charger, a red alarm button and a sign-in book. The guard stands at the front (-Y)."""
    reset(); o = []; _screen_no[0] = 0
    o.append(box((0.8, 0.55, 1.02), V((0, 0.12, 0.51)), 'paint_dark', 0.02))
    o.append(box((0.84, 0.6, 0.04), V((0, 0.1, 1.06)), 'solid_white', 0.01, (math.radians(-8), 0, 0)))
    o.append(box((0.8, 0.01, 0.025), V((0, -0.16, 0.9)), 'glow_alert', 0))
    o.append(box((0.7, 0.02, 0.85), V((0, 0.4, 0.5)), 'walnut', 0.006))
    monitor(o, 0.34, 0.2, V((0.18, 0.28, 1.28)), 'cctv', 0, math.radians(10), stand=1.08)
    o.append(box((0.16, 0.08, 0.03), V((-0.22, 0.15, 1.1)), 'paint_grey', 0.01))
    o.append(box((0.05, 0.035, 0.14), V((-0.22, 0.15, 1.17)), 'rubber', 0.01))
    o.append(cyl(0.004, 0.07, V((-0.21, 0.15, 1.27)), 'rubber', 6, bevel=0))
    o.append(cyl(0.03, 0.02, V((-0.05, 0.25, 1.09)), 'red_paint', 16))
    o.append(box((0.26, 0.2, 0.02), V((-0.05, -0.02, 1.08)), 'paint_white', 0.004, (math.radians(-8), 0, 0)))
    save(P('guard_podium'), o)


if __name__ == '__main__':
    reception_desk(); logo_wall(); speed_gate(); checkin_kiosk(); guard_podium()
