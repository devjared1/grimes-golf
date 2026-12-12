"""
Tree shapes: the branch skeleton, the tubes round it and the leaf cards on it.

Plain numpy, no Blender: build.py turns what this returns into Blender meshes. Everything here is in the game's axes
(Y up) and, until normalize(), in world units for a tree of the species' reference height.

A tree is grown to fill the shape a ball meets for its kind (envelope.json, a copy of TreeShape.cs): a broadleaf crown
by space colonization towards points scattered through the egg, a conifer as whorls of branches as long as the cone
is wide at their height. Whatever the species, that keeps "what you see is what the ball plays".
"""
import json
import math
import os

import numpy as np

ENVELOPE = json.load(open(os.path.join(os.path.dirname(__file__), "envelope.json")))


# ---- the envelope ------------------------------------------------------------------------------------

def form_of(kind):
    """The shape a tree plays as, from a species' kind or (as before palms) whether it's a conifer."""
    if isinstance(kind, str):
        return kind
    return "conifer" if kind else "broadleaf"


def crown_reach(kind, y):
    """How far the crown reaches from the trunk at height share y, as a share of the mesh's width (TreeShape.CrownRadiusAt).
    `kind` is "conifer", "broadleaf" or "palm" (or True / False for conifer or broadleaf)."""
    y = np.asarray(y, dtype=float)
    form = form_of(kind)
    if form == "conifer":
        e = ENVELOPE["conifer"]
        k = np.clip((y - e["bottom"]) / e["tierSpan"], 0, 1)
        rim = 0.33 * np.power(1 - k * 0.92, 0.9) + 0.02
        rim = np.where(y > e["tierTop"], rim * (1 - y) / (1 - e["tierTop"]), rim)
        return np.where((y < e["bottom"]) | (y > 1), 0.0, rim)
    e = ENVELOPE[form]
    v = (y - e["middle"]) / e["halfHeight"]
    return np.where(np.abs(v) >= 1, 0.0, e["reach"] * np.sqrt(np.clip(1 - v * v, 0, 1)))


def crown_bottom(kind):
    form = form_of(kind)
    return ENVELOPE["conifer"]["bottom"] if form == "conifer" else ENVELOPE[form]["middle"] - ENVELOPE[form]["halfHeight"]


class Frame:
    """A tree's size while it's being grown: its height and mesh width in world units."""

    def __init__(self, kind, height, aspect):
        self.kind = form_of(kind)
        self.conifer, self.height, self.width = self.kind == "conifer", height, height * aspect

    def reach(self, y_units):
        """Crown radius (wu) at a height (wu)."""
        return crown_reach(self.kind, np.asarray(y_units) / self.height) * self.width

    def inside(self, p, margin=0.0):
        """How far inside the crown a point is (negative = outside), measured sideways."""
        return self.reach(p[..., 1]) - margin - np.hypot(p[..., 0], p[..., 2])


# ---- skeleton ----------------------------------------------------------------------------------------

class Skeleton:
    """Branch points with a parent each (-1 for the root). `leader` marks the trunk's own points."""

    def __init__(self):
        self.pos, self.parent, self.leader = [], [], []

    def add(self, p, parent, leader=False):
        self.pos.append(np.asarray(p, dtype=float))
        self.parent.append(parent)
        self.leader.append(leader)
        return len(self.pos) - 1

    def finish(self, base_radius, tip_radius, taper):
        """Radii by the pipe model (a branch is as thick as what it carries), then scaled so the trunk's foot is base_radius."""
        self.pos = np.array(self.pos)
        self.parent = np.array(self.parent)
        self.leader = np.array(self.leader)
        n = len(self.pos)
        self.children = [[] for _ in range(n)]
        for i in range(1, n):
            self.children[self.parent[i]].append(i)
        area = np.zeros(n)
        for i in range(n - 1, -1, -1):   # (children always come after their parent)
            if not self.children[i]:
                area[i] = 1.0
            if self.parent[i] >= 0:
                area[self.parent[i]] += area[i]
        # (The power that takes a twig's thickness at the tips to the trunk's at the foot; `taper` is only its limit.)
        power = min(1.0 / taper * 1.6, math.log(base_radius / tip_radius) / max(math.log(area[0]), 1e-6))
        self.radius = tip_radius * np.power(area, power)
        self.radius *= np.maximum(1.0, (base_radius / self.radius[0]) * np.power(area / area[0], 0.6))
        # A trunk tapers evenly from foot to top, whatever leaves it on the way.
        lead = np.where(self.leader)[0]
        if len(lead) > 2:
            top = self.pos[lead, 1].max()
            even = base_radius * (1 - 0.97 * np.power(np.clip(self.pos[lead, 1] / top, 0, 1), 0.9))
            self.radius[lead] = np.maximum(self.radius[lead], even)
        self.tips = np.array([i for i in range(n) if not self.children[i]])
        return self

    def smooth(self, passes=2):
        """Takes the kinks out of the grown paths (the root, the trunk and the tips stay put)."""
        for _ in range(passes):
            new = self.pos.copy()
            for i in range(1, len(self.pos)):
                kids = self.children[i]
                if not kids or self.leader[i]:
                    continue
                new[i] = 0.5 * self.pos[i] + 0.25 * self.pos[self.parent[i]] + 0.25 * np.mean(self.pos[kids], axis=0)
            self.pos = new

    def chains(self):
        """The skeleton as branches: each a run of points from where it leaves its parent branch to its tip."""
        out = []
        starts = [(0, -1)]
        while starts:
            i, before = starts.pop()
            run = [before] if before >= 0 else []
            while True:
                run.append(i)
                kids = self.children[i]
                if not kids:
                    break
                main = max(kids, key=lambda k: (self.leader[k], self.radius[k]))
                starts += [(k, i) for k in kids if k != main]
                i = main
            out.append(run)
        return out


def grow_broadleaf(frame, sp, rng):
    """A trunk, then limbs grown by space colonization towards points scattered through the crown's egg."""
    h, e = frame.height, ENVELOPE["broadleaf"]
    card = sp["foliage"]["size"]
    margin = card * 0.55          # the cards reach on past the branch tips
    step = sp["grow"]["step"]
    bottom, top = (e["middle"] - e["halfHeight"]) * h, min(1.0, e["middle"] + e["halfHeight"]) * h
    mid, half = e["middle"] * h, e["halfHeight"] * h
    radius = e["reach"] * frame.width

    # Where leaves want to be: mostly in a shell under the crown's surface, some through the inside.
    count = sp["grow"]["points"]
    pts = []
    shape = sp["grow"].get("shape", "egg")
    # Real crowns are lumpy: each big limb carries its own mass of leaves, with sky between. So most points gather
    # around a few centers, set near the crown's surface.
    clumps = []
    while len(clumps) < sp["grow"].get("clumps", 0):
        d = rng.normal(size=3)
        d /= np.linalg.norm(d)
        if d[1] > -0.75:
            clumps.append(d * rng.uniform(0.5, 0.82))
    clumps = np.array(clumps)
    clump_size, stray = sp["grow"].get("clump_size", 0.4), sp["grow"].get("stray", 0.12)
    # And no crown is a ball: a few sides of it are set back, each tree's own.
    dents = [(v / np.linalg.norm(v), rng.uniform(0.5, 1.0) * sp["grow"].get("dent", 0.0))
             for v in rng.normal(size=(sp["grow"].get("dents", 0), 3))]
    # Wind-shaped crowns (a Monterey cypress on the shore), all off unless a species asks: `flat` cuts the crown off at
    # that share of the way up its egg, `pads` squashes the clumps into flat shelves (their height over their width),
    # and `wind` thins the side the wind comes from (-x), as salt and gales prune it.
    flat, pads, wind = sp["grow"].get("flat"), sp["grow"].get("pads"), sp["grow"].get("wind", 0.0)
    while len(pts) < count:
        d = rng.normal(size=3)
        d /= np.linalg.norm(d)
        r = rng.uniform(0.72, 0.97) if rng.random() < sp["grow"]["shell"] else rng.uniform(0.25, 0.72) ** 0.8
        if pads:
            if len(clumps) and np.linalg.norm((clumps - d * r) * np.array([1.0, 1.0 / pads, 1.0]), axis=1).min() > clump_size and rng.random() > stray:
                continue
        elif len(clumps) and np.linalg.norm(clumps - d * r, axis=1).min() > clump_size and rng.random() > stray:
            continue
        if r > 1.0 - sum(depth * max(0.0, float(np.dot(d, towards))) ** 2 for towards, depth in dents):
            continue
        if flat is not None and d[1] * r > flat:
            continue
        if wind and d[0] < 0 and rng.random() < wind * min(1.0, -d[0] * 1.6):
            continue
        p = np.array([d[0] * r * radius, mid + d[1] * r * half, d[2] * r * radius])
        if p[1] > top - margin * 0.6 or p[1] < bottom + 0.2:
            continue
        if frame.inside(p, margin) < 0:
            continue
        if shape == "pyramid":
            # Narrower towards the top (sweetgum, a young tulip poplar): keep fewer points high and wide.
            up = (p[1] - bottom) / (top - bottom)
            if math.hypot(p[0], p[2]) > radius * (1.05 - 0.75 * up):
                continue
        pts.append(p)
    pts = np.array(pts)

    sk = Skeleton()
    # The trunk: up to the fork (or, for a tree with a leader, most of the way to the top), wandering a little.
    trunk_top = bottom + (top - bottom) * sp["grow"]["trunk"]
    lean = rng.normal(size=2) * 0.012
    if sp["grow"].get("lean"):
        lean = lean + np.array([sp["grow"]["lean"], 0.0])     # (leaning away from the wind, towards +x)
    wander = rng.normal(size=(64, 2)) * 0.06
    last, y, k = sk.add((0, 0, 0), -1, True), 0.0, 0
    while y < trunk_top:
        y = min(y + step * 1.5, trunk_top)
        off = lean * y + wander[k % 64] * min(1.0, y / (h * 0.3))
        last = sk.add((off[0], y, off[1]), last, True)
        k += 1

    influence, kill = sp["grow"]["influence"], step * sp["grow"].get("kill", 2.2)
    tropism = np.array([sp["grow"].get("sweep", 0.0), sp["grow"].get("lift", 0.0), 0.0])
    alive = np.ones(len(pts), dtype=bool)
    pos = np.array(sk.pos)
    stalls = 0
    for _ in range(400):
        if not alive.any():
            break
        live = np.where(alive)[0]
        # Each point pulls on the branch point nearest it.
        d = pts[live, None, :] - pos[None, :, :]
        dist = np.linalg.norm(d, axis=2)
        near = np.argmin(dist, axis=1)
        nd = dist[np.arange(len(live)), near]
        pull = nd < influence
        if not pull.any():
            # Nothing in reach yet: the top of the trunk makes for the nearest points.
            pull = nd < nd.min() * 1.3
        grown = {}
        for li in np.where(pull)[0]:
            v = d[li, near[li]] / max(nd[li], 1e-6)
            grown.setdefault(int(near[li]), []).append(v)
        added = []
        for node, pulls in grown.items():
            # (A little chance in each step keeps a point pulled two ways from growing the same twig again and again.)
            direction = np.mean(pulls, axis=0) + tropism + rng.normal(size=3) * 0.12
            n = np.linalg.norm(direction)
            if n < 1e-6:
                continue
            p = pos[node] + direction / n * step
            if frame.inside(p, margin * 0.5) < 0 and p[1] > bottom:
                continue
            if np.linalg.norm(pos - p, axis=1).min() < step * 0.35:
                continue
            added.append((p, node))
        if not added:
            # Whatever is still pulling can't be reached: let it go, and carry on with the rest.
            stalls += 1
            alive[live[pull]] = False
            if stalls > 12:
                break
            continue
        for p, node in added:
            sk.add(p, node)
        pos = np.array(sk.pos)
        # Points that have been reached stop pulling.
        fresh = np.array([p for p, _ in added])
        reached = np.linalg.norm(pts[live, None, :] - fresh[None, :, :], axis=2).min(axis=1) < kill
        alive[live[reached]] = False
    sk.finish(sp["bark"]["trunk"] * h, sp["bark"]["twig"], sp["bark"].get("taper", 2.4))
    sk.smooth(2)
    return sk


def grow_conifer(frame, sp, rng):
    """A straight leader with whorls of branches, each as long as the cone is wide where it ends."""
    h, e = frame.height, ENVELOPE["conifer"]
    g = sp["grow"]
    card = sp["foliage"]["size"]
    margin = card * 0.45
    sk = Skeleton()
    lean = rng.normal(size=2) * 0.008
    step = h / 60
    # The branches stop where the cone gets too narrow for a card. The leader goes on to the tip: the narrow top of
    # the cone is clothed by small cards on the leader itself (foliage_mesh), so the tree comes to a point like the
    # shape a ball meets, with no tuft standing on its own above the last branches.
    branched = 60
    while branched > 30 and float(frame.reach(branched * step)) < card * 0.3:
        branched -= 1
    last = 60
    while last > branched and float(frame.reach(last * step)) < 0.2:
        last -= 1
    trunk = [sk.add((0, 0, 0), -1, True)]
    for k in range(1, last + 1):
        y = k * step
        trunk.append(sk.add((lean[0] * y, y, lean[1] * y), trunk[-1], True))

    def trunk_at(y):
        return trunk[int(np.clip(round(y / step), 0, last))]

    bottom, top = e["bottom"] * h + 0.15, branched * step
    whorls = g["whorls"]
    turn = rng.uniform(0, math.tau)
    for w in range(whorls):
        t = (w + rng.uniform(-0.25, 0.25)) / (whorls - 1)
        y0 = bottom + (top - bottom) * np.clip(t, 0, 1) ** g.get("spacing", 1.0)
        up = (y0 / h - e["bottom"]) / (1 - e["bottom"])              # 0 lowest whorl … 1 the tip
        count = max(3, int(round(g["branches"] * (1 - 0.35 * up) + rng.uniform(-0.6, 0.6))))
        # Low branches sag under their own weight; high ones still reach up.
        pitch = math.radians(g["pitch_low"] + (g["pitch_high"] - g["pitch_low"]) * up + rng.uniform(-6, 6))
        turn += 2.4 + rng.uniform(-0.3, 0.3)
        for b in range(count):
            az = turn + b * math.tau / count + rng.uniform(-0.25, 0.25)
            out = np.array([math.cos(az), 0.0, math.sin(az)])
            length = g["fill"] * rng.uniform(0.82, 1.0)
            segs = max(3, int(round(float(frame.reach(y0)) / (h * 0.035))))
            base = sk.pos[trunk_at(y0)]
            node, p = trunk_at(y0), np.array(base)
            reach0 = float(frame.reach(y0))
            if reach0 - margin <= 0.05:
                continue
            for s in range(1, segs + 1):
                f = s / segs
                # Out along the branch; the tip curls back up (or droops further) by `curl`.
                ang = pitch + math.radians(g.get("curl", 0)) * f * f
                r = (reach0 - margin) * length * f
                y = y0 + math.tan(ang) * r * 0.6 + math.sin(f * math.pi) * g.get("arch", 0.0) * reach0
                q = np.array([base[0] + out[0] * r, y, base[2] + out[2] * r])
                # Never past the cone at the height it has got to.
                lim = float(frame.reach(q[1])) - margin
                rr = math.hypot(q[0], q[2])
                if lim <= 0.02:
                    break
                if rr > lim:
                    q[0] *= lim / rr
                    q[2] *= lim / rr
                node = sk.add(q, node)
                # Side shoots off the outer two thirds, in the branch's own plane, shorter towards the tip.
                if f > 0.3 and s < segs and rng.random() < g["laterals"]:
                    side = np.array([-out[2], 0.0, out[0]]) * (1 if (s + b) % 2 else -1)
                    ll = reach0 * g["lateral_length"] * (1.15 - f) * rng.uniform(0.7, 1.1)
                    ln, lp = node, q.copy()
                    for u in range(1, 4):
                        lp = lp + (side * 0.8 + out * 0.6 + np.array([0, -0.12, 0])) * ll / 3
                        lim = float(frame.reach(lp[1])) - margin
                        rr = math.hypot(lp[0], lp[2])
                        if lim <= 0.02:
                            break
                        if rr > lim:
                            lp[0] *= lim / rr
                            lp[2] *= lim / rr
                        ln = sk.add(lp.copy(), ln)
    sk.finish(sp["bark"]["trunk"] * h, sp["bark"]["twig"], sp["bark"].get("taper", 2.2))
    return sk


# ---- meshes ------------------------------------------------------------------------------------------

class Mesh:
    """Triangles with a normal, UV and color per vertex. Color: r shade, g how much it flutters in wind, b its own phase."""

    def __init__(self):
        self.v, self.n, self.uv, self.c, self.tri = [], [], [], [], []

    def add(self, v, n, uv, c, tri):
        base = sum(len(a) for a in self.v)
        self.v.append(np.asarray(v, dtype=np.float32))
        self.n.append(np.asarray(n, dtype=np.float32))
        self.uv.append(np.asarray(uv, dtype=np.float32))
        self.c.append(np.asarray(c, dtype=np.float32))
        self.tri.append(np.asarray(tri, dtype=np.int32) + base)

    def done(self):
        if not self.v:
            return np.zeros((0, 3), np.float32), np.zeros((0, 3), np.float32), np.zeros((0, 2), np.float32), np.zeros((0, 3), np.float32), np.zeros((0, 3), np.int32)
        return tuple(np.concatenate(a) for a in (self.v, self.n, self.uv, self.c, self.tri))


def _perp(d):
    a = np.array([0.0, 1.0, 0.0]) if abs(d[1]) < 0.9 else np.array([1.0, 0.0, 0.0])
    s = np.cross(d, a)
    s /= np.linalg.norm(s)
    return s, np.cross(d, s)


def bark_mesh(sk, frame, min_radius, sides_for, stride_for, bark_tile):
    """Tubes round every branch at least min_radius thick. UVs wrap once round and repeat every bark_tile wu along."""
    m = Mesh()
    for run in sk.chains():
        run = [i for i in run]
        # A branch's first point is on its parent: keep it, then only the points thick enough.
        keep = [run[0]] + [i for i in run[1:] if sk.radius[i] >= min_radius]
        if len(keep) < 2:
            continue
        stride = stride_for(sk.radius[keep[min(1, len(keep) - 1)]])
        idx = keep[::stride]
        if idx[-1] != keep[-1]:
            idx.append(keep[-1])
        if len(idx) < 2:
            continue
        sides = sides_for(sk.radius[idx[min(1, len(idx) - 1)]])
        pts = sk.pos[idx]
        rad = sk.radius[idx].copy()
        if len(run) and run[0] != 0:
            rad[0] = min(rad[0], rad[1] * 1.15)      # where it leaves the parent it's its own thickness, not the parent's
        along, vs, ns, uvs, cs = 0.0, [], [], [], []
        side = None
        for k in range(len(pts)):
            d = pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]
            d /= max(np.linalg.norm(d), 1e-9)
            if side is None:
                side, other = _perp(d)
            else:
                side = side - d * np.dot(side, d)
                side /= max(np.linalg.norm(side), 1e-9)
                other = np.cross(d, side)
            if k:
                along += np.linalg.norm(pts[k] - pts[k - 1])
            sway = np.clip(1.0 - rad[k] / (sk.radius[0] * 0.5), 0, 1) * 0.5
            shade = 0.55 + 0.45 * np.clip(pts[k][1] / frame.height, 0, 1) if not sk.leader[idx[k]] else 0.9
            for s in range(sides + 1):
                a = s * math.tau / sides
                nrm = side * math.cos(a) + other * math.sin(a)
                vs.append(pts[k] + nrm * rad[k])
                ns.append(nrm)
                uvs.append((s / sides * max(1, round(math.tau * rad[k] / bark_tile + 0.5)), along / bark_tile))
                cs.append((shade, sway, 0.0))
        tris = []
        for k in range(len(pts) - 1):
            for s in range(sides):
                a, b = k * (sides + 1) + s, (k + 1) * (sides + 1) + s
                tris += [(a, b, a + 1), (a + 1, b, b + 1)]
        m.add(vs, ns, uvs, cs, tris)
    return m.done()


def foliage_mesh(sk, frame, sp, rng, count, size, cell_choices, bend, lod):
    """
    Leaf cards on the thin ends of the branches. Each is a strip running out along its twig (the spray's stem is at the
    card's bottom middle), rolled about the twig, sagging a little towards its tip. Normals lean towards "out of the
    crown" so the crown shades as one rounded mass, not as so many flat cards.
    """
    f = sp["foliage"]
    m = Mesh()
    h = frame.height
    twigs = np.where(sk.radius <= f["on_radius"])[0]
    twigs = twigs[twigs > 0]
    if len(twigs) == 0:
        return m.done()
    # Tips always carry leaves; points further in are picked to make up the number.
    tips = np.array([i for i in twigs if not sk.children[i]])
    inner = np.array([i for i in twigs if sk.children[i]])
    picks = list(tips)
    if len(picks) > count:
        picks = list(rng.choice(tips, size=count, replace=False))
    elif len(inner):
        extra = min(count - len(picks), len(inner) * 3)
        picks += list(rng.choice(inner, size=extra, replace=extra > len(inner)))
    center_y = (crown_bottom(frame.conifer) + (1.0 - crown_bottom(frame.conifer)) * 0.45) * h
    cols = f["atlas"][0]
    rows = f["atlas"][1]
    jobs = [(i, None) for i in picks]
    if frame.conifer:
        # The top of a conifer: where the cone is too narrow for branches, cards stand on the leader itself, three
        # around it at each step, reaching up and a little out, and no wider than the cone is there.
        spire = [i for i in np.where(sk.leader)[0]
                 if sk.pos[i][1] > h * 0.5 and float(frame.reach(sk.pos[i][1])) < f["size"] * 0.9]
        for k, i in enumerate(spire):
            jobs += [(i, k * 2.4 + j * math.tau / 3) for j in range(3)]
    for i, around in jobs:
        p = sk.pos[i]
        par = sk.pos[sk.parent[i]]
        d = p - par
        d /= max(np.linalg.norm(d), 1e-9)
        outward = np.array([p[0], (p[1] - center_y) * 0.6, p[2]])
        outward /= max(np.linalg.norm(outward), 1e-9)
        if around is None:
            # Leaves spread towards the light: along the twig, turned part-way out of the crown and (broadleaf) up.
            direction = d * f["follow"] + outward * (1 - f["follow"]) + np.array([0, f.get("lift", 0.0), 0]) + rng.normal(size=3) * f.get("scatter", 0.15)
        else:
            direction = np.array([math.cos(around) * 0.5, 1.0, math.sin(around) * 0.5])
        direction /= np.linalg.norm(direction)
        side, _ = _perp(direction)
        # Lying across "up" to start with (a spray is flat), then rolled.
        flat = np.cross(direction, np.array([0.0, 1.0, 0.0]))
        if np.linalg.norm(flat) > 0.2:
            side = flat / np.linalg.norm(flat)
        roll = rng.uniform(-1, 1) * (math.radians(f["roll"]) if around is None else 0.3)
        normal = np.cross(side, direction)
        side = side * math.cos(roll) + normal * math.sin(roll)
        normal = np.cross(side, direction)
        if np.dot(normal, outward) + normal[1] * 0.5 < 0:
            normal = -normal
        s = size * rng.uniform(0.8, 1.15)
        # A card that would end outside the shape a ball meets is cut short until it doesn't.
        for _ in range(10 if around is None else 30):
            tip = p + direction * s * (1 - f.get("back", 0.15))
            half = s * 0.5 * f.get("aspect", 1.0)
            if around is not None:
                half = min(half, float(frame.reach(p[1])) + 0.02 * frame.width)
            across = side * half
            if min(frame.inside(tip), frame.inside(tip + across), frame.inside(tip - across),
                   frame.inside(p + across), frame.inside(p - across)) >= -0.03 * frame.width and tip[1] < h * 1.02:
                break
            s *= 0.88
        if lod and around is None and s < size * 0.3:
            continue          # (a scrap of a bough card, on its own at the tip of the light model, only looks adrift)
        start = p - direction * s * f.get("back", 0.15)
        cell = cell_choices[rng.integers(len(cell_choices))]
        u0, v0 = (cell % cols) / cols, (cell // cols) / rows
        du, dv = 1.0 / cols, 1.0 / rows
        if rng.random() < 0.5:
            u0, du = u0 + du, -du                      # mirrored, so two cards of one spray don't look the same
        # How deep in the crown: darker inside and low, where less sky reaches.
        # (The cards on the leader are the top of the tree, in full light, though they start on its axis.)
        depth = float(np.clip(frame.inside(p) / max(float(frame.reach(p[1])), 0.3), 0, 1)) if around is None else 0.2
        high = float(np.clip((p[1] / h - crown_bottom(frame.conifer)) / (1 - crown_bottom(frame.conifer)), 0, 1))
        shade = float(np.clip(1.0 - 0.75 * depth ** 0.8, 0.25, 1.0)) * (0.62 + 0.38 * high)
        phase = rng.random()
        rows_n = 1 if lod else 2
        vs, ns, uvs, cs = [], [], [], []
        for r in range(rows_n + 1):
            t = r / rows_n
            sag = -bend * s * t * t
            c = start + direction * s * t + np.array([0.0, sag, 0.0]) + normal * (bend * 0.5 * s * math.sin(t * math.pi))
            for x in (-0.5, 0.5):
                q = c + side * half * 2 * x
                vs.append(q)
                o = np.array([q[0], (q[1] - center_y) * 0.6, q[2]])
                o /= max(np.linalg.norm(o), 1e-9)
                # (More so for the light model: its few big cards must not show as so many facets.)
                own = 0.12 if lod else 0.35
                n = normal * own + o * (1 - own) + np.array([0, 0.2, 0])
                ns.append(n / np.linalg.norm(n))
                uvs.append((u0 + du * (x + 0.5), v0 + dv * (1 - t)))
                cs.append((shade, 0.35 + 0.65 * t, phase))
        tris = []
        for r in range(rows_n):
            a = r * 2
            tris += [(a, a + 1, a + 2), (a + 1, a + 3, a + 2)]
        m.add(vs, ns, uvs, cs, tris)
    return m.done()


def normalize(parts, frame):
    """World units to the game's unit mesh: one unit tall, and `width` across is one unit (normals follow)."""
    out = []
    for v, n, uv, c, tri in parts:
        v = v / np.array([frame.width, frame.height, frame.width], dtype=np.float32)
        n = n * np.array([frame.width, frame.height, frame.width], dtype=np.float32)
        n = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
        out.append((v.astype(np.float32), n.astype(np.float32), uv, c, tri))
    return out


def check_envelope(foliage_v, bark_v, kind, tolerance):
    """
    How the unit mesh sits in the shape a ball meets. Returns (worst, share): how far the foliage pokes out sideways
    at worst (share of the width), and how much of the shape's outline the foliage reaches at all. Raises if it pokes
    out by more than `tolerance`.
    """
    y = foliage_v[:, 1]
    r = np.hypot(foliage_v[:, 0], foliage_v[:, 2])
    # Above the top and below the crown's bottom the shape has no width: measure against its nearest level.
    yc = np.clip(y, crown_bottom(kind) + 0.02, 0.985)
    out = r - crown_reach(kind, yc)
    over_top = float(max(y.max() - 1.0, 0))
    under = float(max(crown_bottom(kind) - np.percentile(y, 1), 0))
    worst = float(np.percentile(out, 99.5))
    levels = np.linspace(crown_bottom(kind) + 0.03, 0.93, 12)
    filled = []
    for lv in levels:
        band = np.abs(y - lv) < 0.04
        filled.append(float(r[band].max() / max(float(crown_reach(kind, lv)), 1e-6)) if band.any() else 0.0)
    share = float(np.mean(np.clip(filled, 0, 1)))
    if worst > tolerance or over_top > tolerance or under > 0.08:
        raise ValueError(f"the crown pokes out of the shape a ball meets: {worst:.3f} sideways, {over_top:.3f} over the top, {under:.3f} under (allowed {tolerance})")
    if share < 0.6:
        raise ValueError(f"the crown only fills {share:.0%} of the shape a ball meets")
    profile = [round(float(r[np.abs(y - lv) < 0.04].max()) if (np.abs(y - lv) < 0.04).any() else 0.0, 4) for lv in levels]
    return worst, share, [round(float(lv), 3) for lv in levels], profile


def join(*meshes):
    """Several meshes' arrays (as Mesh.done() gives them) as one."""
    meshes = [m for m in meshes if len(m[0])]
    if not meshes:
        return Mesh().done()
    out, base = [[], [], [], [], []], 0
    for v, n, uv, c, tri in meshes:
        for k, a in enumerate((v, n, uv, c)):
            out[k].append(a)
        out[4].append(tri + base)
        base += len(v)
    return tuple(np.concatenate(a) for a in out)


def moss_mesh(sk, frame, sp, rng, count, size, cell, lod):
    """
    Hanging cards (Spanish moss on a live oak): strands hung from the limbs inside the crown, each a card running
    straight down from its limb (the strands' tops are at the cell's bottom middle), turned its own way about the
    vertical, and cut short where it would hang out of the shape a ball meets.
    """
    f, m = sp["foliage"], sp["moss"]
    out = Mesh()
    cols, rows = f["atlas"]
    h = frame.height
    # Limbs, not twigs: points a little thicker than where the leaves are, in the crown and not too near its top.
    limbs = [i for i in range(1, len(sk.pos))
             if f["on_radius"] < sk.radius[i] < m.get("thickest", 0.12)
             and sk.pos[i][1] > crown_bottom(frame.kind) * h + 1.0 and sk.pos[i][1] < h * m.get("highest", 0.85)]
    if not limbs:
        return out.done()
    for i in rng.choice(limbs, size=min(count, len(limbs) * 2), replace=count > len(limbs)):
        p = sk.pos[i] + rng.normal(size=3) * np.array([0.15, 0.05, 0.15])
        down = np.array([rng.normal() * 0.12, -1.0, rng.normal() * 0.12])
        down /= np.linalg.norm(down)
        az = rng.uniform(0, math.tau)
        side = np.array([math.cos(az), 0.0, math.sin(az)])
        normal = np.cross(side, down)
        normal /= np.linalg.norm(normal)
        s = size * rng.uniform(0.6, 1.2)
        for _ in range(12):
            tip = p + down * s
            half = s * 0.5 * m.get("aspect", 0.45)
            if min(frame.inside(tip, 0.0), frame.inside(tip + side * half), frame.inside(tip - side * half),
                   frame.inside(p + side * half), frame.inside(p - side * half)) >= -0.02 * frame.width and tip[1] > 0.5:
                break
            s *= 0.85
        if s < size * 0.25:
            continue
        u0, v0 = (cell % cols) / cols, (cell // cols) / rows
        du, dv = 1.0 / cols, 1.0 / rows
        if rng.random() < 0.5:
            u0, du = u0 + du, -du
        high = float(np.clip((p[1] / h - crown_bottom(frame.kind)) / (1 - crown_bottom(frame.kind)), 0, 1))
        shade = (0.62 + 0.3 * high) * m.get("shade", 0.9)
        phase = rng.random()
        rows_n = 1 if lod else 3
        vs, ns, uvs, cs = [], [], [], []
        for r in range(rows_n + 1):
            t = r / rows_n
            # (Hanging moss swings out a little at its foot.)
            c = p + down * s * t + normal * (0.06 * s * t * t)
            for x in (-0.5, 0.5):
                q = c + side * half * 2 * x
                vs.append(q)
                o = np.array([q[0], 0.0, q[2]])
                o /= max(np.linalg.norm(o), 1e-9)
                n = normal * 0.3 + o * 0.7
                ns.append(n / np.linalg.norm(n))
                uvs.append((u0 + du * (x + 0.5), v0 + dv * (1 - t)))
                cs.append((shade, 0.5 + 0.5 * t, phase))
        tris = []
        for r in range(rows_n):
            a = r * 2
            tris += [(a, a + 1, a + 2), (a + 1, a + 3, a + 2)]
        out.add(vs, ns, uvs, cs, tris)
    return out.done()


# ---- palms -------------------------------------------------------------------------------------------

def palm_trunk(frame, g, b, rng):
    """
    The path of a palm's trunk from its foot to the heart of its crown: a gentle bow (`curve`, a share of the height,
    at its middle) and a lean (`lean`, the top's offset as a share of the mesh's width), each in its own direction.
    Both are kept small: the ball meets a straight trunk, and the crown has to sit inside the shape round the axis.
    """
    h = frame.height
    top = g.get("heart", 0.84) * h
    a_bow, a_lean = rng.uniform(0, math.tau), rng.uniform(0, math.tau)
    bow = np.array([math.cos(a_bow), 0.0, math.sin(a_bow)]) * g.get("curve", 0.02) * h
    lean = np.array([math.cos(a_lean), 0.0, math.sin(a_lean)]) * g.get("lean", 0.03) * frame.width
    n = 48
    s = np.linspace(0, 1, n + 1)
    pts = np.stack([np.zeros_like(s), s * top, np.zeros_like(s)], axis=1)
    pts += bow[None, :] * (4 * s * (1 - s))[:, None] + lean[None, :] * (s * s)[:, None]
    return pts


def palm_trunk_mesh(path, frame, g, b, rng, lod):
    """
    A tube along the trunk's path. Thick at the foot (`flare`), thinning (or swelling, `bulge`) to `top` of its foot's
    thickness under the crown. In the full model, rings of leaf scars every `rings` wu, as a groove and a darker band;
    under the crown, for `boots` of the trunk's length, the stubs of old leaf bases: rough, thicker and darker.
    """
    h = frame.height
    base = b["trunk"] * h
    length = float(np.sum(np.linalg.norm(np.diff(path, axis=0), axis=1)))
    spacing = g.get("rings", 0.12)
    rows = min(240, max(16, int(length / spacing * 2))) if not lod else 14
    sides = 12 if not lod else 6
    boots = g.get("boots", 0.0)
    s_path = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]) / length
    m = Mesh()
    vs, ns, uvs, cs = [], [], [], []
    side = None
    jag = rng.uniform(0.85, 1.15, size=(rows + 1, sides + 1))
    for k in range(rows + 1):
        s = k / rows
        p = np.array([np.interp(s, s_path, path[:, j]) for j in range(3)])
        q = np.array([np.interp(min(s + 0.01, 1), s_path, path[:, j]) for j in range(3)]) - np.array([np.interp(max(s - 0.01, 0), s_path, path[:, j]) for j in range(3)])
        d = q / max(np.linalg.norm(q), 1e-9)
        if side is None:
            side, other = _perp(d)
        else:
            side = side - d * np.dot(side, d)
            side /= max(np.linalg.norm(side), 1e-9)
            other = np.cross(d, side)
        r = base * (1 - (1 - g.get("top", 0.85)) * s) * (1 + g.get("flare", 0.25) * math.exp(-s * 14))
        r *= 1 + g.get("bulge", 0.0) * math.sin(math.pi * s) ** 2
        shade = 0.85
        if not lod:
            ring = 0.5 + 0.5 * math.cos(math.tau * s * length / spacing)
            r *= 1 - g.get("ring_depth", 0.04) * ring ** 6
            shade *= 1 - 0.22 * ring ** 6
        boot = boots > 0 and s > 1 - boots
        if boot:
            r *= 1 + g.get("boot_swell", 0.35)
            shade *= 0.72
        for t in range(sides + 1):
            a = t * math.tau / sides
            nrm = side * math.cos(a) + other * math.sin(a)
            rr = r * (jag[k, t % sides] if boot and not lod else 1.0)
            vs.append(p + nrm * rr)
            ns.append(nrm)
            uvs.append((t / sides * max(1, round(math.tau * base / b["tile"] + 0.5)), s * length / b["tile"]))
            cs.append((shade, 0.0, 0.0))
    tris = []
    for k in range(rows):
        for t in range(sides):
            a, c = k * (sides + 1) + t, (k + 1) * (sides + 1) + t
            tris += [(a, c, a + 1), (a + 1, c, c + 1)]
    m.add(vs, ns, uvs, cs, tris)
    return m.done()


def palm_fronds(heart, frame, sp, rng, count, cells, lod, dead=False):
    """
    A crown of fronds springing from the heart, arranged round it by the golden angle: the youngest reach up
    (`rise_top`, degrees above level as they set off), the oldest out and down (`rise_low`), each bowing under its own
    weight (`droop_top`, `droop_low`: degrees it bends by its tip) and as long as `length` of the crown's reach. A frond is
    a card along its arch, `width` of its length across, folded along its midrib (`fold`: the edges hang that share of
    its half-width below it, so feather leaflets hang in a V and a fan blade cups), and twisted a little (`twist`).
    Dead fronds hang straight down against the trunk. Each is shortened until it's inside the shape a ball meets.
    """
    g, f = sp["grow"], sp["foliage"]
    out = Mesh()
    cols, rows = f["atlas"]
    h = frame.height
    reach = float(crown_reach("palm", heart[1] / h)) * frame.width
    rows_n = 3 if lod else 7
    turn = rng.uniform(0, math.tau)
    for k in range(count):
        young = k / max(count - 1, 1)                                    # 0 the youngest ... 1 the oldest
        az = turn + k * 2.39996 + rng.uniform(-0.15, 0.15)
        out_dir = np.array([math.cos(az), 0.0, math.sin(az)])
        if dead:
            rise, droop = math.radians(-70 + rng.uniform(-10, 8)), math.radians(10)
            length = reach * g.get("dead_length", 0.55) * rng.uniform(0.8, 1.1)
        else:
            rise = math.radians(g.get("rise_top", 65) + (g.get("rise_low", -20) - g.get("rise_top", 65)) * young + rng.uniform(-8, 8))
            droop = math.radians(g.get("droop_top", 15) + (g.get("droop_low", 70) - g.get("droop_top", 15)) * young + rng.uniform(-8, 8))
            length = reach * g.get("length", 1.0) * rng.uniform(0.88, 1.08)
        width = f.get("width", 0.35)
        fold = f.get("fold", 0.3)
        twist = math.radians(f.get("twist", 15)) * rng.uniform(-1, 1)
        start = heart + out_dir * reach * 0.03

        def arch(L):
            pts, p = [start], start.copy()
            for i in range(1, rows_n + 1):
                t = i / rows_n
                e = rise - droop * t ** 1.6
                p = p + (out_dir * math.cos(e) + np.array([0, math.sin(e), 0])) * L / rows_n
                pts.append(p.copy())
            return np.array(pts)

        for _ in range(30):
            pts = arch(length)
            half = length * width * 0.5
            across = np.cross(out_dir, [0.0, 1.0, 0.0])
            across /= np.linalg.norm(across)
            ok = all(frame.inside(q) >= -0.025 * frame.width and frame.inside(q + across * half) >= -0.03 * frame.width
                     and frame.inside(q - across * half) >= -0.03 * frame.width and q[1] < h * 1.01 for q in pts[1:])
            if ok:
                break
            length *= 0.92
        if lod and length < reach * 0.3:
            continue
        cell = cells[rng.integers(len(cells))]
        u0, v0 = (cell % cols) / cols, (cell // cols) / rows
        du, dv = 1.0 / cols, 1.0 / rows
        if rng.random() < 0.5:
            u0, du = u0 + du, -du
        phase = rng.random()
        high = float(np.clip((heart[1] / h - crown_bottom("palm")) / (1 - crown_bottom("palm")), 0, 1))
        shade = (0.95 - 0.35 * young) * (0.75 + 0.25 * high) * (0.8 if dead else 1.0)
        vs, ns, uvs, cs = [], [], [], []
        for i, q in enumerate(pts):
            t = i / rows_n
            d = pts[min(i + 1, rows_n)] - pts[max(i - 1, 0)]
            d /= max(np.linalg.norm(d), 1e-9)
            a = np.cross(d, [0.0, 1.0, 0.0])
            a = a / np.linalg.norm(a) if np.linalg.norm(a) > 1e-3 else across
            up = np.cross(a, d)
            # Twisting more towards the tip, as a frond turns its face to the light.
            tw = twist * t
            a, up = a * math.cos(tw) + up * math.sin(tw), up * math.cos(tw) - a * math.sin(tw)
            half = length * width * 0.5 * (0.35 + 0.65 * min(1.0, t * 3)) if f.get("taper", True) else length * width * 0.5
            for x in (-1.0, 0.0, 1.0):
                pnt = q + a * half * x - up * (fold * half * abs(x))
                vs.append(pnt)
                o = pnt - heart
                o /= max(np.linalg.norm(o), 1e-9)
                n = up * 0.4 + o * 0.6
                ns.append(n / np.linalg.norm(n))
                uvs.append((u0 + du * (x * 0.5 + 0.5), v0 + dv * (1 - t)))
                cs.append((shade, 0.25 + 0.75 * t, phase))
        tris = []
        for i in range(rows_n):
            for c in range(2):
                a0, b0 = i * 3 + c, (i + 1) * 3 + c
                tris += [(a0, a0 + 1, b0), (a0 + 1, b0 + 1, b0)]
        out.add(vs, ns, uvs, cs, tris)
    return out.done()


def build_palm(sp, aspect, seed):
    """One palm: a bare trunk to the heart of a ball of fronds (TreeShape's palm crown). See palm_trunk and palm_fronds."""
    rng = np.random.default_rng(seed)
    frame = Frame("palm", sp["height"], aspect)
    g, f, b = sp["grow"], sp["foliage"], sp["bark"]
    path = palm_trunk(frame, g, b, rng)
    heart = path[-1]
    cells = f["atlas"][0] * f["atlas"][1]
    dead_cells = sp["leaf"].get("dead_cells", [])
    live = [c for c in range(cells - 1) if c not in dead_cells]
    lod0_bark = palm_trunk_mesh(path, frame, g, b, rng, lod=0)
    lod1_bark = palm_trunk_mesh(path, frame, g, b, rng, lod=1)
    lod0_leaves = palm_fronds(heart, frame, sp, rng, f["lod0_cards"], live, lod=0)
    lod1_leaves = palm_fronds(heart, frame, sp, rng, f["lod1_cards"], [cells - 1], lod=1)
    if g.get("dead", 0) and dead_cells:
        lod0_leaves = join(lod0_leaves, palm_fronds(heart, frame, sp, rng, g["dead"], dead_cells, lod=0, dead=True))
        lod1_leaves = join(lod1_leaves, palm_fronds(heart, frame, sp, rng, max(1, g["dead"] // 2), dead_cells, lod=1, dead=True))
    lod0 = normalize([lod0_bark, lod0_leaves], frame)
    lod1 = normalize([lod1_bark, lod1_leaves], frame)
    return frame, {"bark": lod0[0], "leaves": lod0[1]}, {"bark": lod1[0], "leaves": lod1[1]}


def build_variant(sp, aspect, seed):
    """One tree of a species: returns (frame, lod0, lod1) with each lod as {"bark": arrays, "leaves": arrays} in unit space."""
    if sp["kind"] == "palm":
        return build_palm(sp, aspect, seed)
    rng = np.random.default_rng(seed)
    conifer = sp["kind"] == "conifer"
    frame = Frame(conifer, sp["height"], aspect)
    sk = grow_conifer(frame, sp, rng) if conifer else grow_broadleaf(frame, sp, rng)
    f, b = sp["foliage"], sp["bark"]
    trunk = sk.radius[0]
    lod0_bark = bark_mesh(sk, frame, b["lod0_min"],
                          lambda r: 10 if r > trunk * 0.5 else 7 if r > trunk * 0.18 else 5 if r > 0.03 else 4,
                          lambda r: 1 if r > trunk * 0.3 else 2, b["tile"])
    lod1_bark = bark_mesh(sk, frame, b["lod1_min"],
                          lambda r: 6 if r > trunk * 0.5 else 4 if r > trunk * 0.2 else 3,
                          lambda r: 3 if r > trunk * 0.3 else 4, b["tile"])
    cells = f["atlas"][0] * f["atlas"][1]
    # Cells for things other than leaves (leaves.py: `extras` in "leaf", such as moss) come just before the bough's.
    extras = len(sp["leaf"].get("extras", []))
    lod0_leaves = foliage_mesh(sk, frame, sp, rng, f["lod0_cards"], f["size"], list(range(cells - 1 - extras)), f.get("bend", 0.12), lod=0)
    lod1_leaves = foliage_mesh(sk, frame, sp, rng, f["lod1_cards"], f["size"] * f.get("lod1_scale", 1.9), [cells - 1], f.get("bend", 0.12) * 0.5, lod=1)
    if "moss" in sp:
        # (Its own random numbers, so adding moss changes nothing else about the tree.)
        mrng = np.random.default_rng(seed + 7919)
        m, cell = sp["moss"], cells - 1 - extras
        lod0_leaves = join(lod0_leaves, moss_mesh(sk, frame, sp, mrng, m["lod0_cards"], m["size"], cell, lod=0))
        lod1_leaves = join(lod1_leaves, moss_mesh(sk, frame, sp, mrng, m["lod1_cards"], m["size"] * 1.3, cell, lod=1))
    lod0 = normalize([lod0_bark, lod0_leaves], frame)
    lod1 = normalize([lod1_bark, lod1_leaves], frame)
    return frame, {"bark": lod0[0], "leaves": lod0[1]}, {"bark": lod1[0], "leaves": lod1[1]}
