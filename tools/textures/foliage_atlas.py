"""Draws the leaf atlas for the HD trees and shrubs: game/assets/textures/foliage/leaf_atlas.png (2048 x 2048, RGBA).

    python3 tools/textures/foliage_atlas.py

Four 1024 px tiles, each a spray of leaves on twigs, seen from the front:
  0 top-left     broad leaves (oak, lime, maple, beech, chestnut)
  1 top-right    small, narrow leaves (birch, willow, alder, cherry, young trees)
  2 bottom-left  needle sprays (spruce, fir, pine, larch)
  3 bottom-right dense shrub leaves (hedges and bushes)
The colours are light, near-neutral greens with little hue of their own: the game tints them with the season colour.
Transparent pixels carry the colour of the nearest leaf, so mipmaps do not get dark fringes. Deterministic (fixed seed).
"""
import math, os, random, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = sys.argv[1] if len(sys.argv) > 1 else 'game/assets/textures/foliage'
T = 1024
SS = 2  # draw at 2x and scale down for smooth edges


def leaf(d, rnd, x, y, ang, length, width, tone, kind):
    """One leaf: a pointed oval (or lobed for oak-ish) with a lighter midrib."""
    pts = []
    n = 18
    for i in range(n + 1):
        t = i / n
        w = math.sin(math.pi * t) ** (0.8 if kind == 'broad' else 1.1) * width
        if kind == 'broad' and rnd.random() < 0.5:
            w *= 1 + 0.12 * math.sin(t * math.pi * 6)
        pts.append((t * length, w))
    pts += [(t, -w) for t, w in reversed(pts)]
    ca, sa = math.cos(ang), math.sin(ang)
    poly = [(x + px * ca - py * sa, y + px * sa + py * ca) for px, py in pts]
    c = tuple(int(v) for v in tone)
    d.polygon(poly, fill=c + (255,))
    # midrib and a darker half for a hint of fold
    half = [(x + px * ca - py * sa, y + px * sa + py * ca) for px, py in pts[:n + 1]] + [(x + length * ca, y + length * sa)]
    dark = tuple(max(0, int(v * 0.86)) for v in tone)
    d.polygon(half + [(x, y)], fill=dark + (255,))
    rib = tuple(min(255, int(v * 1.12)) for v in tone)
    d.line([(x, y), (x + length * 0.92 * ca, y + length * 0.92 * sa)], fill=rib + (255,), width=max(1, int(width * 0.12)))


def twig(d, x0, y0, x1, y1, w):
    d.line([(x0, y0), (x1, y1)], fill=(92, 78, 62, 255), width=w)


def tone(rnd, base=200, spread=40):
    v = base + rnd.uniform(-spread, spread) - (45 if rnd.random() < 0.2 else 0)
    g = rnd.uniform(-8, 8)
    return (v - 14 + g, v + 6, v - 30 - g)


def spray(img, rnd, kind):
    S = T * SS
    d = ImageDraw.Draw(img)
    # a main twig from the bottom centre up, with side twigs; leaves along all of them
    cx = S / 2
    stems = []
    main = [(cx + rnd.uniform(-40, 40), S * 0.97)]
    for i in range(1, 6):
        px, py = main[-1]
        main.append((px + rnd.uniform(-60, 60), py - S * 0.17))
    for a, b in zip(main, main[1:]):
        twig(d, *a, *b, 10 if kind != 'needle' else 8)
        stems.append((a, b))
    for i in range(1, 5):
        bx, by = main[i]
        for side in (-1, 1):
            if rnd.random() < 0.05:
                continue
            ang = -math.pi / 2 + side * rnd.uniform(0.85, 1.45)
            ln = S * rnd.uniform(0.3, 0.44) * (1 - i * 0.07)
            ex, ey = bx + math.cos(ang) * ln, by + math.sin(ang) * ln
            ex = min(max(ex, S * 0.06), S * 0.94)
            twig(d, bx, by, ex, ey, 6)
            stems.append(((bx, by), (ex, ey)))
    if kind == 'needle':
        for (ax, ay), (bx, by) in stems:
            L = math.hypot(bx - ax, by - ay); base_ang = math.atan2(by - ay, bx - ax)
            for k in range(int(L / 7)):
                t = k / max(1, int(L / 7))
                px, py = ax + (bx - ax) * t, ay + (by - ay) * t
                for side in (-1, 1):
                    a = base_ang + side * rnd.uniform(0.7, 1.2)
                    ln = rnd.uniform(38, 62) * SS
                    c = tone(rnd, 175, 35)
                    d.line([(px, py), (px + math.cos(a) * ln, py + math.sin(a) * ln)], fill=tuple(int(v) for v in c) + (255,), width=5)
        return
    size = {'broad': (150, 80), 'small': (95, 34), 'dense': (90, 52)}[kind]
    count = {'broad': 10, 'small': 18, 'dense': 22}[kind]
    for (ax, ay), (bx, by) in stems:
        base_ang = math.atan2(by - ay, bx - ax)
        for k in range(count):
            t = rnd.random()
            px, py = ax + (bx - ax) * t, ay + (by - ay) * t
            side = rnd.choice((-1, 1))
            a = base_ang + side * rnd.uniform(0.4, 1.3)
            ln = size[0] * rnd.uniform(0.75, 1.2) * SS
            w = size[1] * rnd.uniform(0.75, 1.15) * SS / 2
            leaf(d, rnd, px, py, a, ln, w, tone(rnd, 205 if kind != 'dense' else 190, 38), 'broad' if kind == 'broad' else 'narrow')
    # a few leaves at the twig ends
    for (ax, ay), (bx, by) in stems[-6:]:
        a = math.atan2(by - ay, bx - ax)
        leaf(d, rnd, bx, by, a + rnd.uniform(-0.3, 0.3), size[0] * SS, size[1] * SS / 2, tone(rnd, 215, 25), 'broad' if kind == 'broad' else 'narrow')


def bleed(img):
    """Fill transparent pixels with the colour of nearby leaves (repeated blur of the premultiplied colour)."""
    a = np.asarray(img).astype(np.float32) / 255
    rgb, al = a[..., :3], a[..., 3:4]
    acc, w = rgb * al, al.copy()
    out = rgb.copy()
    im_c = Image.fromarray((acc * 255).astype(np.uint8)); im_w = Image.fromarray((w[..., 0] * 255).astype(np.uint8))
    for r in (2, 6, 16, 40):
        c = np.asarray(im_c.filter(ImageFilter.GaussianBlur(r))).astype(np.float32) / 255
        ww = np.asarray(im_w.filter(ImageFilter.GaussianBlur(r))).astype(np.float32)[..., None] / 255
        fill = c / np.maximum(ww, 1e-4)
        mask = (al < 0.5) & (ww > 0.002)
        out = np.where(mask & (np.abs(out - rgb) < 1e-6) & (al < 0.5), fill, out)
    res = np.concatenate([np.clip(out, 0, 1), al], axis=-1)
    return Image.fromarray((res * 255).astype(np.uint8), 'RGBA')


def main():
    os.makedirs(OUT, exist_ok=True)
    atlas = Image.new('RGBA', (2 * T, 2 * T), (0, 0, 0, 0))
    for i, kind in enumerate(('broad', 'small', 'needle', 'dense')):
        rnd = random.Random(100 + i)
        tile = Image.new('RGBA', (T * SS, T * SS), (150, 170, 110, 0))
        spray(tile, rnd, kind)
        tile = tile.resize((T, T), Image.LANCZOS)
        atlas.paste(tile, ((i % 2) * T, (i // 2) * T))
    atlas = bleed(atlas)
    atlas.save(os.path.join(OUT, 'leaf_atlas.png'), optimize=True)
    print('leaf_atlas.png', atlas.size)


if __name__ == '__main__':
    main()
