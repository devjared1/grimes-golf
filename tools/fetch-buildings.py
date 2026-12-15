"""
Finds the buildings round a golf course and how tall they are, from the same lidar fetch-canopy.py finds the trees in
(USGS 3DEP, or NOAA's coastal lidar), and their footprints from OpenStreetMap where it has them. Writes the course's
``buildings.json``. Run it through tools/make-course.ps1 or tools/update-buildings.ps1, or directly:

    python tools/fetch-buildings.py --course=courses/bay-hill-golf-club

How it works
------------
1. Footprints: every OpenStreetMap ``building=*`` area over the box (the course's map.osm keeps only the golf ones, so
   the rest are asked of the Overpass API, cached for a month), and those in map.osm.
2. The survey: the one the course's trees came from (named in trees.csv.gz's first line), else the one fetch-canopy.py
   would choose. Only class 6 (building) and class 2 (ground) returns are kept, from the octree down to about
   ``--density`` points per square world unit (fewer than the trees need: a roof is flat, and a house has hundreds of
   points even so). The nodes are those fetch-canopy.py reads, so a course just made reads them from its cache.
3. Heights: for each footprint, the building returns inside it (not within ``INSET`` of its walls) against the ground
   returns in a ring round it. The eave is the ``EAVE_PCT`` percentile of their heights above that ground, the top the
   ``TOP_PCT`` (see the notes on them). Where the lidar has (almost) nothing in a footprint, OpenStreetMap's
   ``height`` / ``building:levels`` tags are used if it has them, else nothing (the game guesses).
4. Buildings OpenStreetMap doesn't have: the 1 m cells with building returns, gaps of a cell closed, joined into
   connected pieces; each of at least ``MIN_AREA`` square world units, at least ``MIN_TOP`` tall, and not on an
   OpenStreetMap footprint, is a building. Its outline is the smallest rectangle round it (any way round) where it
   fills that well, else that rectangle with up to two empty corners notched out of it (an L or a T, a house with
   wings).

A survey with no class 6 classified finds no building of its own, but the mapped ones are still measured, from its
unclassified single returns where they look like a roof (see ROOF_COVER). Whether it has any class 6 is asked of its
octree's top levels first (an even sample of the whole survey, a few megabytes, and the answer is remembered beside the
survey index).

Output: ``buildings.json``: ``{"format": 1, "lidar": <where the heights came from>, "credit": <NOAA's courtesy credit,
or "">, "buildings": [{"from": "osm" | "lidar", "outline": "lat,lon lat,lon ...", "eave": <wu>, "top": <wu>,
"heights": "lidar" | "tags"}, ...]}``, heights above the ground round the building, left out where not known. Only
buildings near the course (its holes and outline, ``NEAR`` world units round) are kept. The game reads it beside the
course, or from the copy a published course carries in its course.json (``buildings``), see docs/development.md.

Needs what fetch-canopy.py needs (numpy, laspy[lazrs]). OpenStreetMap data is (c) OpenStreetMap contributors (ODbL),
which the course credits already.
"""
import argparse
import concurrent.futures
import gzip
import hashlib
import importlib.util
import json
import math
import os
import re
import shutil
import sys
import time
import urllib.parse
import xml.etree.ElementTree as ET

_spec = importlib.util.spec_from_file_location("fetch_canopy", os.path.join(os.path.dirname(os.path.abspath(__file__)), "fetch-canopy.py"))
canopy = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(canopy)
np = canopy.np
log = canopy.log

OVERPASS = ("https://overpass-api.de/api/interpreter", "https://overpass.private.coffee/api/interpreter",
            "https://maps.mail.ru/osm/tools/overpass/api/interpreter")
FORMAT = 1
NEAR = 160.0        # world units round the course's holes and outline that buildings are kept within (the game draws 150)
CELL = 1.0          # the grid of building returns
GROUND_CELL = 2.0   # the grid of ground returns
INSET = 0.7         # building returns this near a footprint's wall are left out (walls, eaves, a footprint a little off)
RING = (1.5, 6.0)   # the ground round a building: this far outside its footprint
# Heights above that ground: the eave from a low percentile of the roof returns, the top from a high one. Measured on
# Bay Hill's 1,500 pitched roofs and The Park's (West Palm Beach) 700 pitched and 280 flat ones: the 5th percentile is
# where the roof's height, followed out to its edge, meets the wall (within 0.05 wu on the median; the 10th is 0.1-0.15
# above it, the 2nd as far below); the 98th is within 0.1 wu of the highest return (chimneys and the odd bird are
# rare). A flat roof's 10th to 95th percentiles are 0.4 wu apart on the median, a pitched one's 1.3-2 wu: the game
# takes a top within a world unit of the eave as a flat roof.
EAVE_PCT, TOP_PCT = 5, 98
MIN_COVER = 0.3     # share of a footprint's cells with building returns for the lidar to be taken as measuring it
MIN_POINTS = 8
MIN_AREA = 40.0     # the smallest building the lidar adds (square world units): a garage, not a shed
MIN_TOP = 2.5       # nor anything lower than a storey (walls, cars, piles misclassified)
MAX_TOP = 120.0
FILL = 0.72         # a piece that fills this much of its smallest rectangle is drawn as the rectangle
NOTCH_EMPTY = 0.12  # a corner of that rectangle this empty (or emptier) is cut away from it: an L or a T
NOTCH_SIDE = 3      # cells: no narrower than this
NOTCH_AREA, NOTCH_SHARE = 16.0, 0.1   # and no smaller than this, nor this share of the rectangle
STOREY = 3.0
# Several buildings the lidar joins into one piece (houses whose eaves nearly touch): a piece of SPLIT_AREA or more is
# cut along the valleys between its roofs: cells lower than SPLIT_LOW of the way (SPLIT_LOW_MOST at most) from the lowest
# to the highest roof within SPLIT_REACH cells, where those differ by SPLIT_RISE or more. Between two houses the roof
# comes down to the eaves; between a house's own wings it stays up at the ridge. It's also cut at gaps in the returns and
# at narrow necks. What's left falls into parts: each with SPLIT_SEED or more square world units to start from, and
# SPLIT_PART once it has taken the cells nearest it, is a building.
# Checked by finding the mapped houses of three courses as if they weren't mapped: at Bay Hill (1,773 of them) 211 were
# in pieces holding two or more before, 23 after, and 42 are cut in two; at Medinah (829) 29, 6 and 41.
SPLIT_AREA = 300.0
SPLIT_REACH = 6
SPLIT_RISE = 0.8
SPLIT_LOW = 0.35
SPLIT_LOW_MOST = 1.0
SPLIT_SEED = 25.0
SPLIT_PART = 100.0
# A survey with no buildings classified still has their roofs, among its unclassified returns. Inside a mapped footprint
# the single returns (a roof gives one, a tree's leaves and branches mostly several) over ROOF_LEAST above the ground are
# taken for a roof where they cover ROOF_COVER of it and at least ROOF_PLANAR of its cells lie in a plane with the cells
# round them (within ROOF_PLANE). The eave is measured as from classified returns; the top only from the cells in a
# plane, since a tree over the roof isn't in one. Checked by hiding the classes of three surveys that have them: see
# "Buildings and their heights" in development.md. Only mapped footprints are measured so; nothing is found by it.
ROOF_LEAST = 2.0
ROOF_COVER = 0.6
ROOF_PLANAR = 0.5
ROOF_PLANE = (0.25, 0.2)   # off the plane (root mean square): a cell in one, and one the top is taken from
ROOF_STEEPEST = 1.2        # nor is the top taken from anything steeper (rise over run)
MIN_CLASSIFIED = 200   # fewer building returns than this over the course, and the survey has no buildings classified
MIN_SAMPLED = 12       # nor if its octree's upper levels (a sixteenth of the points) have fewer than this
# A survey with no building return among this many points sampled evenly over all of it has none classified. All 39
# surveys with buildings the courses use have 110 or more in such a sample (the octree's top 3 to 5 levels); the root
# node alone isn't enough (St. Johns County's has none in 8,539 points, and 4,502 in the top 525,000).
SURVEY_SAMPLE = 300000


# ---- OpenStreetMap ---------------------------------------------------------------------------

def tag_height(text):
    """OpenStreetMap's height: meters ("12", "12 m"), or feet ("40'", "40 ft"); None if it can't be read."""
    if not text:
        return None
    t = text.strip().lower().replace(",", ".")
    m = re.match(r"^([0-9]*\.?[0-9]+)\s*(m|meters?|metres?)?$", t)
    if m:
        return float(m.group(1))
    m = re.match(r"^([0-9]*\.?[0-9]+)\s*('|ft|feet)$", t)
    if m:
        return float(m.group(1)) * 0.3048
    m = re.match(r"^([0-9]+)'\s*([0-9]+)\"?$", t)
    if m:
        return (int(m.group(1)) + int(m.group(2)) / 12) * 0.3048
    return None


def tag_heights(tags):
    """(eave, top) from a building's tags, either None where they don't say."""
    height = tag_height(tags.get("height"))
    try:
        levels = float(tags.get("building:levels", "").strip())
    except ValueError:
        levels = None
    if levels is not None and not 0 < levels < 100:
        levels = None
    if height is not None and not 1.5 < height < 500:
        height = None
    flat = tags.get("roof:shape") == "flat"
    eave = levels * STOREY if levels else None
    if height is not None:
        if flat:
            eave = height
        elif eave is None or eave > height:
            eave = max(2.5, 0.7 * height)
    return eave, height


def assemble(parts):
    """Joins way pieces (lists of points) end to end into closed rings; pieces that don't close are dropped."""
    open_parts = [list(p) for p in parts if len(p) >= 2]
    rings = []
    while open_parts:
        ring = open_parts.pop(0)
        while ring[0] != ring[-1]:
            i = next((i for i, p in enumerate(open_parts) if p[0] == ring[-1] or p[-1] == ring[-1]), -1)
            if i < 0:
                break
            nxt = open_parts.pop(i)
            if nxt[0] != ring[-1]:
                nxt.reverse()
            ring += nxt[1:]
        if len(ring) >= 4 and ring[0] == ring[-1]:
            rings.append(ring)
    return rings


def read_map(path):
    """
    From a course's map.osm: its buildings ([(ring of (lat, lon), tags)]) and the box of its holes and outlines (west,
    south, east, north), or None if it has neither.
    """
    root = ET.parse(path).getroot()
    nodes = {n.get("id"): (float(n.get("lat")), float(n.get("lon"))) for n in root.iter("node")}
    ways = {}
    for w in root.iter("way"):
        refs = [nd.get("ref") for nd in w.iter("nd") if nd.get("ref") in nodes]
        ways[w.get("id")] = ([nodes[r] for r in refs], {t.get("k"): t.get("v") for t in w.iter("tag")})
    buildings, extent = [], []
    for pts, tags in ways.values():
        closed = len(pts) >= 4 and pts[0] == pts[-1]
        if closed and tags.get("building", "no") != "no":
            buildings.append((pts, tags))
        if tags.get("golf") == "hole" or (closed and tags.get("leisure") == "golf_course"):
            extent += pts
    for r in root.iter("relation"):
        tags = {t.get("k"): t.get("v") for t in r.iter("tag")}
        if tags.get("type") != "multipolygon":
            continue
        outer = [ways[m.get("ref")][0] for m in r.iter("member") if m.get("type") == "way" and m.get("role") in ("outer", "") and m.get("ref") in ways]
        for ring in assemble(outer):
            if tags.get("building", "no") != "no":
                buildings.append((ring, tags))
            if tags.get("leisure") == "golf_course":
                extent += ring
    if not extent:
        return buildings, None
    lats, lons = [p[0] for p in extent], [p[1] for p in extent]
    return buildings, (min(lons), min(lats), max(lons), max(lats))


def overpass_buildings(bbox, index_cache):
    """Every OpenStreetMap building over bbox ([(ring of (lat, lon), tags)]), from the Overpass API, cached for a month."""
    w, s, e, n = bbox
    query = (f"[out:json][timeout:120];(way[\"building\"]({s},{w},{n},{e});"
             f"relation[\"building\"][\"type\"=\"multipolygon\"]({s},{w},{n},{e}););out geom tags;")
    key = hashlib.sha1(query.encode("utf-8")).hexdigest()[:16]

    def fetch():
        error = None
        for attempt in range(6):
            url = OVERPASS[attempt % len(OVERPASS)]
            try:
                data = canopy.get(url, tries=2, data=urllib.parse.urlencode({"data": query}).encode("ascii"), timeout=180)
                json.loads(data)   # (a busy server answers with an HTML page)
                return data
            except Exception as ex:
                error = ex
                time.sleep(10 * (attempt + 1))
        raise RuntimeError(f"Overpass didn't answer: {error}")

    data = json.loads(canopy.cached(os.path.join(index_cache, "osm-buildings", f"{key}.json"), 30, fetch))
    found = []
    for el in data.get("elements", []):
        tags = el.get("tags", {})
        if el["type"] == "way":
            ring = [(g["lat"], g["lon"]) for g in el.get("geometry", []) if g]
            if len(ring) >= 4 and ring[0] == ring[-1]:
                found.append((ring, tags))
        elif el["type"] == "relation":
            outer = [[(g["lat"], g["lon"]) for g in m.get("geometry", []) if g] for m in el.get("members", [])
                     if m.get("type") == "way" and m.get("role") in ("outer", "")]
            found += [(ring, tags) for ring in assemble(outer)]
    return found


def merge_footprints(mapped, fetched):
    """The map's buildings and Overpass's, each once (the same ring, near enough, is the same building)."""
    seen, out = set(), []
    for ring, tags in mapped + fetched:
        key = (round(sum(p[0] for p in ring[:-1]) / (len(ring) - 1), 5), round(sum(p[1] for p in ring[:-1]) / (len(ring) - 1), 5))
        if key in seen:
            continue
        seen.add(key)
        out.append((ring, tags))
    return out


# ---- geometry --------------------------------------------------------------------------------

def inside(px, py, ring):
    """Which of the points are inside the ring (an n x 2 array, not closed): an odd number of edge crossings."""
    res = np.zeros(px.shape, bool)
    x0, y0 = ring[:, 0], ring[:, 1]
    x1, y1 = np.roll(x0, -1), np.roll(y0, -1)
    for a, b, c, d in zip(x0, y0, x1, y1):
        if b == d:
            continue
        res ^= ((b > py) != (d > py)) & (px < a + (py - b) * (c - a) / (d - b))
    return res


def edge_distance(px, py, ring):
    """Each point's distance to the ring's nearest edge."""
    best = np.full(px.shape, np.inf)
    x0, y0 = ring[:, 0], ring[:, 1]
    x1, y1 = np.roll(x0, -1), np.roll(y0, -1)
    for a, b, c, d in zip(x0, y0, x1, y1):
        dx, dy = c - a, d - b
        t = np.clip(((px - a) * dx + (py - b) * dy) / max(dx * dx + dy * dy, 1e-12), 0, 1)
        best = np.minimum(best, np.hypot(px - a - t * dx, py - b - t * dy))
    return best


def ring_area(ring):
    x, y = ring[:, 0], ring[:, 1]
    return 0.5 * abs(float(np.sum(x * np.roll(y, -1) - np.roll(x, -1) * y)))


def convex_hull(points):
    pts = sorted(set(map(tuple, points)))
    if len(pts) < 3:
        return np.array(pts, float)

    def half(seq):
        h = []
        for p in seq:
            while len(h) >= 2 and (h[-1][0] - h[-2][0]) * (p[1] - h[-2][1]) - (h[-1][1] - h[-2][1]) * (p[0] - h[-2][0]) <= 0:
                h.pop()
            h.append(p)
        return h
    lower, upper = half(pts), half(reversed(pts))
    return np.array(lower[:-1] + upper[:-1], float)


def min_rectangle(hull):
    """
    The smallest rectangle round a convex hull, any way round: its four corners, its area, and its frame: the direction
    (ux, uy) of its first side and its extent (u0, u1, v0, v1) along that and square to it.
    """
    best = None
    for i in range(len(hull)):
        dx, dy = hull[(i + 1) % len(hull)] - hull[i]
        length = math.hypot(dx, dy)
        if length < 1e-9:
            continue
        ux, uy = dx / length, dy / length
        u = hull[:, 0] * ux + hull[:, 1] * uy
        v = -hull[:, 0] * uy + hull[:, 1] * ux
        area = (u.max() - u.min()) * (v.max() - v.min())
        if best is None or area < best[0]:
            best = (area, ux, uy, u.min(), u.max(), v.min(), v.max())
    area, ux, uy, u0, u1, v0, v1 = best
    return from_frame([(u0, v0), (u1, v0), (u1, v1), (u0, v1)], ux, uy), area, (ux, uy, u0, u1, v0, v1)


def from_frame(uv, ux, uy):
    uv = np.asarray(uv, float)
    return np.column_stack([uv[:, 0] * ux - uv[:, 1] * uy, uv[:, 0] * uy + uv[:, 1] * ux])


def notched_rectangle(piece, frame):
    """
    The outline of a piece of cells (row = y) that doesn't fill its smallest rectangle (an L, a T, a house with
    wings): that rectangle with up to two of its corners cut away where they're empty, so its walls stay square to each
    other. Corners in cell units, counter-clockwise; None where no corner is empty enough to cut.
    """
    ux, uy, u0, u1, v0, v1 = frame
    ys, xs = np.nonzero(piece)
    sub = (np.arange(3) + 0.5) / 3   # (each cell as 3 x 3 samples, so the turned grid has no gaps)
    px = (xs[:, None, None] + sub[None, :, None] + 0 * sub[None, None, :]).ravel()
    py = (ys[:, None, None] + 0 * sub[None, :, None] + sub[None, None, :]).ravel()
    u, v = px * ux + py * uy - u0, -px * uy + py * ux - v0
    width, height = u1 - u0, v1 - v0
    cols, rows = max(int(math.ceil(width)), 1), max(int(math.ceil(height)), 1)
    full = np.zeros((rows, cols), bool)
    full[np.clip(v.astype(int), 0, rows - 1), np.clip(u.astype(int), 0, cols - 1)] = True
    full = shrink(grow(np.pad(full, 1), 1), 1)[1:-1, 1:-1] | full   # (gaps of a cell closed)
    blocked = full.copy()
    notches = {}
    for _ in range(2):
        best = None
        for corner in range(4):
            if corner in notches:
                continue
            # The corner's notch as the top-left of a flipped grid: the biggest a x b block that's nearly all empty.
            g = blocked
            if corner in (1, 2):
                g = g[:, ::-1]
            if corner in (2, 3):
                g = g[::-1, :]
            filled = np.cumsum(np.cumsum(g, axis=0), axis=1)
            b_idx, a_idx = np.mgrid[1:rows + 1, 1:cols + 1]
            area = a_idx * b_idx
            ok = (filled <= NOTCH_EMPTY * area) & (a_idx >= NOTCH_SIDE) & (b_idx >= NOTCH_SIDE) & (a_idx < cols) & (b_idx < rows)
            if not ok.any():
                continue
            i = int(np.argmax(np.where(ok, area, 0)))
            a, b = int(a_idx.ravel()[i]), int(b_idx.ravel()[i])
            if a * b >= max(NOTCH_AREA, NOTCH_SHARE * cols * rows) and (best is None or a * b > best[1] * best[2]):
                best = (corner, a, b)
        if best is None:
            break
        corner, a, b = best
        notches[corner] = (min(a, width - 1), min(b, height - 1))
        # (The next notch mustn't run into this one.)
        rs = slice(0, b) if corner in (0, 1) else slice(rows - b, rows)
        cs = slice(0, a) if corner in (0, 3) else slice(cols - a, cols)
        blocked[rs, cs] = True
    if not notches:
        return None
    w, h = width, height
    pts = []
    for corner, (x, y) in enumerate(((0, 0), (w, 0), (w, h), (0, h))):
        if corner not in notches:
            pts.append((x, y))
            continue
        a, b = notches[corner]
        pts += {0: [(0, b), (a, b), (a, 0)], 1: [(w - a, 0), (w - a, b), (w, b)],
                2: [(w, h - b), (w - a, h - b), (w - a, h)], 3: [(a, h), (a, h - b), (0, h - b)]}[corner]
    return from_frame([(x + u0, y + v0) for x, y in pts], ux, uy)


def label(mask):
    """Connected pieces of a bool grid (8 neighbors): the label of each cell (0 = none) and how many."""
    try:
        from scipy import ndimage
        return ndimage.label(mask, structure=np.ones((3, 3), int))
    except ImportError:
        pass
    labels = np.zeros(mask.shape, np.int32)
    h, w = mask.shape
    count = 0
    for y0, x0 in zip(*np.nonzero(mask)):
        if labels[y0, x0]:
            continue
        count += 1
        labels[y0, x0] = count
        stack = [(y0, x0)]
        while stack:
            y, x = stack.pop()
            for dy in (-1, 0, 1):
                for dx in (-1, 0, 1):
                    yy, xx = y + dy, x + dx
                    if 0 <= yy < h and 0 <= xx < w and mask[yy, xx] and not labels[yy, xx]:
                        labels[yy, xx] = count
                        stack.append((yy, xx))
    return labels, count


def grow(mask, steps=1):
    out = mask.copy()
    for _ in range(steps):
        g = out.copy()
        g[1:] |= out[:-1]
        g[:-1] |= out[1:]
        g[:, 1:] |= out[:, :-1]
        g[:, :-1] |= out[:, 1:]
        out = g
    return out


def shrink(mask, steps=1):
    return ~grow(~mask, steps)


# ---- the lidar -------------------------------------------------------------------------------

def survey_of_trees(trees_path):
    """The survey a course's trees came from, as --project names it (from the file's first line), or None."""
    if not os.path.exists(trees_path):
        return None
    with gzip.open(trees_path, "rt", encoding="utf-8") as f:
        first = f.readline()
    m = re.search(r"USGS 3DEP lidar, survey (\S+?) \(", first)
    if m:
        return m.group(1)
    m = re.search(r"Digital Coast dataset (\d+)", first)
    if m and first.startswith("# Trees from NOAA"):
        return f"noaa-{m.group(1)}"
    return None


def survey_has_buildings(survey, cache, index_cache):
    """
    Whether the survey has building returns (class 6) classified, from its octree's top levels: an even sample of the
    whole survey (see SURVEY_SAMPLE). None if that can't say (too few points near the top, or they can't be read). The
    answer is kept in `index_cache` for the next course of the survey.
    """
    known_path = os.path.join(index_cache, "buildings-classified.json")
    try:
        with open(known_path, encoding="utf-8") as f:
            known = json.load(f)
    except (OSError, ValueError):
        known = {}
    if survey.name in known:
        return known[survey.name]
    found = None
    try:
        import laspy
        nodes = json.loads(canopy.get(f"{survey.root}/ept-hierarchy/0-0-0-0.json"))
        sampled = 0
        for depth in range(6):
            level = [(k, depth, count, 1.0) for k, count in nodes.items() if count > 0 and int(k.split("-")[0]) == depth]
            if not level or len(level) > 150:
                break
            for path in canopy.download_nodes(survey, level, cache):
                classes = np.asarray(laspy.read(path).classification)
                sampled += classes.size
                if (classes == 6).any():
                    found = True
                    break
            if found or sampled >= SURVEY_SAMPLE:
                found = bool(found)
                break
    except Exception as ex:
        log(f"  couldn't sample the survey ({ex})")
        return None
    if found is not None:
        known[survey.name] = found
        os.makedirs(index_cache, exist_ok=True)
        with open(known_path + ".part", "w", encoding="utf-8") as f:
            json.dump(known, f, indent=1, sort_keys=True)
        os.replace(known_path + ".part", known_path)
    return found


def summarize(job):
    """One LAZ file's building returns (x, y, z) and its ground returns summed per ground cell (None if nothing's in the box)."""
    path, box, k, cols, rows, unclassified = job
    import laspy
    las = laspy.read(path)
    cls = np.asarray(las.classification)
    if unclassified:   # (the single returns that aren't classed as anything stand in for the buildings')
        cls = np.where(((cls <= 1) | (cls == 6)) & (np.asarray(las.number_of_returns) == 1), 6, np.where(cls == 2, 2, 0))
    keep = (cls == 6) | (cls == 2)
    if not keep.any():
        return None
    x, y, z, cls = np.asarray(las.x)[keep], np.asarray(las.y)[keep], np.asarray(las.z, np.float64)[keep], cls[keep]
    ok = (x >= box[0]) & (x < box[2]) & (y >= box[1]) & (y < box[3])
    if not ok.any():
        return None
    x, y, z, cls = x[ok], y[ok], z[ok], cls[ok]
    ex, ny = (x - box[0]) * k, (y - box[1]) * k   # world units east and north of the box's corner
    b = cls == 6
    g = ~b
    cell = np.minimum((ny[g] / GROUND_CELL).astype(np.int64), rows - 1) * cols + np.minimum((ex[g] / GROUND_CELL).astype(np.int64), cols - 1)
    cells, which = np.unique(cell, return_inverse=True)
    return (ex[b].astype(np.float32), ny[b].astype(np.float32), z[b].astype(np.float32),
            cells, np.bincount(which, weights=z[g], minlength=cells.size), np.bincount(which, minlength=cells.size))


def read_lidar(survey, bbox, args, unclassified=False):
    """
    The survey's building (or, with `unclassified`, its unclassified single) and ground returns over the box: (box in its frame, its scale, building points as world-unit
    east, north and height arrays, the ground grid with NaN where unmeasured).
    """
    w, s, e, n = bbox
    lat0 = (s + n) / 2
    k = survey.crs.scale(lat0)
    xs, ys = survey.crs.forward(np.array([w, e, w, e, (w + e) / 2, (w + e) / 2, w, e]), np.array([s, s, n, n, s, n, lat0, lat0]))
    box = (float(np.min(xs)), float(np.min(ys)), float(np.max(xs)), float(np.max(ys)))
    area = (box[2] - box[0]) * (box[3] - box[1]) * k * k
    nodes = canopy.overlapping_nodes(survey, box)
    depth = canopy.choose_depth(nodes, area, args.density)
    nodes = [node for node in nodes if node[1] <= depth]
    cols = int(math.ceil((box[2] - box[0]) * k / GROUND_CELL))
    rows = int(math.ceil((box[3] - box[1]) * k / GROUND_CELL))
    gsum, gcount = np.zeros(rows * cols), np.zeros(rows * cols, np.int64)
    bx, by, bz = [], [], []

    def read(part):
        paths = canopy.download_nodes(survey, part, os.path.join(args.cache, survey.name))
        jobs = [(p, box, k, cols, rows, unclassified) for p in paths]
        with concurrent.futures.ProcessPoolExecutor(min(len(jobs), os.cpu_count() or 4, 16) or 1) as pool:
            for got in pool.map(summarize, jobs, chunksize=4):
                if got is None:
                    continue
                x, y, z, cells, sums, counts = got
                bx.append(x), by.append(y), bz.append(z)
                gsum[cells] += sums
                gcount[cells] += counts

    # The octree's upper levels first: an even sixteenth or so of the points. Many surveys have no buildings
    # classified, and those few nodes say so without downloading the rest.
    upper = [node for node in nodes if node[1] <= depth - 2]
    rest = [node for node in nodes if node[1] > depth - 2]
    log(f"Reading {len(nodes)} nodes (to depth {depth}) for {area / 1e6:.1f} km2, about {sum(c for _, _, c, _ in nodes) * 12 / 1e6:.0f} MB "
        f"(cached in {args.cache}), {len(upper)} of them first")
    read(upper)
    if upper and not unclassified and sum(len(b) for b in bx) < MIN_SAMPLED:
        log("  no buildings classified in the upper levels: the rest isn't read")
    elif rest:
        read(rest)
    ground = np.where(gcount > 0, gsum / np.maximum(gcount, 1), np.nan).reshape(rows, cols)
    cat = (lambda parts: np.concatenate(parts) if parts else np.zeros(0, np.float32))
    return box, k, cat(bx), cat(by), cat(bz), ground


class Lidar:
    """The building returns and the ground, with the ways in and out of their world-unit frame."""

    def __init__(self, survey, box, k, x, y, z, ground, unclassified=False):
        self.survey, self.box, self.k = survey, box, k
        self.unclassified = unclassified   # (the returns are unclassified ones: only footprints are measured, as roofs)
        order = np.argsort(y, kind="stable")   # (sorted north-south, so a building's returns are found by bisection)
        self.x, self.y, self.z = x[order], y[order], z[order]
        self.ground = ground

    def to_local(self, ring):
        lat, lon = np.array([p[0] for p in ring]), np.array([p[1] for p in ring])
        px, py = self.survey.crs.forward(lon, lat)
        return np.column_stack([(np.asarray(px) - self.box[0]) * self.k, (np.asarray(py) - self.box[1]) * self.k])

    def to_latlon(self, pts):
        lon, lat = self.survey.crs.inverse(self.box[0] + pts[:, 0] / self.k, self.box[1] + pts[:, 1] / self.k)
        return np.column_stack([np.atleast_1d(lat), np.atleast_1d(lon)])

    def points_in(self, x0, y0, x1, y1):
        i0, i1 = np.searchsorted(self.y, y0), np.searchsorted(self.y, y1)
        x, y, z = self.x[i0:i1], self.y[i0:i1], self.z[i0:i1]
        ok = (x >= x0) & (x <= x1)
        return x[ok], y[ok], z[ok]

    def ground_round(self, ring):
        """The median ground height in a ring round the footprint (RING world units outside it); None if unmeasured."""
        x0, y0 = ring.min(axis=0) - RING[1]
        x1, y1 = ring.max(axis=0) + RING[1]
        rows, cols = self.ground.shape
        c0, c1 = max(int(x0 / GROUND_CELL), 0), min(int(x1 / GROUND_CELL) + 1, cols)
        r0, r1 = max(int(y0 / GROUND_CELL), 0), min(int(y1 / GROUND_CELL) + 1, rows)
        if c0 >= c1 or r0 >= r1:
            return None
        g = self.ground[r0:r1, c0:c1]
        yy, xx = np.mgrid[r0:r1, c0:c1]
        cx, cy = (xx.ravel() + 0.5) * GROUND_CELL, (yy.ravel() + 0.5) * GROUND_CELL
        d = edge_distance(cx, cy, ring)
        ok = ~inside(cx, cy, ring) & (d >= RING[0]) & (d <= RING[1]) & ~np.isnan(g.ravel())
        return float(np.median(g.ravel()[ok])) if ok.sum() >= 3 else None

    def heights(self, ring, cells=None):
        """
        (eave, top, returns, cover) of the building on this footprint (local world units), or None where the lidar
        doesn't measure it (too few building returns in it, or no ground round it).
        """
        x0, y0 = ring.min(axis=0)
        x1, y1 = ring.max(axis=0)
        x, y, z = self.points_in(x0, y0, x1, y1)
        if x.size < MIN_POINTS:
            return None
        ok = inside(x, y, ring) & (edge_distance(x, y, ring) >= INSET)
        x, y, z = x[ok], y[ok], z[ok]
        if x.size < MIN_POINTS:
            return None
        if self.unclassified:
            return self.roof_heights(ring, x, y, z)
        area = ring_area(ring)
        inner = max(area - INSET * perimeter(ring), 0.25 * area)
        hit = np.unique(np.floor(x / CELL).astype(np.int64) * 1000003 + np.floor(y / CELL).astype(np.int64)).size
        cover = hit * CELL * CELL / inner
        if cover < MIN_COVER:
            return None
        g = self.ground_round(ring)
        if g is None:
            return None
        h = z - g
        eave, top = float(np.percentile(h, EAVE_PCT)), float(np.percentile(h, TOP_PCT))
        return eave, top, int(x.size), min(cover, 1.0)


    def roof_heights(self, ring, x, y, z):
        """As `heights`, from unclassified single returns inside the footprint: None unless they're a roof's (see ROOF_COVER)."""
        g = self.ground_round(ring)
        if g is None:
            return None
        ok = z - g >= ROOF_LEAST
        x, y, h = x[ok].astype(np.float64), y[ok].astype(np.float64), (z[ok] - g).astype(np.float64)
        if h.size < MIN_POINTS:
            return None
        area = ring_area(ring)
        inner = max(area - INSET * perimeter(ring), 0.25 * area)
        x0, y0 = math.floor(x.min()) - 1, math.floor(y.min()) - 1
        x, y = (x - x0) / CELL, (y - y0) / CELL
        cols, rows = int(x.max()) + 2, int(y.max()) + 2
        cell = y.astype(np.int64) * cols + x.astype(np.int64)

        def total(v):   # summed over each cell and the eight round it
            t = np.pad(np.bincount(cell, weights=v, minlength=rows * cols).reshape(rows, cols), 1)
            t = t[:-2] + t[1:-1] + t[2:]
            return (t[:, :-2] + t[:, 1:-1] + t[:, 2:]).ravel()

        mine = np.bincount(cell, minlength=rows * cols) > 0
        cover = mine.sum() * CELL * CELL / inner
        if cover < ROOF_COVER:
            return None
        # The plane through the returns of each cell and those round it, h = a x + b y + c about the cell's middle.
        n, sx, sy, sh = total(np.ones(h.size)), total(x), total(y), total(h)
        sxx, syy, sxy, sxh, syh, shh = total(x * x), total(y * y), total(x * y), total(x * h), total(y * h), total(h * h)
        use = mine & (n >= 6)
        n, sx, sy, sh, sxx, syy, sxy, sxh, syh, shh = (v[use] for v in (n, sx, sy, sh, sxx, syy, sxy, sxh, syh, shh))
        cxx, cyy, cxy = sxx - sx * sx / n, syy - sy * sy / n, sxy - sx * sy / n
        cxh, cyh, chh = sxh - sx * sh / n, syh - sy * sh / n, shh - sh * sh / n
        det = cxx * cyy - cxy * cxy
        good = det > 1e-3
        if good.sum() < 5:
            return None
        n, sx, sy, sh, cxx, cyy, cxy, cxh, cyh, chh, det = (v[good] for v in (n, sx, sy, sh, cxx, cyy, cxy, cxh, cyh, chh, det))
        a, b = (cxh * cyy - cyh * cxy) / det, (cyh * cxx - cxh * cxy) / det
        off = np.sqrt(np.maximum(chh - a * cxh - b * cyh, 0) / n)
        if (off < ROOF_PLANE[0]).mean() < ROOF_PLANAR:
            return None
        flat = (off < ROOF_PLANE[1]) & (np.hypot(a, b) < ROOF_STEEPEST)
        if flat.sum() < 5:
            return None
        at = np.nonzero(use)[0][good]
        level = sh / n + a * (at % cols + 0.5 - sx / n) + b * (at // cols + 0.5 - sy / n)   # the plane at the cell's middle
        rise = 0.5 * CELL * np.hypot(a, b)                                                  # and up to its upper side
        top = float(np.percentile((level + rise)[flat], TOP_PCT))
        return min(float(np.percentile(h, EAVE_PCT)), top), top, int(h.size), min(cover, 1.0)


def perimeter(ring):
    return float(np.sum(np.hypot(*(np.roll(ring, -1, axis=0) - ring).T)))


def around(z, steps, largest):
    """The highest (or lowest) value within `steps` cells of each cell, NaN left out (NaN where there's none)."""
    out = np.where(np.isnan(z), -np.inf if largest else np.inf, z)
    pick = np.maximum if largest else np.minimum
    for axis in (0, 1):
        line = out.copy()
        for k in range(1, steps + 1):
            line = pick(line, pick(np.roll(out, k, axis=axis), np.roll(out, -k, axis=axis)))   # (the caller pads)
        out = line
    return np.where(np.isfinite(out), out, np.nan)


def split_piece(piece, roof):
    """
    The buildings in a piece of cells (a bool grid, with the roof's height in each cell, NaN where it has no return):
    the piece itself, or the parts it falls into along the valleys between roofs, the gaps and the necks (see
    SPLIT_AREA). Each part is a bool grid the size of the piece.
    """
    if piece.sum() * CELL * CELL < SPLIT_AREA:
        return [piece]
    pad = SPLIT_REACH + 1
    p = np.pad(piece, pad)
    z = np.pad(np.where(piece, roof, np.nan), pad, constant_values=np.nan)
    gap = np.isnan(z) & p
    # (A lone cell without a return is a sparse spot in a roof; two or more in a row are a gap between two.)
    beside = sum(np.roll(gap, (dy, dx), axis=(0, 1)).astype(int) for dy in (-1, 0, 1) for dx in (-1, 0, 1) if dy or dx)
    gap &= beside >= 2
    lowest, highest = around(z, SPLIT_REACH, False), around(z, SPLIT_REACH, True)
    rise = highest - lowest
    with np.errstate(invalid="ignore"):
        valley = (rise >= SPLIT_RISE) & (z < lowest + np.minimum(SPLIT_LOW * rise, SPLIT_LOW_MOST))
    core = shrink(shrink(p, 1) & ~valley & ~gap, 1)
    labels, count = label(core)
    if count < 2:
        return [piece]
    sizes = np.bincount(labels.ravel(), minlength=count + 1)
    seeds = [k for k in range(1, count + 1) if sizes[k] * CELL * CELL >= SPLIT_SEED]
    while len(seeds) >= 2:
        # Each cell of the piece to the part nearest it through the piece (grown from the parts a cell at a time).
        owner = np.where(np.isin(labels, seeds), labels, 0)
        while True:
            grown = owner.copy()
            for axis, shift in ((0, 1), (0, -1), (1, 1), (1, -1)):
                moved = np.roll(owner, shift, axis=axis)
                take = p & (grown == 0) & (moved > 0)
                grown[take] = moved[take]
            if np.array_equal(grown, owner):
                break
            owner = grown
        areas = np.bincount(owner.ravel(), minlength=count + 1)
        least = min(seeds, key=lambda k: areas[k])
        if areas[least] * CELL * CELL >= SPLIT_PART:
            owner = owner[pad:-pad, pad:-pad]
            return [owner == k for k in seeds]
        seeds.remove(least)   # (too small for a building: a porch, a dormer; its cells go to what's beside it)
    return [piece]


def piece_outline(piece):
    """
    The outline of a piece of cells (row = y), in cell units: its smallest rectangle (any way round) where it fills
    that well, else that rectangle with up to two empty corners notched out (an L, a T). None for one too small.
    """
    if piece.sum() * CELL * CELL < MIN_AREA:
        return None
    ys, xs = np.nonzero(piece)
    corners = np.concatenate([np.column_stack([xs + dx, ys + dy]) for dx in (0, 1) for dy in (0, 1)]).astype(float)
    rect, rect_area, frame = min_rectangle(convex_hull(corners))
    area = float(piece.sum()) * CELL * CELL
    if area / max(rect_area, 1e-9) < FILL:
        notched = notched_rectangle(piece, frame)
        if notched is not None:
            return notched
    return rect


def lidar_only(lidar, footprints, near):
    """
    The buildings the lidar finds that no footprint covers: [(outline in local world units, eave, top)]. `near` is
    the local box (x0, y0, x1, y1) buildings are kept in.
    """
    if lidar.x.size == 0:
        return []
    x0, y0 = max(near[0], 0.0), max(near[1], 0.0)
    cols = int(math.ceil((min(near[2], lidar.x.max() + 1) - x0) / CELL))
    rows = int(math.ceil((min(near[3], lidar.y.max() + 1) - y0) / CELL))
    if cols <= 0 or rows <= 0:
        return []
    c = np.floor((lidar.x - x0) / CELL).astype(np.int64)
    r = np.floor((lidar.y - y0) / CELL).astype(np.int64)
    ok = (c >= 0) & (c < cols) & (r >= 0) & (r < rows)
    occupied = np.zeros((rows, cols), bool)
    occupied[r[ok], c[ok]] = True
    # The roof's height in each cell (its highest return), for telling one building from the next.
    roof = np.full((rows, cols), np.nan, np.float32)
    order = np.argsort(lidar.z[ok], kind="stable")
    roof[r[ok][order], c[ok][order]] = lidar.z[ok][order]   # (the last, highest, return in a cell is kept)
    # Close gaps of a cell (sparse returns, a skylight), then drop what's only a cell or two wide (a wall's top, a line).
    solid = shrink(grow(occupied, 1), 1) | occupied
    solid = grow(shrink(solid, 1), 1) & solid
    mapped = np.zeros((rows, cols), bool)
    for ring in footprints:
        bx0, by0 = ring.min(axis=0) - 1.5
        bx1, by1 = ring.max(axis=0) + 1.5
        c0, c1 = max(int((bx0 - x0) / CELL), 0), min(int((bx1 - x0) / CELL) + 1, cols)
        r0, r1 = max(int((by0 - y0) / CELL), 0), min(int((by1 - y0) / CELL) + 1, rows)
        if c0 >= c1 or r0 >= r1:
            continue
        yy, xx = np.mgrid[r0:r1, c0:c1]
        cx, cy = x0 + (xx.ravel() + 0.5) * CELL, y0 + (yy.ravel() + 0.5) * CELL
        hit = inside(cx, cy, ring) | (edge_distance(cx, cy, ring) <= 1.5)
        mapped[r0:r1, c0:c1] |= hit.reshape(yy.shape)
    labels, count = label(solid)
    if count == 0:
        return []
    sizes = np.bincount(labels.ravel(), minlength=count + 1)
    on_mapped = np.bincount(labels.ravel(), weights=mapped.ravel(), minlength=count + 1)
    found = []
    objects = None
    try:
        from scipy import ndimage
        objects = ndimage.find_objects(labels)
    except ImportError:
        pass
    for i in range(1, count + 1):
        if sizes[i] * CELL * CELL < MIN_AREA or on_mapped[i] > 0.1 * sizes[i]:
            continue
        if objects is not None:
            sl = objects[i - 1]
        else:
            ys, xs = np.nonzero(labels == i)
            sl = (slice(ys.min(), ys.max() + 1), slice(xs.min(), xs.max() + 1))
        whole = labels[sl] == i
        oy, ox = sl[0].start, sl[1].start
        for piece in split_piece(whole, roof[sl]):
            outline = piece_outline(piece)
            if outline is None:
                continue
            outline = np.column_stack([x0 + (ox + outline[:, 0]) * CELL, y0 + (oy + outline[:, 1]) * CELL])
            measured = lidar.heights(outline)
            if measured is None:
                continue
            eave, top = measured[0], measured[1]
            if not MIN_TOP <= top <= MAX_TOP:
                continue
            found.append((outline, eave, top))
    return found


# ---- the run ---------------------------------------------------------------------------------

def find_survey(course, bbox, args):
    """The survey to read: --project's, the trees', else the one fetch-canopy.py would pick; None if there's none."""
    wanted = args.project or survey_of_trees(os.path.join(course, "trees.csv.gz"))
    try:
        if wanted:
            return canopy.pick_survey(bbox, wanted, args.index_cache, 6)
        return canopy.pick_survey(bbox, "", args.index_cache, 6, noaa=True)
    except SystemExit as ex:
        log(f"No lidar: {ex.code}")
    except Exception as ex:
        log(f"No lidar: couldn't read the survey ({ex})")
    return None


def fmt_ring(latlon):
    return " ".join(f"{lat:.6f},{lon:.6f}" for lat, lon in latlon)


def run(course, args):
    """Writes the course's buildings.json; returns a dict of what was found (for update-buildings.ps1's summary)."""
    dem = os.path.join(course, "ground.dem")
    _, w, s, e, n, _ = canopy.read_dem(dem)
    bbox = (w, s, e, n)
    mapped, extent = read_map(os.path.join(course, "map.osm"))
    fetched = []
    if not args.no_overpass:
        try:
            fetched = overpass_buildings(bbox, args.index_cache)
        except Exception as ex:
            log(f"Couldn't ask OpenStreetMap for the buildings round the course ({ex}); only map.osm's")
    footprints = merge_footprints(mapped, fetched)
    log(f"OpenStreetMap: {len(footprints)} buildings over the box ({len(mapped)} in map.osm)")

    # Near the course: its holes and outline (the game keeps buildings within 150 world units of them).
    if extent is None:
        extent = bbox
    lat0 = (s + n) / 2
    dlat, dlon = NEAR / 111320.0, NEAR / (111320.0 * math.cos(math.radians(lat0)))
    near_ll = (extent[0] - dlon, extent[1] - dlat, extent[2] + dlon, extent[3] + dlat)

    def near_ring(ring):
        lats, lons = [p[0] for p in ring], [p[1] for p in ring]
        return max(lons) >= near_ll[0] and min(lons) <= near_ll[2] and max(lats) >= near_ll[1] and min(lats) <= near_ll[3]

    survey = None if args.no_lidar else find_survey(course, bbox, args)
    lidar = None
    unclassified = args.unclassified
    survey_name = survey.name if survey is not None else ""
    if survey is not None:
        log(f"Survey: {survey.describe()}")
        # (Most surveys have no buildings classified: their top levels say so.)
        if survey_has_buildings(survey, os.path.join(args.cache, survey.name), args.index_cache) is False:
            log("  the survey has no buildings classified: the mapped ones are measured from its unclassified returns")
            unclassified = True
    if survey is not None:
        # (Only the part of the box near the course is read, with room for a building that reaches out of it.)
        pad_lat, pad_lon = 40 / 111320.0, 40 / (111320.0 * math.cos(math.radians(lat0)))
        read_box = (max(w, near_ll[0] - pad_lon), max(s, near_ll[1] - pad_lat), min(e, near_ll[2] + pad_lon), min(n, near_ll[3] + pad_lat))
        box, k, x, y, z, ground = read_lidar(survey, read_box, args, unclassified)
        if not unclassified and x.size < MIN_CLASSIFIED:
            log(f"  {x.size:,} building returns (class 6): the mapped ones are measured from the unclassified returns")
            unclassified = True
            box, k, x, y, z, ground = read_lidar(survey, read_box, args, unclassified)
        log(f"  {x.size:,} {'unclassified single' if unclassified else 'building'} returns{'' if unclassified else ' (class 6)'}, ground in {100 * np.mean(~np.isnan(ground)):.0f}% of cells")
        if x.size >= MIN_CLASSIFIED:
            lidar = Lidar(survey, box, k, x, y, z, ground, unclassified)

    out, stats = [], {"osm": 0, "osm_lidar": 0, "osm_tags": 0, "lidar": 0, "class6": lidar is not None and not unclassified, "survey": survey_name}
    local_rings = []
    evidence = []
    for ring, tags in footprints:
        latlon = ring[:-1]
        local = lidar.to_local(latlon) if lidar else None
        if local is not None:
            local_rings.append(local)
        if not near_ring(ring):
            continue
        # (As the game: sheds too small to make out are left out.)
        lats, lons = [p[0] for p in latlon], [p[1] for p in latlon]
        box_area = (max(lats) - min(lats)) * 111320 * (max(lons) - min(lons)) * 111320 * math.cos(math.radians(lat0))
        if box_area < 20:
            continue
        entry = {"from": "osm", "outline": fmt_ring(latlon)}
        measured = lidar.heights(local) if lidar else None
        if measured is not None and MIN_TOP <= measured[1] <= MAX_TOP:
            entry.update(eave=round(max(measured[0], 0.0), 1), top=round(measured[1], 1), heights="lidar")
            stats["osm_lidar"] += 1
            evidence.append((tags.get("building"), ring_area(local), measured))
        else:
            eave, top = tag_heights(tags)
            if eave is not None or top is not None:
                if eave is not None:
                    entry["eave"] = round(eave, 1)
                if top is not None:
                    entry["top"] = round(top, 1)
                entry["heights"] = "tags"
                stats["osm_tags"] += 1
        out.append(entry)
        stats["osm"] += 1

    if lidar is not None and not unclassified:
        nx, ny = lidar.to_local([(near_ll[1], near_ll[0]), (near_ll[3], near_ll[2])]).T
        for outline, eave, top in lidar_only(lidar, local_rings, (min(nx), min(ny), max(nx), max(ny))):
            out.append({"from": "lidar", "outline": fmt_ring(lidar.to_latlon(outline)), "eave": round(max(eave, 0.0), 1), "top": round(top, 1), "heights": "lidar"})
            stats["lidar"] += 1
    if args.evidence and evidence:
        for kind, area, (eave, top, count, cover) in evidence:
            log(f"  evidence: {kind or '?':12} {area:7.0f} m2  eave {eave:5.1f}  top {top:5.1f}  {count:6} returns  cover {cover:.2f}")

    source = survey.describe() if lidar is not None else ""
    doc = {"format": FORMAT, "lidar": source, "credit": survey.credit if lidar is not None and survey.credit else ""}
    path = args.out or os.path.join(course, "buildings.json")
    if not out:
        log("No buildings near the course")
        if os.path.exists(path) and not args.out:
            os.remove(path)
        return stats
    head = json.dumps(doc, ensure_ascii=False)[:-1]
    with open(path + ".part", "w", encoding="utf-8", newline="\n") as f:
        f.write(head + ', "buildings": [\n' + ",\n".join(json.dumps(b, ensure_ascii=False) for b in out) + "\n]}\n")
    os.replace(path + ".part", path)
    log(f"{stats['osm']} OpenStreetMap buildings ({stats['osm_lidar']} measured by the lidar, {stats['osm_tags']} from their tags), "
        f"{stats['lidar']} found by the lidar alone -> {os.path.abspath(path)}")
    return stats


def main():
    p = argparse.ArgumentParser(description="The buildings round a course, with their heights from lidar (class 6) and footprints from OpenStreetMap.")
    p.add_argument("--course", required=True, help="the course's folder (its ground.dem gives the box, map.osm the course)")
    p.add_argument("--out", default="", help="where to write (default: buildings.json in the course's folder)")
    p.add_argument("--project", default="", help="the survey (default: the one its trees came from)")
    p.add_argument("--density", type=float, default=2.0, help="lidar points per square world unit to read")
    p.add_argument("--cache", default=canopy.DEFAULT_CACHE)
    p.add_argument("--index-cache", default=canopy.INDEX_CACHE)
    p.add_argument("--no-overpass", action="store_true", help="only the buildings in map.osm")
    p.add_argument("--no-lidar", action="store_true", help="footprints and their tags only")
    p.add_argument("--unclassified", action="store_true", help="measure as if the survey had no buildings classified (to check that way of measuring)")
    p.add_argument("--evidence", action="store_true", help="print each measured OpenStreetMap building's heights")
    p.add_argument("--stats", default="", help="also write what was found here (JSON)")
    args = p.parse_args()
    stats = run(args.course, args)
    if args.stats:
        with open(args.stats, "w", encoding="utf-8") as f:
            json.dump(stats, f)


if __name__ == "__main__":
    main()
