"""
Leaf atlases: for each species, sprays of leaves (or needles) modeled in Blender and rendered from above into
textures for the leaf cards.

The atlas is a grid of cells. All but the last hold one spray each (a twig with its leaves, stem at the bottom
middle); the last holds a bough, a thicker mass of the same leaves, for the cards of the mid-distance model. Three
renders make two textures:

  <species>_leaf_c.png   color, lit softly from above so overlapping leaves shade each other, with alpha
  <species>_leaf_n.png   normal (red and green, OpenGL style) and thickness (blue: 1 = a single leaf that light
                         shines through, lower = twig, or leaves lying over each other)
"""
import math

import bpy
import numpy as np


# ---- leaf outlines: x across, y from the stalk (0) to the tip (1) ---------------------------------------

def outline(shape, rng):
    """A leaf's edge as points round it, counter-clockwise from the stalk, one unit long."""
    t = np.linspace(0, 1, 40)
    kind = shape["kind"]
    if kind == "oval":
        # Widest at `widest` of the way along, pointed by `point` at the tip.
        w = np.sin(np.pi * np.power(t, shape.get("widest", 1.0))) ** shape.get("point", 0.8)
        half = shape["width"] / 2 * w
    elif kind == "lobed":
        # A white oak: rounded lobes either side, deepest in the middle of the leaf.
        body = np.sin(np.pi * np.power(t, 0.8)) ** 0.6
        lobes = shape["lobes"]
        wave = 0.5 + 0.5 * np.cos(2 * np.pi * (t * lobes + 0.5))
        depth = shape.get("depth", 0.5) * np.sin(np.pi * t) ** 0.5
        half = shape["width"] / 2 * body * (1 - depth * wave)
    elif kind == "spatula":
        # A water oak: a narrow wedge that swells into a broad, faintly three-lobed end.
        swell = np.clip((t - 0.35) / 0.5, 0, 1)
        body = 0.22 + 0.78 * swell * swell * (3 - 2 * swell)
        end = np.sqrt(np.clip(1 - np.clip((t - 0.8) / 0.2, 0, 1) ** 2, 0, 1))
        notch = 1 - 0.12 * np.exp(-((t - 0.72) / 0.05) ** 2)
        half = shape["width"] / 2 * body * end * notch * np.clip(t / 0.06, 0, 1)
    elif kind == "star":
        # Pointed lobes fanning from above the stalk (sweetgum: five; tulip poplar: four, with a shallow notch for a tip).
        cy, lobes, sinus = shape.get("center", 0.3), shape["lobes"], shape.get("sinus", 0.3)
        pts = [(0.0, 0.0)]
        for i, (deg, r) in enumerate(lobes):
            a = math.radians(deg)
            if i:
                # The notch between this lobe and the last (the middle one of an even number may be shallower).
                am = (a + math.radians(lobes[i - 1][0])) / 2
                rs = shape.get("top_sinus", sinus) if len(lobes) % 2 == 0 and i == len(lobes) // 2 else sinus
                pts.append((math.sin(am) * rs, cy + math.cos(am) * rs))
            for da, rr in ((-0.3, 0.6), (-0.12, 0.85), (0.0, 1.0), (0.12, 0.85), (0.3, 0.6)):
                pts.append((math.sin(a + da) * r * rr, cy + math.cos(a + da) * r * rr))
        pts = np.array(pts) * (1 + rng.normal(size=(len(pts), 1)) * 0.03)
        pts[:, 1] -= pts[:, 1].min()
        pts[:, 1] /= pts[:, 1].max()
        pts[:, 0] *= shape["width"] / (2 * np.abs(pts[:, 0]).max())
        return pts
    else:
        raise ValueError(f"unknown leaf shape {kind}")
    half = half * (1 + rng.normal(size=len(t)) * 0.02)
    right = np.stack([half, t], axis=1)
    left = np.stack([-half[::-1], t[::-1]], axis=1)
    return np.concatenate([right, left[1:-1]])


class Builder:
    """Collects triangles for one atlas: positions (Blender axes, the atlas in the XY plane), colors and masks."""

    def __init__(self):
        self.v, self.c, self.m, self.f = [], [], [], []

    def leaf(self, pts2, at, along, up, length, fold, curl, color, rib):
        """A leaf with its stalk end at `at`, pointing along `along`, its face towards `up`."""
        side = np.cross(along, up)
        side /= np.linalg.norm(side)
        up = np.cross(side, along)
        base = len(self.v)
        n = len(pts2)
        for x, y in pts2:
            z = fold * abs(x) - curl * y * y
            self.v.append(at + (side * x + along * y + up * z) * length)
            self.c.append(color * (0.86 + 0.1 * y))
            self.m.append(1.0)
        ys = np.linspace(0, 1, 9)
        for y in ys:                                          # the midrib, lighter than the blade
            self.v.append(at + (along * y + up * (-curl * y * y)) * length)
            self.c.append(rib)
            self.m.append(1.0)
        for i in range(n):
            j = (i + 1) % n
            a = base + n + int(round(np.clip(pts2[i][1], 0, 1) * 8))
            b = base + n + int(round(np.clip(pts2[j][1], 0, 1) * 8))
            self.f.append((base + i, base + j, a))
            if a != b:
                self.f.append((base + j, b, a))

    def ribbon(self, pts, width, up, color, mask, taper=True):
        """A flat strip along a run of points (a twig, a needle, a scale-leaf shoot)."""
        pts = np.asarray(pts, dtype=float)
        base = len(self.v)
        for k in range(len(pts)):
            d = pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]
            d /= max(np.linalg.norm(d), 1e-9)
            side = np.cross(d, up)
            side /= max(np.linalg.norm(side), 1e-9)
            w = width * (1 - 0.7 * k / (len(pts) - 1) if taper else 1) / 2
            for s in (-1, 1):
                self.v.append(pts[k] + side * w * s)
                self.c.append(np.asarray(color))
                self.m.append(mask)
        for k in range(len(pts) - 1):
            a = base + 2 * k
            self.f += [(a, a + 1, a + 2), (a + 1, a + 3, a + 2)]

    def mesh(self, name):
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(v) for v in self.v], [], self.f)
        col = me.color_attributes.new("Col", 'FLOAT_COLOR', 'POINT')
        col.data.foreach_set("color", np.concatenate([np.array(self.c), np.ones((len(self.c), 1))], axis=1).ravel())
        mask = me.color_attributes.new("Mask", 'FLOAT_COLOR', 'POINT')
        mk = np.array(self.m)[:, None]
        mask.data.foreach_set("color", np.concatenate([mk, mk, mk, np.ones_like(mk)], axis=1).ravel())
        me.update()
        for p in me.polygons:
            p.use_smooth = True
        return me


def _vary(color, rng, amount):
    """A leaf's own shade: a little lighter or darker, a little yellower or bluer."""
    c = np.array(color) * (1 + rng.normal() * amount)
    c[0] *= 1 + rng.normal() * amount * 1.5
    return np.clip(c, 0, 1)


def _spray_broadleaf(b, leaf, rng, origin, cell, dense):
    """A twig up the middle of a cell with side twigs, leaves alternating along each."""
    L = cell
    size = leaf["length"] / leaf["spray"] * L       # the leaf's length in atlas units
    up = np.array([0.0, 0.0, 1.0])
    shape_pts = [outline(leaf["shape"], rng) for _ in range(4)]
    twig_col = np.array(leaf["twig"])

    def twig(start, direction, length, level):
        n = max(4, int(length / (size * leaf.get("gap", 0.5))))
        pts, p, d = [start], np.array(start), np.array(direction)
        for k in range(n):
            d = d + np.array([rng.normal() * 0.12, rng.normal() * 0.05, 0.0])
            d[2] = 0
            d /= np.linalg.norm(d)
            p = p + d * length / n
            pts.append(p.copy())
            sgn = 1 if k % 2 else -1
            across = np.array([-d[1], d[0], 0.0]) * sgn
            if level == 0 and 0.12 < k / n < 0.85 and rng.random() < (0.85 if dense else 0.6):
                twig(p.copy(), d * 0.75 + across * 0.7, length * (0.55 - 0.3 * k / n) * rng.uniform(0.8, 1.2), 1)
            # A leaf at each joint, angled off the twig and tipped a little towards the light.
            for extra in range(2 if dense else 1):
                a = d * rng.uniform(0.45, 0.9) + across * rng.uniform(0.5, 1.0) * (1 if extra == 0 else -1)
                a /= np.linalg.norm(a)
                tilt = np.array([0, 0, rng.uniform(-0.25, 0.3)])
                along = a + tilt
                along /= np.linalg.norm(along)
                face = up + np.array([rng.normal() * 0.3, rng.normal() * 0.3, 0])
                face /= np.linalg.norm(face)
                z = np.array([0, 0, rng.uniform(0.002, 0.03) * L + level * 0.004 * L])
                b.leaf(shape_pts[rng.integers(4)], p + z, along, face, size * rng.uniform(0.75, 1.15), leaf.get("fold", 0.15),
                       leaf.get("curl", 0.1), _vary(leaf["color"], rng, leaf.get("vary", 0.1)), np.array(leaf["rib"]))
        b.ribbon(pts, 0.012 * L * (1.0 if level == 0 else 0.6), up, twig_col, 0.2)
        # The end of the twig carries a leaf of its own.
        end = d + np.array([0, 0, 0.1])
        b.leaf(shape_pts[0], p + np.array([0, 0, 0.02 * L]), end / np.linalg.norm(end), up, size * rng.uniform(0.9, 1.15), leaf.get("fold", 0.15),
               leaf.get("curl", 0.1), _vary(leaf["color"], rng, leaf.get("vary", 0.1)), np.array(leaf["rib"]))

    base = origin + np.array([L * 0.5, L * 0.02, 0.0])
    if dense:
        for a in (-0.55, -0.2, 0.15, 0.5):
            twig(base + np.array([a * L * 0.25, 0, 0]), np.array([math.sin(a), math.cos(a), 0.0]), L * 0.8 * rng.uniform(0.85, 1.0), 0)
    else:
        lean = rng.uniform(-0.12, 0.12)
        twig(base, np.array([math.sin(lean), math.cos(lean), 0.0]), L * 0.82, 0)


def _spray_needles(b, leaf, rng, origin, cell, dense):
    """A pine shoot: side twigs, each ending in a brush of needles with more along its last stretch."""
    L = cell
    up = np.array([0.0, 0.0, 1.0])
    needle = leaf["length"] / leaf["spray"] * L
    width = leaf["width"] / leaf["spray"] * L
    twig_col = np.array(leaf["twig"])

    def tuft(p, d, count, spread):
        for _ in range(count):
            # Needles stand off the twig all round it, swept forward; the ones pointing down are in shade.
            az = rng.uniform(0, math.tau)
            off = math.radians(rng.uniform(spread * 0.35, spread))
            side = np.array([-d[1], d[0], 0.0])
            v = d * math.cos(off) + (side * math.cos(az) + up * math.sin(az)) * math.sin(off)
            start = p + d * rng.uniform(-0.25, 0.05) * needle
            length = needle * rng.uniform(0.7, 1.1)
            droop = np.array([0, 0, -0.18 * length])
            tip = start + v * length + droop * 0.5
            mid = start + v * length * 0.5
            c = _vary(leaf["color"], rng, leaf.get("vary", 0.1)) * (0.75 + 0.35 * (0.5 + 0.5 * math.sin(az)))
            b.ribbon([start, mid, tip], width, up if abs(v[2]) < 0.9 else side, c, 1.0)

    def shoot(start, direction, length, level):
        n = 6
        pts, p, d = [start], np.array(start), np.array(direction)
        for k in range(n):
            d = d + np.array([rng.normal() * 0.1, rng.normal() * 0.04, 0.0])
            d[2] = 0
            d /= np.linalg.norm(d)
            p = p + d * length / n
            pts.append(p.copy())
            sgn = 1 if k % 2 else -1
            across = np.array([-d[1], d[0], 0.0]) * sgn
            if level == 0 and 0.15 < k / n < 0.8:
                shoot(p.copy(), d * 0.7 + across * 0.75, length * (0.5 - 0.2 * k / n) * rng.uniform(0.8, 1.2), 1)
            if k / n > 0.45:
                tuft(p, d, leaf["per_tuft"] // 3, 70)
        b.ribbon(pts, 0.016 * L * (1.0 if level == 0 else 0.7), up, twig_col, 0.2)
        tuft(p, d, leaf["per_tuft"], 55)

    base = origin + np.array([L * 0.5, L * 0.03, 0.0])
    if dense:
        for a in (-0.6, -0.2, 0.2, 0.6):
            shoot(base + np.array([a * L * 0.22, 0, 0]), np.array([math.sin(a), math.cos(a), 0.0]), L * 0.62 * rng.uniform(0.85, 1.0), 0)
    else:
        lean = rng.uniform(-0.12, 0.12)
        shoot(base, np.array([math.sin(lean), math.cos(lean), 0.0]), L * 0.66, 0)


def _spray_scales(b, leaf, rng, origin, cell, dense):
    """A redcedar frond: a stem whose side shoots branch again and again into flat, scaly sprays."""
    L = cell
    up = np.array([0.0, 0.0, 1.0])
    width = leaf["width"] / leaf["spray"] * L

    def frond(start, direction, length, level):
        n = max(4, int(length / (L * 0.035)))
        pts, p, d = [start], np.array(start), np.array(direction)
        for k in range(n):
            d = d + np.array([rng.normal() * 0.08, rng.normal() * 0.04, 0.0])
            d[2] = 0
            d /= np.linalg.norm(d)
            p = p + d * length / n + np.array([0, 0, rng.normal() * 0.002 * L])
            pts.append(p.copy())
            if level < 3 and k > 0:
                sgn = 1 if k % 2 else -1
                across = np.array([-d[1], d[0], 0.0]) * sgn
                frond(p.copy(), d * 0.75 + across * 0.66, length * (0.48 - 0.25 * k / n) * rng.uniform(0.8, 1.15), level + 1)
        c = _vary(leaf["color"], rng, leaf.get("vary", 0.1)) * (1.0 if level else 0.85)
        b.ribbon(pts, width * (1.5 if level == 0 else 1.0), up + np.array([rng.normal() * 0.25, rng.normal() * 0.25, 0]), c, 1.0 if level else 0.4)

    base = origin + np.array([L * 0.5, L * 0.02, 0.0])
    if dense:
        for a in (-0.7, -0.35, 0.0, 0.35, 0.7):
            frond(base + np.array([a * L * 0.2, 0, 0]), np.array([math.sin(a), math.cos(a), 0.0]), L * 0.85 * rng.uniform(0.8, 1.0), 0)
    else:
        for a in (-0.3, 0.25):
            a += rng.uniform(-0.1, 0.1)
            frond(base, np.array([math.sin(a), math.cos(a), 0.0]), L * 0.9 * rng.uniform(0.85, 1.0), 0)


def _spray_frond(b, leaf, rng, origin, cell, dense):
    """
    A feather palm's frond (coconut, royal, date): a midrib up the cell from a bare stalk (`petiole`, a share of the
    frond), with `leaflets` narrow leaflets a side, angled forward by `angle` degrees, longest (`leaflet`, a share of
    the frond's length) a third of the way along. The bough's cell (`dense`) is fuller, for the light model.
    """
    L = cell
    up = np.array([0.0, 0.0, 1.0])
    pet = leaf.get("petiole", 0.15)
    bend = rng.uniform(-0.04, 0.04)
    ts = np.linspace(0, 1, 30)
    rib = [origin + np.array([L * (0.5 + bend * t * t), L * (0.02 + 0.95 * t), 0.0]) for t in ts]
    b.ribbon(rib, 0.018 * L, up, np.array(leaf["twig"]), 0.3)
    n = int(leaf.get("leaflets", 40) * (1.4 if dense else 1.0))
    shape = {"kind": "oval", "width": leaf.get("leaflet_width", 0.09) * (1.3 if dense else 1.0), "widest": 0.8, "point": 1.0}
    pts = [outline(shape, rng) for _ in range(4)]
    for side in (-1, 1):
        for k in range(n):
            t = pet + (1 - pet) * (k + rng.uniform(0.0, 0.6)) / n
            at = origin + np.array([L * (0.5 + bend * t * t), L * (0.02 + 0.95 * t), 0.002 * L])
            u = (t - pet) / (1 - pet)
            length = leaf.get("leaflet", 0.42) * L * (math.sin(math.pi * min(1.0, u * 0.75 + 0.12)) ** 0.7) * rng.uniform(0.85, 1.1)
            a = math.radians(leaf.get("angle", 55) + rng.uniform(-8, 8)) * (1 - 0.3 * u)
            along = np.array([math.sin(a) * side, math.cos(a), 0.0])
            c = _vary(leaf["color"], rng, leaf.get("vary", 0.1))
            b.leaf(pts[rng.integers(4)], at, along, up, length, leaf.get("fold", 0.1), leaf.get("curl", 0.05), c, np.array(leaf["rib"]))


def _spray_fan(b, leaf, rng, origin, cell, dense):
    """
    A fan palm's leaf (sabal palmetto, Washingtonia): a stalk (`petiole`, a share of the cell) to the fan's hub, then
    `segments` narrow segments fanning `spread` degrees round it, as long as `blade` (a share of the cell), shorter
    towards the sides, each split at its tip. A costapalmate fan (a sabal's) carries its midrib on into the blade
    (`costa`). The bough's cell (`dense`) is fuller, for the light model.
    """
    L = cell
    up = np.array([0.0, 0.0, 1.0])
    pet, blade = leaf.get("petiole", 0.38), leaf.get("blade", 0.5)
    hub = origin + np.array([L * 0.5, L * pet, 0.0])
    b.ribbon([origin + np.array([L * 0.5, L * 0.0, 0.0]), hub], 0.03 * L, up, np.array(leaf["twig"]), 0.3, taper=False)
    n = int(leaf.get("segments", 36) * (1.3 if dense else 1.0))
    spread = math.radians(leaf.get("spread", 200))
    shape = {"kind": "oval", "width": leaf.get("segment_width", 0.11) * (1.25 if dense else 1.0), "widest": 0.8, "point": 0.6}
    pts = [outline(shape, rng) for _ in range(4)]
    costa = leaf.get("costa", 0.0)
    for k in range(n):
        f = (k + 0.5) / n - 0.5                                   # -0.5 one side ... 0.5 the other
        a = f * spread + rng.uniform(-0.03, 0.03)
        along = np.array([math.sin(a), math.cos(a), 0.0])
        length = blade * L * (1 - 0.35 * (2 * abs(f)) ** 2) * rng.uniform(0.9, 1.06)
        start = hub + np.array([0, costa * L * max(0.0, math.cos(a)) * 0.6, 0.002 * L * (k % 3)])
        c = _vary(leaf["color"], rng, leaf.get("vary", 0.1)) * (0.9 + 0.12 * math.cos(a * 0.5))
        b.leaf(pts[rng.integers(4)], start, along, up, length, leaf.get("fold", 0.2), leaf.get("curl", 0.05), c, np.array(leaf["rib"]))
        # The split tip: two thin points past the segment's end.
        tip = start + along * length * 0.92
        for s in (-1, 1):
            d = along + np.array([along[1], -along[0], 0.0]) * 0.12 * s
            d /= np.linalg.norm(d)
            b.ribbon([tip, tip + d * length * 0.16], 0.012 * L, up, c * 0.9, 1.0)
    if costa:
        b.ribbon([hub, hub + np.array([0, costa * L, 0])], 0.02 * L, up, np.array(leaf["rib"]), 0.3)


def _spray_moss(b, leaf, rng, origin, cell, dense):
    """
    Spanish moss: gray-green strands hanging from a limb (the strands' tops at the cell's bottom middle; the card hangs
    the cell upside down), each wavering and forking, thinning to nothing at its foot.
    """
    L = cell
    up = np.array([0.0, 0.0, 1.0])
    for k in range(int(leaf.get("strands", 34) * (1.3 if dense else 1.0))):
        x0 = 0.5 + rng.normal() * 0.09
        p = origin + np.array([L * x0, L * 0.01, 0.002 * L * (k % 4)])
        pts = [p.copy()]
        length = L * rng.uniform(0.45, 0.97)
        steps = 14
        drift = rng.normal() * 0.18
        for i in range(steps):
            p = p + np.array([L * (drift / steps + rng.normal() * 0.012), length / steps, 0.0])
            pts.append(p.copy())
            if i > 3 and rng.random() < 0.12:
                q, qs = p.copy(), [p.copy()]
                dd = rng.choice([-1, 1]) * rng.uniform(0.05, 0.25)
                for _ in range(rng.integers(3, 7)):
                    q = q + np.array([L * (dd / 6 + rng.normal() * 0.01), length / steps, 0.0])
                    qs.append(q.copy())
                b.ribbon(qs, leaf.get("width", 0.012) * L * 0.8, up, _vary(leaf["color"], rng, leaf.get("vary", 0.12)), 1.0)
        b.ribbon(pts, leaf.get("width", 0.012) * L, up, _vary(leaf["color"], rng, leaf.get("vary", 0.12)), 1.0)


def _spray_spikes(b, leaf, rng, origin, cell, dense):
    """
    A yucca's rosette (Joshua tree): `count` stiff, narrow, pointed leaves fanning `spread` degrees from the stem at the
    cell's bottom middle, the outer ones shorter and the oldest (`dead`, a share) gray-brown. The bough's cell (`dense`)
    is fuller, for the light model.
    """
    L = cell
    up = np.array([0.0, 0.0, 1.0])
    hub = origin + np.array([L * 0.5, L * 0.04, 0.0])
    n = int(leaf.get("count", 60) * (1.4 if dense else 1.0))
    spread = math.radians(leaf.get("spread", 170))
    shape = {"kind": "oval", "width": leaf.get("width", 0.07), "widest": 0.25, "point": 1.0}
    pts = [outline(shape, rng) for _ in range(4)]
    for k in range(n):
        f = rng.uniform(-0.5, 0.5)
        a = f * spread
        along = np.array([math.sin(a), math.cos(a), 0.0])
        length = leaf.get("length", 0.55) * L * (1 - 0.4 * (2 * abs(f)) ** 2) * rng.uniform(0.75, 1.05)
        dead = rng.random() < leaf.get("dead", 0.15) and abs(f) > 0.25
        c = np.array(leaf["dead_color"]) * rng.uniform(0.85, 1.1) if dead else _vary(leaf["color"], rng, leaf.get("vary", 0.1))
        start = hub + np.array([0, 0, 0.002 * L * (k % 5)])
        b.leaf(pts[rng.integers(4)], start, along, up, length, leaf.get("fold", 0.35), leaf.get("curl", 0.0), c, np.clip(c * 1.15, 0, 1))


def _spray_spines(b, leaf, rng, origin, cell, dense):
    """
    A cactus's areoles seen close (a saguaro's crown): `clusters` tufts of wool, each with `per` thin, straight spines
    radiating from it, scattered up the cell. Pale, so a column's top and arm tips read as fuzzy against the sky.
    """
    L = cell
    up = np.array([0.0, 0.0, 1.0])
    n = int(leaf.get("clusters", 9) * (1.5 if dense else 1.0))
    for k in range(n):
        at = origin + np.array([L * rng.uniform(0.25, 0.75), L * rng.uniform(0.1, 0.85), 0.002 * L * (k % 4)])
        wool = np.array(leaf["twig"]) * rng.uniform(0.9, 1.1)
        for a in np.linspace(0, math.tau, 7)[:-1]:
            d = np.array([math.cos(a), math.sin(a), 0.0])
            b.ribbon([at, at + d * L * 0.035], L * 0.03, up, wool, 0.4, taper=False)
        for _ in range(leaf.get("per", 14)):
            a = rng.uniform(0, math.tau)
            d = np.array([math.cos(a), math.sin(a), 0.0])
            length = L * leaf.get("length", 0.16) * rng.uniform(0.5, 1.1)
            b.ribbon([at, at + d * length * 0.5, at + d * length], L * leaf.get("width", 0.006), up,
                     _vary(leaf["color"], rng, leaf.get("vary", 0.1)), 1.0)


SPRAYS = {"broadleaf": _spray_broadleaf, "needles": _spray_needles, "scales": _spray_scales,
          "frond": _spray_frond, "fan": _spray_fan, "moss": _spray_moss,
          "spikes": _spray_spikes, "spines": _spray_spines}


# ---- rendering -----------------------------------------------------------------------------------------

def _material(name, mode):
    """Vertex colors lit softly ("color"), the surface's facing ("normal"), or the leaf/twig mask ("mask")."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    if mode == "color":
        col = nt.nodes.new("ShaderNodeVertexColor")
        col.layer_name = "Col"
        bsdf = nt.nodes.new("ShaderNodeBsdfDiffuse")
        nt.links.new(col.outputs["Color"], bsdf.inputs["Color"])
        nt.links.new(bsdf.outputs[0], out.inputs["Surface"])
    else:
        em = nt.nodes.new("ShaderNodeEmission")
        if mode == "normal":
            geo = nt.nodes.new("ShaderNodeNewGeometry")
            # Leaves seen from underneath still shade as their upper side.
            flip = nt.nodes.new("ShaderNodeVectorMath")
            flip.operation = 'ABSOLUTE'
            sep = nt.nodes.new("ShaderNodeSeparateXYZ")
            comb = nt.nodes.new("ShaderNodeCombineXYZ")
            sign = nt.nodes.new("ShaderNodeMath")
            sign.operation = 'SIGN'
            mx = nt.nodes.new("ShaderNodeMath"); mx.operation = 'MULTIPLY'
            my = nt.nodes.new("ShaderNodeMath"); my.operation = 'MULTIPLY'
            nt.links.new(geo.outputs["Normal"], sep.inputs[0])
            nt.links.new(sep.outputs["Z"], sign.inputs[0])
            nt.links.new(sep.outputs["X"], mx.inputs[0]); nt.links.new(sign.outputs[0], mx.inputs[1])
            nt.links.new(sep.outputs["Y"], my.inputs[0]); nt.links.new(sign.outputs[0], my.inputs[1])
            nt.links.new(geo.outputs["Normal"], flip.inputs[0])
            sz = nt.nodes.new("ShaderNodeSeparateXYZ")
            nt.links.new(flip.outputs[0], sz.inputs[0])
            nt.links.new(mx.outputs[0], comb.inputs["X"]); nt.links.new(my.outputs[0], comb.inputs["Y"]); nt.links.new(sz.outputs["Z"], comb.inputs["Z"])
            scale = nt.nodes.new("ShaderNodeVectorMath"); scale.operation = 'MULTIPLY_ADD'
            scale.inputs[1].default_value = (0.5, 0.5, 0.5); scale.inputs[2].default_value = (0.5, 0.5, 0.5)
            nt.links.new(comb.outputs[0], scale.inputs[0])
            nt.links.new(scale.outputs[0], em.inputs["Color"])
        else:
            col = nt.nodes.new("ShaderNodeVertexColor")
            col.layer_name = "Mask"
            nt.links.new(col.outputs["Color"], em.inputs["Color"])
        nt.links.new(em.outputs[0], out.inputs["Surface"])
    return m


def _pixels(path):
    img = bpy.data.images.load(path)
    img.colorspace_settings.name = 'Non-Color'
    a = np.empty(img.size[0] * img.size[1] * 4, dtype=np.float32)
    img.pixels.foreach_get(a)
    w, h = img.size
    bpy.data.images.remove(img)
    return a.reshape(h, w, 4)


def save_png(path, pixels):
    """Writes an (h, w, 4) float array, bottom row first, as an 8-bit PNG exactly as given."""
    h, w, _ = pixels.shape
    img = bpy.data.images.new("out", w, h, alpha=True)
    img.colorspace_settings.name = 'Non-Color'
    img.alpha_mode = 'STRAIGHT'
    img.pixels.foreach_set(np.clip(pixels, 0, 1).astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def bleed(pixels, passes=12):
    """Spreads the colors at the edge of what's drawn out into the clear pixels around it (alpha stays as it is), so
    the smaller copies of the texture the game makes don't pick up a dark rim."""
    rgb, known = pixels[..., :3].copy(), pixels[..., 3] > 0.3
    for _ in range(passes):
        total, n = np.zeros_like(rgb), np.zeros(known.shape, dtype=np.float32)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            total += np.roll(rgb * known[..., None], (dy, dx), axis=(0, 1))
            n += np.roll(known, (dy, dx), axis=(0, 1))
        fill = ~known & (n > 0)
        rgb[fill] = total[fill] / n[fill][:, None]
        known = known | fill
    # What's still clear takes the average color, which is what the smallest copies come to.
    if known.any():
        rgb[~known] = rgb[known].mean(axis=0)
    return np.concatenate([rgb, pixels[..., 3:]], axis=2)


def new_scene(resolution, samples=32):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene
    s.render.engine = 'BLENDER_EEVEE_NEXT'
    s.render.resolution_x = s.render.resolution_y = resolution
    s.render.resolution_percentage = 100
    s.render.film_transparent = True
    s.render.image_settings.file_format = 'PNG'
    s.render.image_settings.color_mode = 'RGBA'
    s.render.image_settings.color_depth = '8'
    s.eevee.taa_render_samples = samples
    s.render.dither_intensity = 0
    return s


def render(scene, path, raw):
    """Renders to a PNG: as display colors, or (`raw`) with the values exactly as the materials give them."""
    scene.view_settings.view_transform = 'Raw' if raw else 'Standard'
    scene.view_settings.look = 'None'
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    return _pixels(path)


def build_atlas(sp, out_dir, tmp, resolution=1024):
    """Models a species' sprays and renders its two atlas textures. Returns the color texture's average leaf color."""
    leaf = sp["leaf"]
    cols, rows = sp["foliage"]["atlas"]
    rng = np.random.default_rng(sp.get("leaf_seed", 5))
    scene = new_scene(resolution)
    b = Builder()
    # Cells that aren't the species' leaves: `extras` (each a spray of its own, such as moss), just before the bough's
    # cell, and `dead_cells` (the same spray in dead colors: a palm's brown fronds).
    extras = leaf.get("extras", [])
    first_extra = cols * rows - 1 - len(extras)
    for cell in range(cols * rows):
        # (Cell 0 is the atlas's top-left, as the cards' UVs count them.)
        origin = np.array([cell % cols, rows - 1 - cell // cols, 0.0])
        first = len(b.v)
        if first_extra <= cell < cols * rows - 1:
            extra = extras[cell - first_extra]
            SPRAYS[extra["spray_kind"]](b, extra, rng, origin, 1.0, dense=False)
        elif cell in leaf.get("dead_cells", []):
            dead = dict(leaf, color=leaf["dead_color"], rib=leaf.get("dead_rib", leaf["dead_color"]), twig=leaf.get("dead_twig", leaf["twig"]))
            SPRAYS[leaf["spray_kind"]](b, dead, rng, origin, 1.0, dense=False)
        else:
            SPRAYS[leaf["spray_kind"]](b, leaf, rng, origin, 1.0, dense=cell == cols * rows - 1)
        # Shrunk towards the stem's end, if need be, until the whole spray is inside its cell: a leaf cut off by the
        # cell's edge shows as a straight line in the tree, and one that crosses it shows up on the neighbor's cards.
        pts = np.array(b.v[first:])
        stem = origin + np.array([0.5, 0.0, 0.0])
        rel = pts - stem
        fit = min(1.0, 0.47 / np.abs(rel[:, 0]).max(), 0.97 / rel[:, 1].max())
        if rel[:, 1].min() < 0:
            fit = min(fit, 1.0)
            rel[:, 1] = np.maximum(rel[:, 1], 0.0)
        for k, p in enumerate(stem + rel * fit):
            b.v[first + k] = p
    obj = bpy.data.objects.new("sprays", b.mesh("sprays"))
    scene.collection.objects.link(obj)

    cam = bpy.data.cameras.new("cam")
    cam.type = 'ORTHO'
    cam.ortho_scale = max(cols, rows)
    cam_obj = bpy.data.objects.new("cam", cam)
    cam_obj.location = (cols / 2, rows / 2, 5)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj
    # Mostly sky light, with a soft sun nearly overhead: enough shadow under a leaf to lift it off the one below.
    world = bpy.data.worlds.new("w")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (1, 1, 1, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.55
    scene.world = world
    sun = bpy.data.lights.new("sun", 'SUN')
    sun.energy = 2.2
    sun.angle = math.radians(25)
    sun_obj = bpy.data.objects.new("sun", sun)
    sun_obj.rotation_euler = (math.radians(18), math.radians(12), 0)
    scene.collection.objects.link(sun_obj)

    passes = {}
    for mode in ("color", "normal", "mask"):
        obj.data.materials.clear()
        obj.data.materials.append(_material(mode, mode))
        passes[mode] = render(scene, f"{tmp}/{sp['id']}_{mode}.png", raw=mode != "color")
    color, normal, mask = passes["color"], passes["normal"], passes["mask"]
    alpha = color[..., 3:4]
    rgb = color[..., :3]
    cover = alpha[..., 0] > 0.5
    mean = rgb[cover].mean(axis=0) if cover.any() else np.array([0.3, 0.4, 0.2])
    save_png(f"{out_dir}/{sp['id']}_leaf_c.png", np.concatenate([rgb, alpha], axis=2))
    # (Where there's no leaf: a normal that faces straight out, and full thickness.)
    n = np.where(normal[..., 3:4] > 0.05, normal[..., :3], np.array([0.5, 0.5, 1.0]))
    thick = np.where(mask[..., 3:4] > 0.05, mask[..., :1], 1.0)
    # Alpha: 0 in the cells drawn in their own colors (moss, dead fronds), which the game, the far-off pictures and the
    # previews keep as they are; 1 in the leaves', whose color only varies the species' green round its average.
    keep = np.ones_like(thick)
    h, w = keep.shape[:2]
    for cell in [c for c in range(cols * rows) if first_extra <= c < cols * rows - 1 or c in leaf.get("dead_cells", [])]:
        col, row = cell % cols, rows - 1 - cell // cols                 # (rows counted from the bottom here)
        keep[row * h // rows:(row + 1) * h // rows, col * w // cols:(col + 1) * w // cols] = 0.0
    own = keep[..., 0] < 0.5
    mean = rgb[cover & ~own].mean(axis=0) if (cover & ~own).any() else mean
    save_png(f"{out_dir}/{sp['id']}_leaf_n.png", np.concatenate([n[..., :2], thick, keep], axis=2))
    return [round(float(x), 4) for x in mean], round(float(cover.mean()), 3)
