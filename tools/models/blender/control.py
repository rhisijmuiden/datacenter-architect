"""Builds the control-room furniture: the security video wall, the NOC video wall and the SOC analyst desk.

    python3 tools/models/blender/control.py game/assets/models/made

Screens are flat panels with the material screen_cctv, screen_dash, screen_map or screen_log; the game swaps in a
shader (World/Screens.cs) that draws live content. Every screen's UVs are a 0..1 square shifted by its number along
U, so each screen shows something different. Models face -Y in Blender (+Z, the front, in Godot) and are centred on
their footprint (NOC and security wall 3 x 1 cells, SOC desk 2 x 1).
"""
import os, sys, math, random
sys.path.insert(0, os.path.dirname(__file__))
from kit import *
from mathutils import Vector as V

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
    m = material('screen_' + kind, (0.05, 0.08, 0.1, 1), 0, 0.2)
    ob.data.materials.append(m)
    return ob


def monitor(o, w, h, loc, kind, yaw=0.0, tilt=0.0, bezel=0.012, depth=0.03, stand=None):
    """A flat-panel monitor: a thin black body with the screen in front, optional stand to the desk below."""
    fwd = V((math.sin(yaw), -math.cos(yaw), 0))
    o.append(box((w + 2 * bezel, depth, h + 2 * bezel), loc, 'paint_dark', 0.004, (-tilt, 0, yaw)))
    o.append(screen(w, h, loc + fwd * (depth / 2 + 0.001), kind, yaw, tilt))
    o.append(box((0.02, 0.004, 0.004), loc + fwd * (depth / 2 + 0.001) + V((w / 2 - 0.02, 0, -h / 2 - bezel / 2)), 'glow_ok', 0, (0, 0, yaw)))
    if stand is not None:
        back = loc - fwd * (depth / 2 + 0.02)
        o.append(box((0.04, 0.03, loc.z - stand), V((back.x, back.y, (loc.z + stand) / 2)), 'dark_steel', 0.005, (0, 0, yaw)))
        o.append(box((0.22, 0.16, 0.012), V((back.x, back.y, stand + 0.006)), 'dark_steel', 0.004, (0, 0, yaw)))


def video_wall(o, cols, rows, sw, sh, base, y, kinds, gap=0.006):
    """A tiled wall of thin-bezel screens on a black frame, with the mounting rails behind."""
    W, H = cols * (sw + gap), rows * (sh + gap)
    o.append(box((W + 0.06, 0.08, H + 0.06), V((0, y + 0.06, base + H / 2)), 'paint_dark', 0.01))
    for r in range(rows):
        for c in range(cols):
            x = -W / 2 + (c + 0.5) * (sw + gap)
            z = base + (r + 0.5) * (sh + gap)
            o.append(box((sw + gap * 0.5, 0.03, sh + gap * 0.5), V((x, y, z)), 'rubber', 0.002))
            o.append(screen(sw - 0.008, sh - 0.008, V((x, y - 0.016, z)), kinds[(r * cols + c) % len(kinds)]))
    return W, H


def desk(o, w, d, y, h=0.74, top='paint_dark'):
    o.append(box((w, d, 0.04), V((0, y, h)), top, 0.008))
    o.append(box((w - 0.04, 0.02, 0.5), V((0, y + d / 2 - 0.05, h - 0.3)), 'paint_grey', 0.004))       # modesty panel
    for x in (-w / 2 + 0.04, w / 2 - 0.04):
        o.append(box((0.05, d - 0.08, h - 0.02), V((x, y, (h - 0.02) / 2)), 'paint_grey', 0.006))


def keyboard(o, loc, yaw=0.0):
    o.append(box((0.44, 0.15, 0.022), loc + V((0, 0, 0.011)), 'paint_dark', 0.004, (0, 0, yaw)))
    for r in range(4):
        o.append(box((0.4, 0.024, 0.006), loc + V((0, -0.05 + r * 0.033, 0.024)), 'dark_steel', 0, (0, 0, yaw)))
    o.append(box((0.06, 0.1, 0.025), loc + V((0.3, 0.0, 0.012)), 'paint_dark', 0.012, (0, 0, yaw)))     # mouse
    o.append(box((0.22, 0.26, 0.003), loc + V((0.3, 0.0, 0.0015)), 'rubber', 0.0, (0, 0, yaw)))          # mouse mat


def noc_wall():
    """NOC: a 4 x 2 video wall of 75" panels (map in the middle, dashboards and logs around), a status ticker,
    a low console with two operator monitors in front, and a cabinet of video controllers underneath."""
    reset(); o = []; _screen_no[0] = 0
    y = 0.3
    o.append(box((2.92, 0.3, 0.62), V((0, y, 0.31)), 'paint_dark', 0.01))                                # base cabinet
    o += louvres(0.6, 0.25, V((-0.9, y - 0.155, 0.3)), '-Y', 6)
    o += louvres(0.6, 0.25, V((0.9, y - 0.155, 0.3)), '-Y', 6)
    for k in range(6):
        o.append(led((0.01, 0.006, 0.01), V((-0.2 + k * 0.08, y - 0.155, 0.5)), 'led_status' if k % 3 else 'led_port'))
    base = 0.7
    W, H = video_wall(o, 4, 3, 0.72, 0.405, base, y,
                      ['dash', 'map', 'map', 'log', 'cctv', 'map', 'map', 'dash', 'dash', 'log', 'dash', 'cctv'])
    o.append(box((W, 0.04, 0.09), V((0, y - 0.01, base + H + 0.08)), 'paint_dark', 0.006))             # ticker housing
    o.append(screen(W - 0.04, 0.06, V((0, y - 0.032, base + H + 0.08)), 'log'))
    # brand trim and speakers on the sides
    o.append(box((W + 0.06, 0.012, 0.02), V((0, y - 0.05, base - 0.04)), 'glow_fiber', 0))
    for s in (-1, 1):
        o.append(box((0.12, 0.1, 0.5), V((s * (W / 2 + 0.1), y, 1.3)), 'paint_dark', 0.02))
        for k in range(3):
            o.append(cyl(0.035, 0.01, V((s * (W / 2 + 0.1), y - 0.052, 1.15 + k * 0.15)), 'rubber', 16, (math.radians(90), 0, 0), 0))
    save(P('noc_wall'), o)


def security_wall():
    """Security control: a 4 x 2 wall of CCTV feeds with an alarm panel, a desk with two consoles (log + dashboard),
    keyboards, a PTZ joystick, a phone and a radio charger with two radios."""
    reset(); o = []; _screen_no[0] = 0
    y = 0.3                                     # well in front of the room wall
    W, H = video_wall(o, 4, 2, 0.68, 0.385, 1.0, y, ['cctv'])
    # alarm panel beside the wall: a small screen and three lamps
    o.append(box((0.14, 0.06, 0.6), V((W / 2 + 0.12, y, 1.38)), 'paint_light', 0.01))
    for k, c in enumerate(('glow_alert', 'glow_power', 'glow_ok')):
        o.append(cyl(0.02, 0.02, V((W / 2 + 0.12, y - 0.035, 1.58 - k * 0.07)), c, 12, (math.radians(90), 0, 0), 0))
    o.append(box((0.1, 0.01, 0.07), V((W / 2 + 0.12, y - 0.032, 1.25)), 'screen', 0))
    o.append(box((0.08, 0.02, 0.08), V((W / 2 + 0.12, y - 0.035, 1.12)), 'red_paint', 0.01))       # panic button
    # desk with consoles
    desk(o, 2.6, 0.62, -0.12)
    for i, (x, kind) in enumerate(((-0.55, 'log'), (0.0, 'cctv'), (0.55, 'dash'))):
        yaw = math.radians(-12 * (i - 1))
        monitor(o, 0.5, 0.29, V((x, 0.05 + abs(i - 1) * 0.03, 1.02)), kind, yaw, math.radians(6), stand=0.76)
    keyboard(o, V((-0.35, -0.25, 0.76)))
    keyboard(o, V((0.45, -0.25, 0.76)))
    # PTZ joystick controller
    o.append(box((0.26, 0.16, 0.05), V((0.0, -0.27, 0.785)), 'paint_dark', 0.01))
    o.append(cyl(0.008, 0.08, V((0.07, -0.27, 0.85)), 'dark_steel', 8))
    o.append(cyl(0.022, 0.05, V((0.07, -0.27, 0.9)), 'rubber', 10))
    for k in range(6):
        o.append(box((0.02, 0.02, 0.008), V((-0.08 + (k % 3) * 0.03, -0.3 + (k // 3) * 0.04, 0.812)), 'paint_grey', 0))
    # desk phone and radio charger
    o.append(box((0.18, 0.2, 0.06), V((-1.05, -0.2, 0.79)), 'paint_dark', 0.015, (math.radians(-12), 0, 0)))
    o.append(box((0.05, 0.18, 0.04), V((-1.12, -0.2, 0.83)), 'rubber', 0.015))
    o.append(box((0.2, 0.1, 0.04), V((1.05, -0.05, 0.78)), 'paint_dark', 0.008))
    for k in (-1, 1):
        o.append(box((0.05, 0.035, 0.14), V((1.05 + k * 0.05, -0.05, 0.86)), 'rubber', 0.01))
        o.append(cyl(0.004, 0.06, V((1.05 + k * 0.05 + 0.012, -0.05, 0.96)), 'rubber', 6, bevel=0))
        o.append(led((0.008, 0.006, 0.008), V((1.05 + k * 0.05, -0.105, 0.785)), 'led_status'))
    o.append(box((W + 0.06, 0.012, 0.02), V((0, y - 0.0, 0.98)), 'glow_alert', 0))
    save(P('security_wall'), o)


def soc_desk():
    """SOC analyst desk: three monitors on a triple arm (event log, threat dashboard, map), keyboard, mouse,
    a headset on its stand, a laptop dock and a coffee mug."""
    reset(); o = []; _screen_no[0] = 0
    desk(o, 1.9, 0.75, 0.1, top='paint_light')
    o.append(cyl(0.025, 0.45, V((0, 0.36, 0.98)), 'dark_steel', 12))                                   # monitor arm post
    o.append(box((1.4, 0.03, 0.03), V((0, 0.34, 1.13)), 'dark_steel', 0.006))
    for i, kind in enumerate(('log', 'dash', 'map')):
        x = (i - 1) * 0.6
        yaw = math.radians(-16 * (i - 1))
        monitor(o, 0.56, 0.32, V((x, 0.28 + abs(i - 1) * 0.06, 1.13)), kind, yaw, math.radians(4))
    keyboard(o, V((-0.05, -0.08, 0.76)))
    # headset on a stand
    o.append(cyl(0.05, 0.012, V((-0.7, 0.05, 0.766)), 'paint_dark', 16))
    o.append(cyl(0.008, 0.22, V((-0.7, 0.05, 0.87)), 'dark_steel', 8))
    o.append(torus(0.08, 0.012, V((-0.7, 0.05, 0.96)), 'rubber', (math.radians(90), 0, 0), 20, 6))
    for s in (-1, 1):
        o.append(cyl(0.04, 0.03, V((-0.7 + s * 0.08, 0.05, 0.9)), 'paint_dark', 14, (0, math.radians(90), 0)))
    # laptop on a dock and a mug
    o.append(box((0.32, 0.22, 0.015), V((0.65, 0.0, 0.775)), 'paint_grey', 0.004))
    lap = screen(0.28, 0.17, V((0.65, 0.1, 0.88)), 'log', 0, math.radians(12))
    o.append(box((0.32, 0.012, 0.2), V((0.65, 0.115, 0.88)), 'paint_grey', 0.004, (math.radians(-12), 0, 0)))
    o.append(lap)
    o.append(cyl(0.04, 0.1, V((0.35, -0.15, 0.81)), 'paint_white', 16))
    o.append(torus(0.025, 0.007, V((0.395, -0.15, 0.81)), 'paint_white', (math.radians(90), 0, 0), 12, 6))
    o.append(box((W := 1.9, 0.012, 0.018), V((0, 0.1 - 0.375, 0.72)), 'glow_cooling', 0))
    save(P('soc_desk'), o)


if __name__ == '__main__':
    noc_wall(); security_wall(); soc_desk()
