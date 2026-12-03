"""Builds the backbone models (multi-site phase M3).

    python3 tools/models/blender/backbone.py game/assets/models/made

Own models, CC0 like the game. Models face -Y in Blender (+Z, the front, in Godot) and are centred on their footprint:

- dwdm (1 x 1): the DWDM / DCI cabinet the network team puts in the MMR for a dark-fiber or own-route link. A frame
  with a DCI transponder chassis (eight line cards with 400G ports and violet wavelength LEDs, material led_wave),
  a passive mux/demux shelf with yellow OS2 patching, two optical amplifiers with signal bars, an OTDR/monitor shelf,
  power shelves and a violet trim on the roof. The game blinks led_wave in violet (World/Leds.cs).
- backbone_post (cable route marker at the plot border): a tall orange marker post with a reflector, a white sign
  board (the game writes "AMS-1 → EEM-1" on it) and a concrete collar.
"""
import os, sys, random
sys.path.insert(0, os.path.dirname(__file__))
import kit
from kit import *
from mathutils import Vector as V
from infra import rack_cabinet, side_manager, cord, cabinet_roof

OUT = sys.argv[-1] if len(sys.argv) > 1 and not sys.argv[-1].endswith('.py') else 'game/assets/models/made'
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + '.glb')

kit.PALETTE.update({
    'led_wave': ((0.72, 0.45, 1.0, 1), 0.0, 0.4),
    'glow_wave': ((0.72, 0.45, 1.0, 1), 0.0, 0.4),
})


def dwdm():
    reset(); o = []
    rnd = random.Random('dwdm')
    rack_cabinet(o, 0.9, 0.95, 2.1)
    side_manager(o, -0.41, 2.1, 0.95); side_manager(o, 0.41, 2.1, 0.95)
    # DCI transponder chassis: eight line cards, two 400G client ports and a line port each
    o.append(box((0.72, 0.02, 0.62), V((0, -0.48, 1.42)), 'paint_grey', 0.006))
    for i in range(8):
        x = -0.3 + i * 0.086
        o.append(box((0.075, 0.02, 0.56), V((x, -0.494, 1.42)), 'dark_steel', 0.003))
        o.append(led((0.012, 0.006, 0.012), V((x - 0.02, -0.507, 1.67)), 'led_status', rnd))
        o.append(led((0.012, 0.006, 0.012), V((x + 0.01, -0.507, 1.67)), 'led_wave', rnd))       # wavelength locked
        for k in range(3):
            z = 1.24 + k * 0.12
            o.append(box((0.03, 0.01, 0.024), V((x, -0.506, z)), 'paint_dark', 0))                 # QSFP-DD cage
            o.append(led((0.008, 0.006, 0.006), V((x - 0.02, -0.508, z + 0.016)), 'led_wave' if k == 2 else 'led_port', rnd))
            if (i + k) % 3 != 1:
                cord(o, x, -0.512, z, -0.39 if x < 0 else 0.39, 0.95, 'fiber_os2' if k == 2 else 'fiber_om4', rnd, 0.3)
    o.append(box((0.12, 0.005, 0.03), V((0, -0.492, 1.76)), 'label', 0))
    # passive mux/demux: two shelves of LC adapters with yellow single-mode patching
    for s in range(2):
        z = 1.0 - s * 0.13
        o.append(box((0.72, 0.03, 0.1), V((0, -0.48, z)), 'paint_white', 0.004))
        o.append(box((0.16, 0.005, 0.03), V((-0.26, -0.497, z + 0.025)), 'label', 0))
        for k in range(20):
            px = -0.14 + k * 0.022
            o.append(box((0.014, 0.01, 0.018), V((px, -0.497, z - 0.01)), 'adapter_sm' if 'adapter_sm' in kit.PALETTE else 'paint_dark', 0))
            if (k + s) % 2 == 0:
                cord(o, px, -0.503, z - 0.01, 0.39, 0.95, 'fiber_os2', rnd, 0.22)
    # optical amplifiers (EDFA): signal bar LEDs that step up
    for s in range(2):
        z = 0.66 - s * 0.12
        o.append(box((0.72, 0.02, 0.09), V((0, -0.485, z)), 'paint_grey', 0.004))
        for k in range(6):
            o.append(led((0.02, 0.006, 0.008), V((-0.28 + k * 0.03, -0.497, z)), 'led_wave' if k < 4 else 'led_status', rnd))
        o.append(box((0.18, 0.006, 0.05), V((0.18, -0.497, z)), 'screen_dark' if 'screen_dark' in kit.PALETTE else 'paint_dark', 0.002))
    # power shelves at the bottom
    for k in range(2):
        o.append(box((0.72, 0.02, 0.07), V((0, -0.485, 0.3 + k * 0.08)), 'dark_steel', 0.003))
        o.append(led((0.01, 0.006, 0.01), V((-0.3, -0.497, 0.3 + k * 0.08)), 'led_status', rnd))
    cabinet_roof(o, 0.92, 0.97)
    o.append(box((0.92, 0.012, 0.018), V((0, -0.489, 2.07)), 'glow_wave', 0))                      # violet trim: a backbone frame
    save(P('dwdm'), o)


def backbone_post():
    reset(); o = []
    o.append(cyl(0.18, 0.12, V((0, 0, 0.06)), 'concrete', 16))                                     # collar
    o.append(cyl(0.055, 1.45, V((0, 0, 0.8)), 'fiber', 14))                                        # post
    o.append(cyl(0.06, 0.1, V((0, 0, 1.55)), 'paint_white', 14, r2=0.03))                          # cap
    o.append(box((0.08, 0.012, 0.04), V((0, -0.058, 1.38)), 'glow_fiber', 0.003))                  # reflector
    o.append(box((0.46, 0.02, 0.2), V((0, -0.07, 1.12)), 'paint_white', 0.006))                    # sign board
    o.append(box((0.46, 0.022, 0.03), V((0, -0.071, 1.235)), 'fiber', 0.003))                       # orange band on top
    o.append(box((0.04, 0.03, 0.2), V((0, -0.04, 1.12)), 'steel', 0.004))                          # bracket
    save(P('backbone_post'), o)


if __name__ == '__main__':
    dwdm(); backbone_post()
