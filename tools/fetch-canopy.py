"""
Finds the trees on a golf course from lidar (USGS 3DEP, or NOAA's coastal lidar where 3DEP has none or only a much
older survey): single trees, small groups and dense woods, each tree with its position, height and crown size. Run it
through tools/fetch-canopy.ps1 (which checks the Python packages), or directly:

    python tools/fetch-canopy.py --bbox=-87.335,34.415,-87.298,34.442 --out=src/GrimesGolf.Godot/courses/deer-run/trees.csv.gz

How it works
------------
1. Asks The National Map which lidar surveys cover the box and takes the newest one that is published as an Entwine
   point tile (EPT) set in the public AWS bucket ``usgs-lidar-public`` (``--project`` picks one by name). The bucket
   names many sets differently from The National Map (``USGS_LPC_SC_Charleston_2016_LAS_2019`` for its
   ``SC_Charleston_2016``), so its list of names is read too (cached for a week) to find them. Where 3DEP has no set
   over the box, or NOAA has one at least ``--newer-by`` years newer, the survey is NOAA's: the Digital Coast lidar
   NOAA publishes as EPT in the public bucket ``noaa-nos-coastal-lidar-pds`` (topographic and topobathy surveys of the
   coasts, Hawaii and the islands included), found from NOAA's catalog of them (one 190 MB file, read once a month
   into an index of their outlines). Its sets are in UTM, not Web Mercator, which is worked out here (no extra packages).
2. Reads the EPT octree's index (point counts per node, no point data) and downloads only the nodes over the box, down
   to the depth that gives about ``--density`` points per square world unit. Downloads are cached, so runs with other
   settings are quick.
3. Grids the points at ``--cell-size`` cells: the highest return per cell (the top of whatever is there) and the mean
   height of the ground returns. Canopy height = top - ground. Buildings, bridges, wires, towers and noise are left out.
4. Tree tops are local maxima of the (lightly smoothed) canopy height, in a window that grows with the tree's height
   (tall trees have wide crowns), ignoring anything under ``--min-height``. Each canopy cell is then given to the
   nearest top it could belong to, which gives every tree its crown area and so a crown radius.
5. Trees whose crowns touch are grouped: 1 tree is ``single``, 2-5 a ``group``, 6 or more ``dense`` (woods).

Output: a gzipped CSV, one row per tree: ``lat,lon,height_m,crown_m,cluster,kind`` (``crown_m`` is the crown radius,
``cluster`` numbers the trees that touch), after a few ``#`` comment lines saying where the data came from (and, for
NOAA's lidar, the courtesy credit). ``--preview`` also writes a PNG of the canopy with the trees marked (green: single,
yellow: group, red: dense).

The ground
----------
``--ground-out`` also keeps the survey's ground (the mean of the ground returns per cell, as the canopy uses) when the
3DEP elevation service has only coarse data over the box (cells over ``--coarse-dem`` world units at most of a grid of
points, asked of the service's getSamples), on the grid ``fetch-elevation.ps1`` writes, as a compressed NumPy file:
heights, with NaN where no ground return is within a few cells (water, mostly). ``--merge-ground=<that file>
--dem=<ground.dem>`` then puts it into the course's ground.dem: the lidar where it has ground, the service's heights
elsewhere, eased into each other over ``BLEND`` cells. ``--check-dem`` only says how fine the service's data is.

3DEP lidar is public domain (U.S. Geological Survey); NOAA's is public domain too (U.S. government), credited to NOAA's
Office for Coastal Management as a courtesy. Needs: numpy, laspy with LAZ support (``laspy[lazrs]``), and Pillow for
``--preview``.
"""
import argparse
import concurrent.futures
import gzip
import io
import json
import math
import os
import re
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

if sys.flags.isolated:
    # Run with -I (as fetch-canopy.ps1 does, since it reads downloaded files), Python leaves out the user's own
    # packages, which is where fetch-canopy.ps1 -Install puts numpy and laspy: put them back, and nothing else.
    import site
    site.addsitedir(site.getusersitepackages())

import numpy as np

R = 6378137.0   # Web Mercator sphere (EPSG:3857), the USGS EPT data's frame
TNM = "https://tnmaccess.nationalmap.gov/api/v1/products"
EPT = "https://s3-us-west-2.amazonaws.com/usgs-lidar-public"
NOAA = "https://noaa-nos-coastal-lidar-pds.s3.amazonaws.com"
NOAA_CATALOG = NOAA + "/entwine/stac/noaa_item_collection.json"
DEM_SERVICE = "https://elevation.nationalmap.gov/arcgis/rest/services/3DEPElevation/ImageServer"
USER_AGENT = "GrimesGolf-course-tools"
NOAA_CREDIT = "Lidar: NOAA Office for Coastal Management, Digital Coast"
# LAS classes left out of the canopy surface: buildings, noise, wires and towers, bridges, high noise, and the
# topobathy classes (water column, sea floor, water surface and the like, 40-45).
NOT_CANOPY = (6, 7, 13, 14, 15, 16, 17, 18, 40, 41, 42, 43, 44, 45)
DEFAULT_CACHE = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~")), "SquareRange", "ept-cache")
# Where the lists of surveys are kept: beside the lidar caches, not in one (make-course.ps1 deletes those).
INDEX_CACHE = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~")), "SquareRange", "lidar-index")


def log(message):
    print(message, flush=True)


def get(url, tries=5, data=None, timeout=120, byte_range=None):
    """The bytes at url (bytes first..last of it, for byte_range), retrying with a growing wait on network errors and 5xx/429."""
    headers = {"User-Agent": USER_AGENT}
    if byte_range:
        headers["Range"] = f"bytes={byte_range[0]}-{byte_range[1]}"
    for attempt in range(tries):
        try:
            request = urllib.request.Request(url, data=data, headers=headers)
            with urllib.request.urlopen(request, timeout=timeout) as response:
                return response.read()
        except urllib.error.HTTPError as e:
            if e.code < 500 and e.code != 429:
                raise
            error = e
        except (urllib.error.URLError, TimeoutError, ConnectionError) as e:
            error = e
        time.sleep(2 ** attempt)
    raise RuntimeError(f"Couldn't download {url}: {error}")


def cached(path, max_age_days, fetch):
    """The bytes in path if it's younger than max_age_days, else fetch()'s, saved there (an old copy if fetch fails)."""
    if os.path.exists(path) and time.time() - os.path.getmtime(path) < max_age_days * 86400:
        with open(path, "rb") as f:
            return f.read()
    try:
        data = fetch()
    except Exception:
        if os.path.exists(path):
            with open(path, "rb") as f:
                return f.read()
        raise
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path + ".part", "wb") as f:
        f.write(data)
    os.replace(path + ".part", path)
    return data


def to_mercator(lon, lat):
    return R * math.radians(lon), R * math.log(math.tan(math.pi / 4 + math.radians(lat) / 2))


def from_mercator(x, y):
    return np.degrees(x / R), np.degrees(2 * np.arctan(np.exp(y / R)) - math.pi / 2)


# ---- map projections -------------------------------------------------------------------------

class WebMercator:
    """EPSG:3857, the USGS sets' frame (and a few of NOAA's). Its distances are stretched by 1 / cos(lat)."""

    def forward(self, lon, lat):
        if np.ndim(lon) == 0:
            return to_mercator(lon, lat)
        lon, lat = np.radians(np.asarray(lon, float)), np.radians(np.asarray(lat, float))
        return R * lon, R * np.log(np.tan(math.pi / 4 + lat / 2))

    def inverse(self, x, y):
        return from_mercator(np.asarray(x, float), np.asarray(y, float))

    def scale(self, lat0):
        """World units per projected unit near lat0."""
        return math.cos(math.radians(lat0))


class TransverseMercator:
    """
    Transverse Mercator on the GRS 1980 ellipsoid (NAD83, as NOAA's UTM sets are), by Krüger's series to the third
    order (Karney 2011), which is good to well under a millimeter across a UTM zone.
    """

    def __init__(self, lon0, k0=0.9996, false_easting=500000.0, false_northing=0.0, lat0=0.0, a=6378137.0, f=1 / 298.257222101):
        self.lon0, self.k0, self.fe = lon0, k0, false_easting
        n = f / (2 - f)
        self.e = math.sqrt(f * (2 - f))
        self.A = a / (1 + n) * (1 + n * n / 4 + n ** 4 / 64)
        self.alpha = (n / 2 - 2 * n * n / 3 + 5 * n ** 3 / 16, 13 * n * n / 48 - 3 * n ** 3 / 5, 61 * n ** 3 / 240)
        self.beta = (n / 2 - 2 * n * n / 3 + 37 * n ** 3 / 96, n * n / 48 + n ** 3 / 15, 17 * n ** 3 / 480)
        self.delta = (2 * n - 2 * n * n / 3 - 2 * n ** 3, 7 * n * n / 3 - 8 * n ** 3 / 5, 56 * n ** 3 / 15)
        self.fn = 0.0
        self.fn = false_northing - self.forward(lon0, lat0)[1]   # (northing counted from lat0, not the equator)

    def forward(self, lon, lat):
        phi, lam = np.radians(np.asarray(lat, float)), np.radians(np.asarray(lon, float) - self.lon0)
        e = self.e
        t = np.sinh(np.arctanh(np.sin(phi)) - e * np.arctanh(e * np.sin(phi)))
        xi, eta = np.arctan2(t, np.cos(lam)), np.arctanh(np.sin(lam) / np.sqrt(1 + t * t))
        x, y = eta.copy(), xi.copy()
        for j, a in enumerate(self.alpha, 1):
            x = x + a * np.cos(2 * j * xi) * np.sinh(2 * j * eta)
            y = y + a * np.sin(2 * j * xi) * np.cosh(2 * j * eta)
        x, y = self.fe + self.k0 * self.A * x, self.fn + self.k0 * self.A * y
        return (float(x), float(y)) if np.ndim(x) == 0 else (x, y)

    def inverse(self, x, y):
        xi = (np.asarray(y, float) - self.fn) / (self.k0 * self.A)
        eta = (np.asarray(x, float) - self.fe) / (self.k0 * self.A)
        xi1, eta1 = xi.copy(), eta.copy()
        for j, b in enumerate(self.beta, 1):
            xi1 = xi1 - b * np.sin(2 * j * xi) * np.cosh(2 * j * eta)
            eta1 = eta1 - b * np.cos(2 * j * xi) * np.sinh(2 * j * eta)
        chi = np.arcsin(np.sin(xi1) / np.cosh(eta1))
        phi = chi.copy()
        for j, d in enumerate(self.delta, 1):
            phi = phi + d * np.sin(2 * j * chi)
        lam = np.arctan2(np.sinh(eta1), np.cos(xi1))
        return np.degrees(lam) + self.lon0, np.degrees(phi)

    def scale(self, lat0):
        return 1.0   # (within 0.04% of true across a UTM zone)


def crs_from_projjson(pj):
    """The projection a NOAA set's catalog entry gives (its PROJJSON), or None if it isn't one handled here."""
    if not pj:
        return None
    horizontal = pj.get("components", [pj])[0]
    method = ((horizontal.get("conversion") or {}).get("method") or {}).get("name", "")
    units = {(axis.get("unit") if isinstance(axis.get("unit"), str) else (axis.get("unit") or {}).get("name"))
             for axis in (horizontal.get("coordinate_system") or {}).get("axis", [])}
    if units - {"metre", None}:
        return None   # feet: none of NOAA's EPT sets so far
    if "Pseudo Mercator" in method:
        return WebMercator()
    if method != "Transverse Mercator":
        return None
    p = {q["name"]: q["value"] for q in horizontal["conversion"].get("parameters", [])}
    return TransverseMercator(p.get("Longitude of natural origin", 0.0), p.get("Scale factor at natural origin", 1.0),
                              p.get("False easting", 0.0), p.get("False northing", 0.0), p.get("Latitude of natural origin", 0.0))


# ---- which survey ----------------------------------------------------------------------------

class Survey:
    """A lidar set published as EPT: where it is, its frame, and what to say about it."""

    def __init__(self, name, root, crs, source, year, title="", credit=""):
        self.name, self.root, self.crs, self.source, self.year = name, root, crs, source, year
        self.title, self.credit = title, credit
        self.meta = None

    def describe(self):
        if self.source == "noaa":
            return f"NOAA Digital Coast lidar {self.name} ({self.year}): {self.title}"
        return f"USGS 3DEP lidar {self.name}"



def survey_year(name):
    """The year a survey was flown, from names like AL_17Co_1_2020 or AL_11County_2_B23 (0 if there's none)."""
    years = [int(y) for y in re.findall(r"(?<!\d)(19\d\d|20\d\d)(?!\d)", name)]
    if years:
        return max(years)
    b = re.search(r"_B(\d\d)(?!\d)", name)
    return 2000 + int(b.group(1)) if b else 0


def surveys_covering(bbox):
    """Work unit names of the 3DEP lidar surveys over bbox, newest first (from The National Map's download links)."""
    query = urllib.parse.urlencode({
        "datasets": "Lidar Point Cloud (LPC)", "bbox": ",".join(str(v) for v in bbox), "max": 500, "outputFormat": "JSON",
    })
    # (The National Map now and then answers with an error instead of a list: it's asked again a few times.)
    for attempt in range(4):
        answer = json.loads(get(f"{TNM}?{query}"))
        if "items" in answer:
            break
        time.sleep(5 * (attempt + 1))
    else:
        raise RuntimeError(f"The National Map didn't list the surveys: {str(answer)[:200]}")
    items = answer["items"]
    names = set()
    for item in items:
        # .../LPC/Projects/<project>/<work unit>/LAZ/<tile>.laz: the EPT set is named after the work unit.
        m = re.search(r"/Projects/[^/]+/([^/]+)/LAZ/", item.get("downloadURL", ""))
        if m:
            names.add(m.group(1))
    return sorted(names, key=lambda n: (survey_year(n), n), reverse=True)


def usgs_ept_names(index_cache):
    """The names of every EPT set in the USGS bucket (its top-level folders), cached for a week."""
    def fetch():
        names, token = [], None
        while True:
            url = f"{EPT}?list-type=2&delimiter=/" + (f"&continuation-token={urllib.parse.quote(token)}" if token else "")
            page = get(url).decode("utf-8")
            names += re.findall(r"<CommonPrefixes><Prefix>([^<]*)/</Prefix>", page)
            m = re.search(r"<NextContinuationToken>([^<]*)", page)
            if not m:
                return "\n".join(names).encode("utf-8")
            token = m.group(1)
    return cached(os.path.join(index_cache, "usgs-ept-names.txt"), 7, fetch).decode("utf-8").split()


def ept_name_for(work_unit, names):
    """
    The EPT set a work unit is published as: its own name, or (for many from before 2020) the name with a prefix
    and the year it was delivered, as USGS_LPC_SC_Charleston_2016_LAS_2019 or USGS_Lidar_Point_Cloud_NJ_SdL5_2014_LAS_2015.
    """
    if work_unit in names:
        return work_unit
    pattern = re.compile(r"(USGS_LPC_|USGS_Lidar_Point_Cloud_)?" + re.escape(work_unit) + r"(_LAS_\d{4})?", re.IGNORECASE)
    matches = sorted(n for n in names if pattern.fullmatch(n))
    return matches[-1] if matches else None


def usgs_surveys(bbox, index_cache):
    """
    The 3DEP surveys over bbox that are in the EPT bucket, newest first, and the ones that aren't. Where none of those
    found has points over most of the box, the bucket's own sets whose bounds take in the box are added (see
    `usgs_by_bounds`).
    """
    names = set(usgs_ept_names(index_cache))
    found, missing = [], []
    for unit in surveys_covering(bbox):
        name = ept_name_for(unit, names)
        if name:
            found.append(Survey(name, f"{EPT}/{name}", WebMercator(), "usgs", survey_year(unit)))
        else:
            missing.append(unit)
    if not any(box_density(s, bbox) >= MIN_DENSITY for s in found):
        extra = [s for s in usgs_by_bounds(bbox, index_cache, names) if s.name not in {f.name for f in found}]
        for s in extra:
            log(f"  3DEP {s.name}: found by its bounds in the bucket")
        found = extra + found
    return found, missing


MIN_DENSITY = 1.0   # points per square world unit over the box (all depths) for a set to count as covering it


def box_density(survey, bbox):
    """Points per square world unit a set has over bbox, from its octree's index (no point data); 0 if it can't be read."""
    try:
        if survey.meta is None:
            survey.meta = json.loads(get(f"{survey.root}/ept.json"))
        w, s, e, n = bbox
        x0, y0 = survey.crs.forward(w, s)
        x1, y1 = survey.crs.forward(e, n)
        k = survey.crs.scale((s + n) / 2)
        area = abs((x1 - x0) * (y1 - y0)) * k * k
        nodes = overlapping_nodes(survey, (min(x0, x1), min(y0, y1), max(x0, x1), max(y0, y1)))
        return sum(c * share for _, _, c, share in nodes) / max(area, 1.0)
    except Exception:
        return 0.0


def usgs_bounds_index(index_cache, names):
    """Each set in the USGS bucket's bounds (Web Mercator, from its ept.json), cached a week; new sets are read as they appear."""
    path = os.path.join(index_cache, "usgs-ept-bounds.json")
    bounds = {}
    if os.path.exists(path):
        with open(path, encoding="utf-8") as f:
            bounds = json.load(f)
        if time.time() - os.path.getmtime(path) > 7 * 86400:
            bounds = {k: v for k, v in bounds.items() if v}   # (sets that couldn't be read are asked again)
    todo = [n for n in names if n not in bounds]
    if todo:
        log(f"  reading the bounds of {len(todo)} sets in the USGS bucket (once)")

        def read(name):
            try:
                meta = json.loads(get(f"{EPT}/{name}/ept.json", tries=3, timeout=60))
                b = meta.get("boundsConforming") or meta["bounds"]
                return name, [b[0], b[1], b[3], b[4]]
            except Exception:
                return name, None
        with concurrent.futures.ThreadPoolExecutor(8) as pool:
            for name, b in pool.map(read, todo):
                bounds[name] = b
        os.makedirs(index_cache, exist_ok=True)
        with open(path + ".part", "w", encoding="utf-8") as f:
            json.dump(bounds, f)
        os.replace(path + ".part", path)
    return bounds


def usgs_by_bounds(bbox, index_cache, names):
    """
    Sets in the USGS bucket with points over most of bbox, found by their bounds rather than The National Map's list,
    newest first. The National Map lists the work units it has (often a newer one not yet in the bucket) under names
    the bucket doesn't always keep (KS_AREA3_NORTHEASTA_2012 is KS_Area3-NortheastA_2012 there, GA_Central_2_2019
    GA_Central_2_2018), and leaves out some sets the bucket has (Tennessee's 27 County, Kentucky's statewide set).
    """
    w, s, e, n = bbox
    x0, y0 = to_mercator(w, s)
    x1, y1 = to_mercator(e, n)
    found = []
    for name, b in usgs_bounds_index(index_cache, names).items():
        if not b or b[0] >= x1 or b[2] <= x0 or b[1] >= y1 or b[3] <= y0:
            continue
        survey = Survey(name, f"{EPT}/{name}", WebMercator(), "usgs", survey_year(name))
        density = box_density(survey, bbox)
        if density >= MIN_DENSITY:
            found.append((survey.year, density, survey))
    found.sort(key=lambda f: f[:2], reverse=True)
    return [f[2] for f in found]


def noaa_index(index_cache):
    """
    NOAA's EPT sets, as an index made from its catalog (one entry per set: where it is, its outline, its
    projection, its year and how many ground returns it has), rebuilt from the catalog once a month.
    """
    path = os.path.join(index_cache, "noaa-index.json")
    if os.path.exists(path) and time.time() - os.path.getmtime(path) < 30 * 86400:
        with open(path, encoding="utf-8") as f:
            return json.load(f)
    log("  reading NOAA's catalog of its lidar sets (190 MB, once a month)")
    try:
        # (Not kept: the index made from it is all that's needed, and a few hundred kilobytes.)
        catalog = get(NOAA_CATALOG, timeout=900)
    except Exception:
        if os.path.exists(path):   # an old index is better than none
            with open(path, encoding="utf-8") as f:
                return json.load(f)
        raise
    entries = []
    for item in json.loads(catalog)["features"]:
        p = item.get("properties", {})
        href = (item.get("assets", {}).get("ept") or {}).get("href", "")
        if p.get("pc:encoding") != "ept" or not href.endswith("/ept.json"):
            continue
        datum = href.split("/entwine/")[-1].split("/")[0]
        date = p.get("end_datetime") or p.get("datetime") or p.get("start_datetime") or ""
        classes = next((s.get("counts", []) for s in p.get("pc:schemas", []) if s.get("name") == "Classification"), [])
        geometry = item.get("geometry") or {}
        polygons = geometry.get("coordinates", []) if geometry.get("type") == "MultiPolygon" else [geometry.get("coordinates", [])]
        pj = p.get("proj:projjson") or {}
        entries.append({
            "id": item["id"].split("id_")[-1], "root": href[:-len("/ept.json")], "datum": datum,
            "year": int(date[:4]) if date[:4].isdigit() else 0, "bbox": item.get("bbox"),
            # (Most entries don't count their classes: -1 = not known.)
            "points": p.get("pc:count", 0), "ground": sum(c["count"] for c in classes if c.get("value") == 2) if classes else -1,
            "polygons": [[[[round(x, 5), round(y, 5)] for x, y, *_ in ring] for ring in poly] for poly in polygons],
            "projjson": pj.get("components", [pj])[0],
        })
    os.makedirs(index_cache, exist_ok=True)
    with open(path + ".part", "w", encoding="utf-8") as f:
        json.dump(entries, f)
    os.replace(path + ".part", path)
    return entries


def inside_polygons(x, y, polygons):
    """Whether the point is inside the (multi)polygon: an odd number of edge crossings, holes included."""
    crossings = 0
    for poly in polygons:
        for ring in poly:
            for (x0, y0), (x1, y1) in zip(ring, ring[1:] + ring[:1]):
                if (y0 > y) != (y1 > y) and x < x0 + (y - y0) * (x1 - x0) / (y1 - y0):
                    crossings += 1
    return crossings % 2 == 1


def box_share(entry, bbox, steps=8):
    """How much of bbox (west, south, east, north) a NOAA set's outline covers, from a grid of points over it."""
    b = entry.get("bbox") or [-180, -90, 180, 90]
    w, s, e, n = bbox
    if b[0] > e or b[2] < w or b[1] > n or b[3] < s:
        return 0.0
    hits = sum(inside_polygons(w + (e - w) * (i + 0.5) / steps, s + (n - s) * (j + 0.5) / steps, entry["polygons"])
               for i in range(steps) for j in range(steps))
    return hits / (steps * steps)


def outline_area_m2(entry):
    """The area of a set's outline (holes taken off), roughly, in square meters."""
    total = 0.0
    for poly in entry["polygons"]:
        for k, ring in enumerate(poly):
            if len(ring) < 3:
                continue
            lat = math.radians(sum(y for _, y in ring) / len(ring))
            a = 0.5 * abs(sum(x0 * y1 - x1 * y0 for (x0, y0), (x1, y1) in zip(ring, ring[1:] + ring[:1])))
            total += (-1 if k else 1) * a * 111320 * 110950 * math.cos(lat)
    return max(total, 1.0)


def noaa_surveys(bbox, index_cache, min_share=0.5, min_density=1.0):
    """
    NOAA's sets over bbox, newest first, of those covering nearly as much of it as the one that covers most (and at
    least min_share: their outlines follow the shore, so the sea in a coastal course's box isn't in them). Only
    those in the national vertical datum (NAVD88,
    or the islands' own, as NOAA's geoid18 and geoid12b folders hold them), with ground classified (where the catalog
    counts the classes; a set with too few ground returns over the box is found out once it's read), in a projection
    handled here, and with at least min_density points per square meter over their outline (the old surveys from the
    1990s and 2000s are sparser than trees can be found in).
    """
    found = []
    for entry in noaa_index(index_cache):
        if entry["datum"] not in ("geoid18", "geoid12b") or entry["ground"] == 0:
            continue
        share = box_share(entry, bbox)
        if share < min_share:
            continue
        crs = crs_from_projjson(entry["projjson"])
        density = entry["points"] / outline_area_m2(entry)
        if crs is None or density < min_density:
            continue
        found.append((entry["year"], entry["datum"] == "geoid18", share, Survey(
            f"noaa-{entry['id']}", entry["root"], crs, "noaa", entry["year"],
            f"Digital Coast dataset {entry['id']}, about {density:.0f} points per m2, {100 * share:.0f}% of the box",
            f"{NOAA_CREDIT} (dataset {entry['id']}, {entry['year']})")))
    best = max((f[2] for f in found), default=0.0)
    found = [f for f in found if f[2] >= best - 0.1]
    found.sort(key=lambda f: f[:3], reverse=True)
    return [f[3] for f in found]


def pick_survey(bbox, wanted, index_cache, newer_by, noaa=True, skip=()):
    """
    The survey to use: --project's, else the newest 3DEP set, unless NOAA has one newer_by years newer or 3DEP none.
    Those named in skip (tried already, and found without ground returns) are passed over for the next.
    """
    if wanted:
        if wanted.startswith("noaa-"):
            survey = next((s for s in noaa_surveys(bbox, index_cache, min_share=0.0, min_density=0.0) if s.name == wanted), None)
            if survey is None:
                sys.exit(f"No NOAA set {wanted} over that box.")
        else:
            survey = Survey(wanted, f"{EPT}/{wanted}", WebMercator(), "usgs", survey_year(wanted))
        survey.meta = json.loads(get(f"{survey.root}/ept.json"))
        return survey
    usgs, missing = usgs_surveys(bbox, index_cache)
    for unit in missing:
        log(f"  3DEP {unit}: not published as EPT, skipped")
    coastal = []
    if noaa:
        try:
            coastal = noaa_surveys(bbox, index_cache)
        except Exception as e:   # (3DEP's lidar still does without it)
            log(f"  couldn't read NOAA's list of lidar sets: {e}")
    for s in coastal[:5]:
        log(f"  NOAA {s.name} ({s.year}): {s.title}")
    choices = list(usgs)
    if coastal and (not usgs or coastal[0].year >= usgs[0].year + newer_by):
        choices = coastal + usgs
    elif coastal:
        choices = usgs + coastal
    if skip:
        choices = [c for c in choices if c.name not in skip]
        if not choices:
            sys.exit(f"None of the surveys over the box has ground returns classified: {', '.join(skip)}")
    for survey in choices:
        try:
            survey.meta = json.loads(get(f"{survey.root}/ept.json"))
            return survey
        except urllib.error.HTTPError:
            log(f"  {survey.name}: its EPT set can't be read, skipped")
    if not usgs and not coastal and not missing:
        sys.exit("No 3DEP or NOAA lidar covers that box.")
    sys.exit(f"None of the surveys over the box are in the EPT buckets: {', '.join(missing + [s.name for s in choices])}")


# ---- the octree ------------------------------------------------------------------------------

def overlapping_nodes(survey, box):
    """(key, depth, points, share of the node inside box) for every node over box (x0, y0, x1, y1 in the set's frame)."""
    b = survey.meta["bounds"]
    found, pending = [], ["0-0-0-0"]
    while pending:
        key = pending.pop()
        for k, count in json.loads(get(f"{survey.root}/ept-hierarchy/{key}.json")).items():
            d, x, y, _ = (int(v) for v in k.split("-"))
            size_x, size_y = (b[3] - b[0]) / 2 ** d, (b[4] - b[1]) / 2 ** d
            x0, y0 = b[0] + x * size_x, b[1] + y * size_y
            ox = min(x0 + size_x, box[2]) - max(x0, box[0])
            oy = min(y0 + size_y, box[3]) - max(y0, box[1])
            if ox <= 0 or oy <= 0:
                continue
            if count == -1:
                if k != key:
                    pending.append(k)   # its subtree is in a file of its own
            elif count > 0:
                found.append((k, d, count, ox * oy / (size_x * size_y)))
    return found


def choose_depth(nodes, area_m2, density):
    """The shallowest depth whose points (with all shallower ones) give density points per square world unit in the box."""
    by_depth = {}
    for _, d, count, share in nodes:
        by_depth[d] = by_depth.get(d, 0) + count * share
    total = 0.0
    for d in sorted(by_depth):
        total += by_depth[d]
        log(f"  depth {d:2}: {total / area_m2:6.2f} points per m2")
        if total / area_m2 >= density:
            return d
    return max(by_depth)


def download_nodes(survey, nodes, cache, workers=32):
    """Downloads the nodes' LAZ files into cache (skipping ones already there); returns their paths."""
    os.makedirs(cache, exist_ok=True)
    paths = [os.path.join(cache, f"{k}.laz") for k, *_ in nodes]

    def fetch(i):
        path = paths[i]
        if not os.path.exists(path):
            data = get(f"{survey.root}/ept-data/{nodes[i][0]}.laz")
            with open(path + ".part", "wb") as f:
                f.write(data)
            os.replace(path + ".part", path)
        return os.path.getsize(path)

    done, size = 0, 0
    with concurrent.futures.ThreadPoolExecutor(workers) as pool:
        for n in pool.map(fetch, range(len(paths))):
            done += 1
            size += n
            if done % 25 == 0 or done == len(paths):
                log(f"  {done}/{len(paths)} nodes, {size / 1e6:.0f} MB")
    return paths


# ---- the canopy height grid ------------------------------------------------------------------

class Grid:
    """Cells of `cell_size` over the box in local world units east / north of its south-west corner (row 0 = south)."""

    def __init__(self, box, k, cell_size):
        self.box, self.cell_size = box, cell_size
        self.k = k   # world units per unit of the set's frame (Web Mercator stretches distances by 1 / cos(lat); UTM barely)
        self.cols = int(math.ceil((box[2] - box[0]) * self.k / cell_size))
        self.rows = int(math.ceil((box[3] - box[1]) * self.k / cell_size))
        n = self.rows * self.cols
        self.top = np.full(n, -np.inf, np.float32)
        self.ground_sum = np.zeros(n, np.float64)
        self.ground_count = np.zeros(n, np.int32)

    def add(self, summary):
        """Takes in one file's points, as summed up by `summarize`."""
        if summary is None:
            return
        cells, tops, ground_cells, ground_sum, ground_count = summary
        self.top[cells] = np.maximum(self.top[cells], tops)
        self.ground_sum[ground_cells] += ground_sum
        self.ground_count[ground_cells] += ground_count

    def canopy_height(self):
        """
        Top minus ground, world units (2D, row 0 south), the ground, and which ground cells are measured or near one
        that is (within `NEAR_GROUND` world units). Ground under thick cover is filled in from the cells around it.
        """
        shape = (self.rows, self.cols)
        ground = np.where(self.ground_count > 0, self.ground_sum / np.maximum(self.ground_count, 1), np.nan).reshape(shape)
        holes = np.isnan(ground)
        log(f"  ground returns in {100 * (1 - holes.mean()):.0f}% of cells; filling the rest")
        near = max_filter(np.where(holes, 0.0, 1.0), max(1, int(round(NEAR_GROUND / self.cell_size)))) > 0
        ground = fill_holes(ground)
        top = self.top.reshape(shape)
        top = np.where(np.isfinite(top), top, ground)
        return np.clip(top - ground, 0, None).astype(np.float32), ground, near


def summarize(job):
    """
    One LAZ file's points as the grid needs them: the highest return in each cell it has canopy points in, and the sum
    and number of the ground returns in each cell it has those in (None if no point is inside the box). Unpacking the
    files is most of the work, so this runs in several processes at once (it takes and returns only plain arrays).
    """
    path, box, k, cell_size, cols, rows = job
    import laspy
    las = laspy.read(path)
    x, y, z = np.asarray(las.x), np.asarray(las.y), np.asarray(las.z, np.float32)
    cls = np.asarray(las.classification)
    inside = (x >= box[0]) & (x < box[2]) & (y >= box[1]) & (y < box[3])
    if not inside.any():
        return None
    x, y, z, cls = x[inside], y[inside], z[inside], cls[inside]
    col = np.minimum(((x - box[0]) * k / cell_size).astype(np.int64), cols - 1)
    row = np.minimum(((y - box[1]) * k / cell_size).astype(np.int64), rows - 1)
    cell = row * cols + col
    canopy = ~np.isin(cls, NOT_CANOPY)
    c, zc = cell[canopy], z[canopy]
    order = np.argsort(c, kind="stable")
    c, zc = c[order], zc[order]
    starts = np.flatnonzero(np.r_[True, c[1:] != c[:-1]]) if c.size else np.zeros(0, np.int64)
    tops = np.maximum.reduceat(zc, starts) if c.size else zc
    ground = cls == 2
    ground_cells, which = np.unique(cell[ground], return_inverse=True)
    ground_sum = np.bincount(which, weights=z[ground], minlength=ground_cells.size)
    ground_count = np.bincount(which, minlength=ground_cells.size).astype(np.int32)
    return c[starts], tops, ground_cells, ground_sum, ground_count


def shifted(a, dy, dx, fill):
    """a moved by (dy, dx) cells, edges filled with fill."""
    out = np.full_like(a, fill)
    h, w = a.shape
    out[max(dy, 0):h + min(dy, 0), max(dx, 0):w + min(dx, 0)] = a[max(-dy, 0):h + min(-dy, 0), max(-dx, 0):w + min(-dx, 0)]
    return out


def fill_holes(a, rounds=500):
    """Fills NaN cells with the mean of their filled neighbors, growing in from the edges of each hole."""
    # Only the holes are worked on (their cells, as lists of rows and columns), not the whole grid each round: a pond
    # a hundred cells across takes fifty rounds, and the grid has ten million cells.
    a = np.pad(a, 1, constant_values=np.nan)
    r, c = np.nonzero(np.isnan(a[1:-1, 1:-1]))
    r, c = r + 1, c + 1
    for _ in range(rounds):
        if r.size == 0:
            break
        total = np.zeros(r.size, a.dtype)
        count = np.zeros(r.size, a.dtype)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                if dy or dx:
                    s = a[r - dy, c - dx]
                    ok = ~np.isnan(s)
                    total[ok] += s[ok]
                    count[ok] += 1
        grow = count > 0
        if not grow.any():
            break
        a[r[grow], c[grow]] = total[grow] / count[grow]
        r, c = r[~grow], c[~grow]
    a = a[1:-1, 1:-1]
    return np.where(np.isnan(a), np.nanmean(a), a)


def smooth(a):
    """A light 3x3 blur (1-2-1 each way), so a crown's ragged top gives one maximum, not several."""
    out = np.pad(a, 1, mode="edge")   # the edge cells repeat, so nothing wraps round from the far side
    out = (out[:-2] + 2 * out[1:-1] + out[2:]) / 4
    out = (out[:, :-2] + 2 * out[:, 1:-1] + out[:, 2:]) / 4
    return out


def max_filter(a, radius):
    """Highest value within `radius` cells (a square window), by growing a 3x3 maximum."""
    out = a
    for _ in range(radius):
        grown = out
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                if dy or dx:
                    grown = np.maximum(grown, shifted(out, dy, dx, -np.inf))
        out = grown
    return out


# ---- trees -----------------------------------------------------------------------------------

def window_radius(height):
    """How far (world units) a tree of this height must be the highest to count as a top: wider crowns on taller trees."""
    return np.clip(1.0 + 0.11 * height, 1.5, 6.0)


SPIKE = 8.0   # world units a canopy cell may stand above all but one of the eight round it
SPIKE_REACH = 3   # cells round a spike in which a real crown has other returns at least half as high


def despike(chm, measured):
    """
    The canopy without stray returns in the air (birds, haze, noise the survey didn't class as such): a cell more than
    SPIKE above all but one of its eight neighbors, with at most one other cell within SPIKE_REACH even half as high,
    is lowered to the second highest of those neighbors. A crown covers many cells; one scanned without its leaves, or
    by a sparse survey, has gaps in it, but other returns near. Only where at least six of the eight neighbors have
    returns of their own (`measured`): an empty cell reads as ground. (The survey over Victory Ranch, Utah, had
    thousands, spread evenly from the ground up past 50 world units, each of which would be a tree.)
    """
    padded = np.pad(chm, 1, mode="edge")
    has = np.pad(measured, 1, mode="edge")
    rows, cols = chm.shape
    first = np.zeros_like(chm)
    second = np.zeros_like(chm)
    known = np.zeros(chm.shape, np.uint8)
    for dy in (0, 1, 2):
        for dx in (0, 1, 2):
            if dy == 1 and dx == 1:
                continue
            v = padded[dy:dy + rows, dx:dx + cols]
            second = np.maximum(second, np.minimum(first, v))
            first = np.maximum(first, v)
            known += has[dy:dy + rows, dx:dx + cols]
    r, c = np.nonzero((chm - second > SPIKE) & (known >= 6))
    wide = np.pad(chm, SPIKE_REACH)
    high = np.zeros(r.size, np.int32)   # cells round each at least half as high (itself one of them)
    for dy in range(2 * SPIKE_REACH + 1):
        for dx in range(2 * SPIKE_REACH + 1):
            high += wide[r + dy, c + dx] >= chm[r, c] / 2
    stray = high <= 2
    log(f"  {int(stray.sum()):,} stray returns in the air left out")
    out = chm.copy()
    out[r[stray], c[stray]] = second[r[stray], c[stray]]
    return out


def find_tops(chm, cell_size, min_height, max_height):
    """(row, col, height) of tree tops: local maxima of the smoothed canopy, taller than min_height."""
    s = smooth(chm)
    candidate = (s >= min_height) & (s >= max_filter(s, 1))
    rows, cols = np.nonzero(candidate)
    heights = chm[rows, cols]
    keep = heights <= max_height   # higher than any tree: birds, cranes, missed noise
    rows, cols, heights = rows[keep], cols[keep], heights[keep]
    smoothed = s[rows, cols]
    radius = np.maximum(1, np.round(window_radius(smoothed) / cell_size).astype(int))
    is_top = np.zeros(rows.size, bool)
    for r in np.unique(radius):
        m = radius == r
        is_top[m] = smoothed[m] >= max_filter(s, int(r))[rows[m], cols[m]]
    rows, cols, heights = rows[is_top], cols[is_top], heights[is_top]

    # A flat top can give a few neighboring maxima: keep the tallest within half a window of each other.
    order = np.argsort(-heights)
    rows, cols, heights = rows[order], cols[order], heights[order]
    cell = 4.0 / cell_size
    taken, keep = {}, []
    for i in range(rows.size):
        sep = 0.5 * window_radius(heights[i]) / cell_size
        gy, gx = int(rows[i] // cell), int(cols[i] // cell)
        clash = False
        for oy in (-1, 0, 1):
            for ox in (-1, 0, 1):
                for j in taken.get((gy + oy, gx + ox), ()):
                    if (rows[j] - rows[i]) ** 2 + (cols[j] - cols[i]) ** 2 < sep * sep:
                        clash = True
                        break
        if not clash:
            taken.setdefault((gy, gx), []).append(i)
            keep.append(i)
    keep = np.array(keep, int)
    return rows[keep], cols[keep], heights[keep]


def crown_radii(chm, rows, cols, heights, cell_size):
    """Each tree's crown radius (world units): canopy cells around it go to the nearest top they could belong to."""
    best = np.full(chm.shape, np.inf, np.float32)
    owner = np.full(chm.shape, -1, np.int32)
    for i in range(rows.size):
        h = heights[i]
        reach = int(math.ceil(min(12.0, 2.5 + 0.35 * h) / cell_size))
        r0, r1 = max(rows[i] - reach, 0), min(rows[i] + reach + 1, chm.shape[0])
        c0, c1 = max(cols[i] - reach, 0), min(cols[i] + reach + 1, chm.shape[1])
        yy, xx = np.mgrid[r0:r1, c0:c1]
        d2 = ((yy - rows[i]) ** 2 + (xx - cols[i]) ** 2).astype(np.float32)
        window = chm[r0:r1, c0:c1]
        mine = (d2 <= reach * reach) & (window >= max(2.0, 0.4 * h)) & (window <= h + 0.5) & (d2 < best[r0:r1, c0:c1])
        best[r0:r1, c0:c1][mine] = d2[mine]
        owner[r0:r1, c0:c1][mine] = i
    area = np.bincount(owner[owner >= 0], minlength=rows.size) * cell_size * cell_size
    return np.maximum(np.sqrt(area / math.pi), cell_size)


def clusters(rows, cols, radii, cell_size, gap=1.0):
    """Cluster number of each tree: trees whose crowns come within `gap` world units of each other are in one."""
    parent = np.arange(rows.size)

    def root(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    e, n = cols * cell_size, rows * cell_size
    cell = 2 * float(radii.max(initial=1)) + gap
    buckets = {}
    for i in range(rows.size):
        buckets.setdefault((int(e[i] // cell), int(n[i] // cell)), []).append(i)
    for (bx, by), members in buckets.items():
        near = [j for ox in (-1, 0, 1) for oy in (-1, 0, 1) for j in buckets.get((bx + ox, by + oy), ())]
        for i in members:
            for j in near:
                if j > i and (e[i] - e[j]) ** 2 + (n[i] - n[j]) ** 2 <= (radii[i] + radii[j] + gap) ** 2:
                    parent[root(i)] = root(j)
    roots = np.array([root(i) for i in range(rows.size)], int)
    _, number, size = np.unique(roots, return_inverse=True, return_counts=True)
    return number, size[number]


def kind_of(size):
    return "single" if size == 1 else "group" if size <= 5 else "dense"


# ---- output ----------------------------------------------------------------------------------

def source_line(survey):
    """The first comment line of a trees file: where the lidar came from, and its credit."""
    if survey.source == "noaa":
        return (f"# Trees from NOAA coastal lidar, {survey.title.split(',')[0]} ({survey.year}) (public domain, U.S. government). "
                f"Credit: {survey.credit}.\n")
    return f"# Trees from USGS 3DEP lidar, survey {survey.name} (public domain, U.S. Geological Survey).\n"


def write_csv(path, survey, grid, rows, cols, heights, radii, number, size, args, gap=None):
    """
    The trees file. `gap` adds the trees estimated from C-CAP's canopy where the survey has no points (see
    `fill_gap`): (lat, lon, heights, radii, cluster numbers, cluster sizes, height), numbered after the lidar's.
    """
    e = (cols + 0.5) * grid.cell_size
    n = (rows + 0.5) * grid.cell_size
    lon, lat = survey.crs.inverse(grid.box[0] + e / grid.k, grid.box[1] + n / grid.k)
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    with gzip.open(path, "wt", encoding="utf-8", newline="\n") as f:
        f.write(source_line(survey))
        if gap is not None:
            f.write(f"# Where the survey has no points, {len(gap[0]):,} trees estimated from {gap[7]}. Credit: {gap[8]}.\n")
            f.write(f"# estimated: those trees (cluster {int(number.max(initial=-1)) + 1} and up) are spread over the canopy's outline, "
                    f"heights a regional default of {gap[6]:.0f} world units, not measured.\n")
        f.write(f"# Made by tools/fetch-canopy.py: box {args.bbox}, {grid.cell_size} world-unit cells, {args.density} points per square world unit, "
                f"trees from {args.min_height * 3.28084:.0f} ft.\n")
        f.write("# crown_m = crown radius; trees with the same cluster touch; kind: single, group (2-5), dense (6+).\n")
        f.write("lat,lon,height_m,crown_m,cluster,kind\n")
        for i in np.argsort(number, kind="stable"):
            f.write(f"{lat[i]:.7f},{lon[i]:.7f},{heights[i]:.1f},{radii[i]:.1f},{number[i]},{kind_of(size[i])}\n")
        if gap is not None:
            g_lat, g_lon, g_heights, g_radii, g_number, g_size = gap[:6]
            first = int(number.max(initial=-1)) + 1
            for i in np.argsort(g_number, kind="stable"):
                f.write(f"{g_lat[i]:.7f},{g_lon[i]:.7f},{g_heights[i]:.1f},{g_radii[i]:.1f},{first + g_number[i]},{kind_of(g_size[i])}\n")


def write_preview(path, chm, rows, cols, radii, size, cell_size):
    from PIL import Image, ImageDraw
    shade = np.clip(chm / 30.0, 0, 1)
    rgb = np.stack([30 + 20 * shade, 40 + 160 * shade, 30 + 40 * shade], axis=-1).astype(np.uint8)[::-1]   # north up
    image = Image.fromarray(rgb)
    draw = ImageDraw.Draw(image)
    colors = {"single": (80, 255, 80), "group": (255, 220, 60), "dense": (255, 70, 60)}
    h = chm.shape[0]
    for i in range(rows.size):
        x, y, r = cols[i], h - 1 - rows[i], max(1.0, radii[i] / cell_size)
        draw.ellipse([x - r, y - r, x + r, y + r], outline=colors[kind_of(size[i])])
    image.save(path)


# ---- the ground ------------------------------------------------------------------------------

NEAR_GROUND = 4.0   # world units from a measured ground cell that the lidar's ground still counts as measured
BLEND = 10          # ground.dem cells over which the lidar's ground eases into the service's at its edge


def dem_resolution(bbox, steps=6):
    """
    The cell size (world units) of the data the 3DEP elevation service has at a grid of points over bbox (its
    getSamples answer, the item it would draw each from): one number per point, None where it said nothing.
    """
    w, s, e, n = bbox
    points = [[w + (e - w) * (i + 0.5) / steps, s + (n - s) * (j + 0.5) / steps] for i in range(steps) for j in range(steps)]
    form = urllib.parse.urlencode({
        "geometry": json.dumps({"points": points, "spatialReference": {"wkid": 4326}}),
        "geometryType": "esriGeometryMultipoint", "returnFirstValueOnly": "true", "outFields": "Name,LowPS", "f": "json",
    }).encode("ascii")
    answer = json.loads(get(f"{DEM_SERVICE}/getSamples", data=form))
    if "samples" not in answer:
        raise RuntimeError(f"the elevation service said {str(answer)[:200]}")
    sizes = [None] * len(points)
    for sample in answer["samples"]:
        r = sample.get("resolution")
        # (In the item's own units: meters, or degrees for the arc-second models, 1/3 arc-second being 9.26e-5.)
        sizes[sample.get("locationId", 0)] = None if r is None else r * 111320 if r < 0.01 else r
    return sizes


def dem_is_coarse(bbox, coarse):
    """Whether the service's data over most of bbox has cells over `coarse` world units, and what they are."""
    sizes = [r for r in dem_resolution(bbox) if r is not None]
    if not sizes:
        return True, "no answer for any point"
    share = sum(1 for r in sizes if r > coarse) / len(sizes)
    summary = f"{100 * share:.0f}% of points over {coarse:g} world units (cells {min(sizes):g} to {max(sizes):g})"
    return share > 0.5, summary


def dem_grid(bbox, cell=1.0):
    """
    The width and height of the grid fetch-elevation.ps1 gets over bbox: the width it asks for, and the height the
    service sends with it, which keeps the cells square in degrees whatever height is asked for.
    """
    w, s, e, n = bbox
    mid = math.radians((s + n) / 2)
    width = int(math.ceil((e - w) * 111320 * math.cos(mid) / cell))
    return width, int(round(width * (n - s) / (e - w)))


def lidar_ground_onto(survey, grid, ground, near, west, south, east, north, width, height):
    """
    The lidar's ground at the cell centers of a latitude/longitude grid (rows north to south), between the four nearest
    lidar cells; NaN where any of them isn't measured or near a measured one.
    """
    out = np.full((height, width), np.nan, np.float32)
    lons = west + (np.arange(width) + 0.5) * (east - west) / width
    g = np.where(near, ground, np.nan)
    for y in range(height):
        lat = north - (y + 0.5) * (north - south) / height
        px, py = survey.crs.forward(lons, np.full(width, lat))
        fx = (np.asarray(px) - grid.box[0]) * grid.k / grid.cell_size - 0.5
        fy = (np.asarray(py) - grid.box[1]) * grid.k / grid.cell_size - 0.5
        x0, y0 = np.floor(fx).astype(int), np.floor(fy).astype(int)
        ok = (x0 >= 0) & (y0 >= 0) & (x0 + 1 < grid.cols) & (y0 + 1 < grid.rows)
        tx, ty = fx - x0, fy - y0
        xa, ya = np.clip(x0, 0, grid.cols - 2), np.clip(y0, 0, grid.rows - 2)
        z = (g[ya, xa] * (1 - tx) * (1 - ty) + g[ya, xa + 1] * tx * (1 - ty)
             + g[ya + 1, xa] * (1 - tx) * ty + g[ya + 1, xa + 1] * tx * ty)
        out[y] = np.where(ok, z, np.nan)
    return out


def read_dem(path):
    """A .dem file (see fetch-elevation.ps1): heights (rows north to south), west, south, east, north, and whether it's in tenths."""
    import struct
    with gzip.open(path, "rb") as f:
        data = f.read()
    magic = data[:6]
    if magic not in (b"SQDEM1", b"SQDEM2"):
        raise ValueError(f"{path} isn't a .dem file")
    width, height = struct.unpack_from("<ii", data, 6)
    west, south, east, north = struct.unpack_from("<dddd", data, 14)
    base, at = struct.unpack_from("<f", data, 46)[0], 50
    step = 0.01
    if magic == b"SQDEM2":
        step, at = struct.unpack_from("<f", data, 50)[0], 54
    deltas = np.frombuffer(data, "<i2", width * height, at).reshape(height, width).astype(np.int64)
    z = base + np.cumsum(deltas, axis=1) * np.float64(np.float32(step))
    return z, west, south, east, north, magic == b"SQDEM2"


def write_dem(path, z, west, south, east, north, coarse=False):
    """Writes heights (rows north to south) as a .dem file, as GeoRaster.cs's Dem.Write stores them."""
    import struct
    low, high = float(np.min(z)), float(np.max(z))
    tenths = high - low > 650
    if tenths and not coarse:
        raise ValueError("Elevation range too large for hundredth-unit storage.")
    step = np.float32(0.1 if tenths else 0.01)
    low = np.float32(low)
    counts = np.round((z - low) / step).astype(np.int64)
    deltas = np.diff(counts, axis=1, prepend=0).astype("<i2")
    height, width = z.shape
    head = (b"SQDEM2" if tenths else b"SQDEM1") + struct.pack("<ii", width, height) + struct.pack("<dddd", west, south, east, north)
    head += struct.pack("<f", low) + (struct.pack("<f", step) if tenths else b"")
    with gzip.open(path + ".part", "wb") as f:
        f.write(head + deltas.tobytes())
    os.replace(path + ".part", path)


def distance_inward(valid, limit):
    """How many cells (up to limit) each valid cell is from the nearest one that isn't, by growing the invalid ones."""
    dist = np.where(valid, limit, 0).astype(np.float32)
    edge = ~valid
    for d in range(1, limit):
        grown = edge.copy()
        grown[1:] |= edge[:-1]
        grown[:-1] |= edge[1:]
        grown[:, 1:] |= edge[:, :-1]
        grown[:, :-1] |= edge[:, 1:]
        dist[grown & valid & (dist == limit)] = d
        edge = grown
    return dist


def merge_ground(npz_path, dem_path):
    """
    Puts the lidar's ground (saved by --ground-out) into a course's ground.dem: the lidar where it has ground, the
    service's heights elsewhere, eased into each other over BLEND cells. The lidar is first moved up or down by the
    middle of its difference from the service, so it meets the land around the course (horizon.dem, from the same
    service) and the sea's level as before. Returns a line saying what it did.
    """
    lidar = np.load(npz_path)
    z, west, south, east, north, tenths = read_dem(dem_path)
    height, width = z.shape
    lz = lidar["z"].astype(np.float64)
    lw, ls, le, ln = (float(v) for v in lidar["box"])
    if lz.shape != z.shape or max(abs(lw - west), abs(ls - south), abs(le - east), abs(ln - north)) > 1e-9:
        # (Another grid: the lidar's nearest cell to each of this one's cell centers.)
        lats = north - (np.arange(height) + 0.5) * (north - south) / height
        lons = west + (np.arange(width) + 0.5) * (east - west) / width
        ys = np.clip(((ln - lats) / (ln - ls) * lz.shape[0]).astype(int), 0, lz.shape[0] - 1)
        xs = np.clip(((lons - lw) / (le - lw) * lz.shape[1]).astype(int), 0, lz.shape[1] - 1)
        inside = ((lats >= ls) & (lats <= ln))[:, None] & ((lons >= lw) & (lons <= le))[None, :]
        lz = np.where(inside, lz[np.ix_(ys, xs)], np.nan)
    valid = ~np.isnan(lz)
    if valid.mean() < 0.05:
        return f"the lidar has ground in only {100 * valid.mean():.0f}% of the cells; {os.path.basename(dem_path)} left as it was"
    shift = float(np.median(z[valid] - lz[valid]))
    weight = distance_inward(valid, BLEND) / BLEND
    merged = np.where(valid, z + weight * (np.nan_to_num(lz) + shift - z), z)
    write_dem(dem_path, merged, west, south, east, north, tenths)
    return (f"lidar ground in {100 * valid.mean():.0f}% of {width} x {height} cells (moved {shift:+.2f} world units to meet the service's), "
            f"the rest the service's -> {os.path.abspath(dem_path)}")


# ---- trees from the land cover, where there's no lidar ---------------------------------------

CCAP_SERVICE = "https://coast.noaa.gov/arcgis/rest/services/Landcover/CCAP_High_Resolution_Canopy/ImageServer"
CCAP_CREDIT = "Tree canopy: NOAA Office for Coastal Management, C-CAP High Resolution Land Cover"
CCAP_TREE = 1   # the service's classes: 0 none (or no data), 1 tree canopy, 2 scrub/shrub (left out: under tree height)


def ccap_canopy(bbox):
    """
    NOAA C-CAP's 1 m canopy over bbox, from its image service: a grid of classes (rows north to south) on the grid
    fetch-elevation.ps1 gets (square cells in degrees), or None where the service has no canopy at all over the box
    (outside the states it has mapped, it answers with nothing but zeros).
    """
    width, height = dem_grid(bbox)
    w, s, e, n = bbox
    if width > 15000 or height > 4100 * 3:
        raise RuntimeError(f"the box is too big for the canopy service ({width} x {height} cells)")
    rows = []
    # (The service sends at most 4100 rows at a time: the box is asked for in bands.)
    bands = int(math.ceil(height / 4000))
    for b in range(bands):
        r0, r1 = b * height // bands, (b + 1) * height // bands
        top, bottom = n - r0 * (n - s) / height, n - r1 * (n - s) / height
        query = urllib.parse.urlencode({
            "bbox": f"{w},{bottom},{e},{top}", "bboxSR": 4326, "imageSR": 4326, "size": f"{width},{r1 - r0}",
            "format": "bsq", "pixelType": "U8", "interpolation": "RSP_NearestNeighbor", "f": "image",
        })
        # The cells as bytes, a row at a time from the north (then a bit mask, not needed). The cells asked for are
        # square in degrees, as the service would make them, so it keeps the box as asked.
        data = get(f"{CCAP_SERVICE}/exportImage?{query}")
        if len(data) < width * (r1 - r0) or data[:1] in (b"{", b"<"):
            raise RuntimeError(f"the canopy service sent {data[:200]!r}")
        rows.append(np.frombuffer(data, np.uint8, width * (r1 - r0)).reshape(r1 - r0, width))
    classes = np.vstack(rows)
    return classes if classes.any() else None


WORLDCOVER = "https://esa-worldcover.s3.eu-central-1.amazonaws.com/v200/2021/map/ESA_WorldCover_10m_2021_v200_{}_Map.tif"
WORLDCOVER_CREDIT = "© ESA WorldCover project 2021, modified Copernicus Sentinel data (CC BY 4.0)"
WORLDCOVER_TREES = (10, 95)   # tree cover, mangroves
WORLDCOVER_STEP = 1 / 12000   # degrees: its 10 m cells (each file is 3 degrees square, 36,000 cells a side)


def read_cog_window(url, col0, row0, cols, rows):
    """
    Cells [row0, row0 + rows) x [col0, col0 + cols) of a cloud-optimized GeoTIFF's full image (8-bit, tiled, Deflate or
    none, as WorldCover's are), read by HTTP ranges; None where there's no such file (no WorldCover file: all sea).
    """
    import struct
    import zlib
    try:
        head = get(url, byte_range=(0, 65535))
    except urllib.error.HTTPError as e:
        if e.code in (403, 404):
            return None
        raise
    if head[:4] != b"II*\x00":
        raise RuntimeError(f"{url} isn't a little-endian TIFF")
    at = struct.unpack_from("<I", head, 4)[0]
    tags = {}
    for i in range(struct.unpack_from("<H", head, at)[0]):
        tag, kind, count, value = struct.unpack_from("<HHII", head, at + 2 + 12 * i)
        if tag not in (256, 257, 258, 259, 317, 322, 323, 324, 325) or kind not in (3, 4):
            continue   # (the georeferencing isn't needed: WorldCover's grid is fixed)
        size = {3: 2, 4: 4}[kind] * count
        if size <= 4:
            tags[tag] = [value & 0xFFFF] if kind == 3 else [value]
        else:
            data = head[value:value + size] if value + size <= len(head) else get(url, byte_range=(value, value + size - 1))
            tags[tag] = list(struct.unpack_from(f"<{count}{'H' if kind == 3 else 'I'}", data))
    width, height = tags[256][0], tags[257][0]
    tile_w, tile_h = tags[322][0], tags[323][0]
    offsets, counts = tags[324], tags[325]
    compression, predictor = tags.get(259, [1])[0], tags.get(317, [1])[0]
    if tags.get(258, [8])[0] != 8 or compression not in (1, 8, 32946) or predictor not in (1, 2):
        raise RuntimeError(f"{url}: a kind of TIFF not read here")
    out = np.zeros((rows, cols), np.uint8)
    across = (width + tile_w - 1) // tile_w
    c0, c1 = max(col0, 0), min(col0 + cols, width)
    r0, r1 = max(row0, 0), min(row0 + rows, height)
    for ty in range(r0 // tile_h, (r1 - 1) // tile_h + 1):
        for tx in range(c0 // tile_w, (c1 - 1) // tile_w + 1):
            t = ty * across + tx
            if counts[t] == 0:
                continue
            raw = get(url, byte_range=(offsets[t], offsets[t] + counts[t] - 1))
            cells = zlib.decompress(raw) if compression != 1 else raw
            tile = np.frombuffer(cells, np.uint8, tile_w * tile_h).reshape(tile_h, tile_w)
            if predictor == 2:
                tile = np.cumsum(tile, axis=1, dtype=np.uint8)
            ya, yb = max(r0, ty * tile_h), min(r1, (ty + 1) * tile_h)
            xa, xb = max(c0, tx * tile_w), min(c1, (tx + 1) * tile_w)
            out[ya - row0:yb - row0, xa - col0:xb - col0] = tile[ya - ty * tile_h:yb - ty * tile_h, xa - tx * tile_w:xb - tx * tile_w]
    return out


def worldcover_canopy(bbox):
    """
    ESA WorldCover's trees (its tree cover and mangroves, 10 m cells) over bbox as a canopy mask on the grid
    fetch-elevation.ps1 gets, as `ccap_canopy` gives (rows north to south, CCAP_TREE where there are trees); None where
    it has no trees over the box. Its cells are eased onto the 1 m grid (the share of tree cells round each point, more
    than half of them a tree), so a wood's edge is rounded rather than stepped in 10 m squares.
    """
    w, s, e, n = bbox
    step = WORLDCOVER_STEP
    # The box in WorldCover's cells (counted from 180 W and 90 N), with a cell to spare round it for the easing.
    col0, col1 = int(math.floor((w + 180) / step)) - 1, int(math.ceil((e + 180) / step)) + 1
    row0, row1 = int(math.floor((90 - n) / step)) - 1, int(math.ceil((90 - s) / step)) + 1
    trees = np.zeros((row1 - row0, col1 - col0), np.float32)
    for lat in range(int(math.floor(s / 3)) * 3, int(math.floor(n / 3)) * 3 + 1, 3):
        for lon in range(int(math.floor(w / 3)) * 3, int(math.floor(e / 3)) * 3 + 1, 3):
            name = f"{'S' if lat < 0 else 'N'}{abs(lat):02d}{'W' if lon < 0 else 'E'}{abs(lon):03d}"
            # The file's own cells: its top-left corner is (lon, lat + 3).
            fc0, fr0 = int(round((lon + 180) / step)), int(round((90 - (lat + 3)) / step))
            a0, a1 = max(col0, fc0), min(col1, fc0 + 36000)
            b0, b1 = max(row0, fr0), min(row1, fr0 + 36000)
            if a1 <= a0 or b1 <= b0:
                continue
            cells = read_cog_window(WORLDCOVER.format(name), a0 - fc0, b0 - fr0, a1 - a0, b1 - b0)
            if cells is not None:
                trees[b0 - row0:b1 - row0, a0 - col0:a1 - col0] = np.isin(cells, WORLDCOVER_TREES)
    if not trees.any():
        return None
    width, height = dem_grid(bbox)
    fx = (w + (np.arange(width) + 0.5) * (e - w) / width + 180) / step - 0.5 - col0
    x0 = np.clip(np.floor(fx).astype(int), 0, trees.shape[1] - 2)
    tx = (fx - x0).astype(np.float32)
    canopy = np.zeros((height, width), np.uint8)
    for y in range(0, height, 512):   # (in bands: a big course's grid is ten million cells)
        ys = np.arange(y, min(y + 512, height))
        fy = (90 - (n - (ys + 0.5) * (n - s) / height)) / step - 0.5 - row0
        y0 = np.clip(np.floor(fy).astype(int), 0, trees.shape[0] - 2)
        ty = (fy - y0).astype(np.float32)[:, None]
        share = ((trees[np.ix_(y0, x0)] * (1 - tx) + trees[np.ix_(y0, x0 + 1)] * tx) * (1 - ty)
                 + (trees[np.ix_(y0 + 1, x0)] * (1 - tx) + trees[np.ix_(y0 + 1, x0 + 1)] * tx) * ty)
        canopy[ys] = np.where(share > 0.5, CCAP_TREE, 0)
    return canopy if canopy.any() else None


def estimated_canopy(bbox):
    """
    The canopy to estimate trees from where there's no lidar: NOAA C-CAP's 1 m canopy where it has mapped the box,
    else ESA WorldCover's 10 m tree cover. Returns (mask, the comment line's source, its credit), or None where neither
    has trees over the box.
    """
    try:
        canopy = ccap_canopy(bbox)
    except Exception as ex:
        log(f"  couldn't ask the C-CAP canopy service ({ex})")
        canopy = None
    if canopy is not None:
        return canopy, "NOAA C-CAP high resolution (1 m) tree canopy (public domain, U.S. government)", CCAP_CREDIT
    log("  C-CAP's high resolution canopy doesn't cover the box; reading ESA WorldCover's 10 m tree cover")
    canopy = worldcover_canopy(bbox)
    if canopy is None:
        log("  ESA WorldCover has no tree cover over the box")
        return None
    return canopy, "ESA WorldCover 2021 tree cover (10 m, CC BY 4.0)", WORLDCOVER_CREDIT


def default_tree_height(lat, lon):
    """
    A believable height (world units) for a tree of the region's woods, where there's no lidar to measure one: the
    tall conifers west of the Cascades, the pines and firs of the northern Rockies' valleys, the short trees of the
    rest of the dry West, Hawaii's, and the eastern forests' in between. (Alaska's lidar covers its courses; north of
    the Cascades' latitude elsewhere the eastern figure stands.)
    """
    if lon < -150:
        return 15.0   # Hawaii
    if lon < -121 and lat > 42:
        return 25.0
    if lon < -104 and lat > 44:
        return 20.0   # Montana and Idaho: ponderosa pine and Douglas fir
    if -115 < lon < -103 and 31 < lat < 38:
        return 8.0    # the Southwest's pinyon and juniper
    if lon < -100:
        return 12.0
    return 18.0


def place_estimated_trees(canopy, cell_size, height, spacing=7):
    """
    Trees in a canopy mask (rows north to south): the canopy cell farthest inside the canopy in each block of
    spacing x spacing cells, so every patch of canopy gets a tree and woods get one every few world units. Each
    tree's crown reaches to the canopy's edge (at most half the spacing, plus a little to close the woods), and it is
    shorter where its crown is small (the edge of the woods, a lone tree). Heights vary a little, the same way on
    every run. Returns rows (counted from the south, as the lidar's), columns, heights and crown radii.
    """
    mask = canopy == CCAP_TREE
    h, w = mask.shape
    reach = spacing // 2 + 1
    inside = distance_inward(mask, reach + 1) * cell_size
    # A fixed scramble of each cell, to break ties and vary heights: the same on every run and machine.
    yy, xx = np.mgrid[0:h, 0:w].astype(np.uint64)
    mix = yy * np.uint64(0x9E3779B97F4A7C15) ^ xx * np.uint64(0xC2B2AE3D27D4EB4F)
    mix ^= mix >> np.uint64(31)
    mix *= np.uint64(0xBF58476D1CE4E5B9)
    mix ^= mix >> np.uint64(29)
    noise = mix % np.uint64(1000)
    del yy, xx, mix
    score = np.where(mask, inside + noise.astype(np.float32) / 2000.0, -1.0)
    ph, pw = -h % spacing, -w % spacing
    blocks = np.pad(score, ((0, ph), (0, pw)), constant_values=-1.0)
    bh, bw = blocks.shape[0] // spacing, blocks.shape[1] // spacing
    blocks = blocks.reshape(bh, spacing, bw, spacing).transpose(0, 2, 1, 3).reshape(bh, bw, spacing * spacing)
    best = np.argmax(blocks, axis=2)
    found = np.take_along_axis(blocks, best[..., None], axis=2)[..., 0] >= 0
    by, bx = np.nonzero(found)
    r = by * spacing + best[by, bx] // spacing
    c = bx * spacing + best[by, bx] % spacing
    # Two blocks' trees can come out side by side across their border: keep the one deeper in the canopy.
    order = np.argsort(-inside[r, c], kind="stable")
    r, c = r[order], c[order]
    taken, keep = {}, []
    near = 0.6 * spacing
    for i in range(r.size):
        g = (int(r[i] // spacing), int(c[i] // spacing))
        if any((r[j] - r[i]) ** 2 + (c[j] - c[i]) ** 2 < near * near
               for oy in (-1, 0, 1) for ox in (-1, 0, 1) for j in taken.get((g[0] + oy, g[1] + ox), ())):
            continue
        taken.setdefault(g, []).append(i)
        keep.append(i)
    keep = np.array(keep, int)
    r, c = r[keep], c[keep]
    crown = np.clip(inside[r, c] + 0.5 * cell_size, 1.5, reach * cell_size).astype(np.float64)
    # (Another part of the scramble than the one that chose the cell, which favors high values.)
    vary = 0.85 + 0.3 * (((r.astype(np.int64) * 7919 + c.astype(np.int64) * 104729) % 1009) / 1009.0)
    heights = height * (0.55 + 0.45 * crown / (reach * cell_size)) * vary
    return (h - 1 - r), c, heights, crown


def write_estimated_csv(path, bbox, rows, cols, heights, radii, number, size, height, args, source, credit):
    w, s, e, n = bbox
    hh, ww = dem_grid(bbox)[::-1]
    lat = s + (rows + 0.5) * (n - s) / hh
    lon = w + (cols + 0.5) * (e - w) / ww
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    with gzip.open(path, "wt", encoding="utf-8", newline="\n") as f:
        f.write(f"# Trees estimated from {source}. Credit: {credit}.\n")
        f.write(f"# estimated: no lidar covers the box, so positions are spread over the canopy's outline and heights come from a regional "
                f"default of {height:.0f} world units, not measured. Made by tools/fetch-canopy.py --ccap: box {args.bbox}.\n")
        f.write("# crown_m = crown radius; trees with the same cluster touch; kind: single, group (2-5), dense (6+).\n")
        f.write("lat,lon,height_m,crown_m,cluster,kind\n")
        for i in np.argsort(number, kind="stable"):
            f.write(f"{lat[i]:.7f},{lon[i]:.7f},{heights[i]:.1f},{radii[i]:.1f},{number[i]},{kind_of(size[i])}\n")


def fill_gap(survey, grid, bbox, args):
    """
    Trees estimated from C-CAP's canopy over the part of the box the survey has no points in (a NOAA set that stops
    at an airport's fence, a 3DEP one that ends mid-course), so those holes aren't left bare; None where the survey
    covers nearly all the box, C-CAP has no canopy there, or it can't be asked. See `write_csv` for what it returns.
    """
    shape = (grid.rows, grid.cols)
    measured = (np.isfinite(grid.top) | (grid.ground_count > 0)).reshape(shape).astype(np.float32)
    measured = max_filter(measured, 3)
    width, height = dem_grid(bbox)
    w, s, e, n = bbox
    covered = lidar_ground_onto(survey, grid, measured, np.ones(shape, bool), w, s, e, n, width, height) > 0.5
    if covered.mean() > 0.98:
        return None
    log(f"The survey has points over {100 * covered.mean():.0f}% of the box; asking NOAA C-CAP's 1 m canopy (or ESA WorldCover) for the rest")
    try:
        found = estimated_canopy(bbox)
    except Exception as ex:
        log(f"  couldn't read the canopy ({ex})")
        return None
    if found is None:
        return None
    canopy, source, credit = found
    canopy = np.where(covered, 0, canopy)
    if not (canopy == CCAP_TREE).any():
        return None
    tree_height = args.tree_height or default_tree_height((s + n) / 2, (w + e) / 2)
    rows, cols, heights, radii = place_estimated_trees(canopy, 1.0, tree_height)
    number, size = clusters(rows, cols, radii, 1.0)
    lat = s + (rows + 0.5) * (n - s) / height
    lon = w + (cols + 0.5) * (e - w) / width
    log(f"  {rows.size:,} trees estimated there, {tree_height:.0f} world units tall in the woods (a regional default)")
    return lat, lon, heights, radii, number, size, tree_height, source, credit


def estimated_trees(bbox, args):
    """
    Writes --out from C-CAP's canopy, or ESA WorldCover's tree cover where C-CAP hasn't mapped the box; False (and
    nothing written) where neither has trees over it.
    """
    log("Asking NOAA C-CAP's 1 m canopy over the box (no lidar covers it)")
    found = estimated_canopy(bbox)
    if found is None:
        return False
    canopy, source, credit = found
    w, s, e, n = bbox
    height = args.tree_height or default_tree_height((s + n) / 2, (w + e) / 2)
    log(f"  {100 * np.mean(canopy == CCAP_TREE):.0f}% tree canopy; trees {height:.0f} world units tall in the woods (a regional default)")
    rows, cols, heights, radii = place_estimated_trees(canopy, 1.0, height)
    number, size = clusters(rows, cols, radii, 1.0)
    write_estimated_csv(args.out, bbox, rows, cols, heights, radii, number, size, height, args, source, credit)
    kinds = {kd: int(sum(1 for c in size if kind_of(c) == kd)) for kd in ("single", "group", "dense")}
    log(f"{rows.size:,} estimated trees: {kinds['single']:,} single, {kinds['group']:,} in groups of 2-5, {kinds['dense']:,} in dense woods")
    log(f"-> {os.path.abspath(args.out)} ({os.path.getsize(args.out) / 1e6:.1f} MB)")
    return True


# ---- the run ---------------------------------------------------------------------------------

def read_survey(survey, bbox, args):
    """
    Downloads the survey's points over the box and grids them: (survey, box in its frame, its scale, grid), or None
    where it has (almost) no ground returns classified there, so no canopy height can be measured from it.
    """
    w, s, e, n = bbox
    lat0 = (s + n) / 2
    k = survey.crs.scale(lat0)
    # The box in the set's frame: round its corners and edge midpoints (UTM turns a latitude/longitude box a little).
    xs, ys = survey.crs.forward(np.array([w, e, w, e, (w + e) / 2, (w + e) / 2, w, e]), np.array([s, s, n, n, s, n, lat0, lat0]))
    box = (float(np.min(xs)), float(np.min(ys)), float(np.max(xs)), float(np.max(ys)))
    area = (box[2] - box[0]) * (box[3] - box[1]) * k * k

    log("Reading the point index")
    nodes = overlapping_nodes(survey, box)
    depth = choose_depth(nodes, area, args.density)
    nodes = [node for node in nodes if node[1] <= depth]
    # About 12 bytes a point compressed (measured on USGS EPT data); nodes come whole, edges and all.
    log(f"Downloading {len(nodes)} nodes (to depth {depth}) for {area / 1e6:.1f} km2, about "
        f"{sum(c for _, _, c, _ in nodes) * 12 / 1e6:.0f} MB (cached in {args.cache})")
    paths = download_nodes(survey, nodes, os.path.join(args.cache, survey.name))

    grid = Grid(box, k, args.cell_size)
    log(f"Gridding into {grid.cols} x {grid.rows} cells of {args.cell_size} world units")
    jobs = [(path, box, grid.k, args.cell_size, grid.cols, grid.rows) for path in paths]
    # (In the files' order, so the sums come out the same on every run.)
    with concurrent.futures.ProcessPoolExecutor(min(len(jobs), os.cpu_count() or 4, 16) or 1) as pool:
        for i, summary in enumerate(pool.map(summarize, jobs, chunksize=4)):
            grid.add(summary)
            if (i + 1) % 100 == 0:
                log(f"  {i + 1}/{len(paths)} nodes")
    if np.mean(grid.ground_count > 0) < 0.02:
        return None
    return survey, box, k, grid


def main():
    p = argparse.ArgumentParser(description="Tree positions, heights and crowns (and the ground) from USGS 3DEP or NOAA coastal lidar.")
    p.add_argument("--bbox", default="-87.335,34.415,-87.298,34.442", help="west,south,east,north (degrees)")
    p.add_argument("--out", default=os.path.join(os.path.dirname(__file__), "..", "src", "GrimesGolf.Godot", "courses", "deer-run", "trees.csv.gz"))
    p.add_argument("--project", default="", help="EPT survey name, or noaa-<id> for a NOAA set (default: chosen as above)")
    p.add_argument("--cell-size", type=float, default=1.0, help="canopy grid cell size")
    p.add_argument("--density", type=float, default=6.0, help="lidar points per square world unit to download")
    p.add_argument("--min-height", type=float, default=4.0, help="shortest tree counted (world units)")
    p.add_argument("--max-height", type=float, default=50.0, help="tallest believable tree (world units)")
    p.add_argument("--cache", default=DEFAULT_CACHE)
    p.add_argument("--index-cache", default=INDEX_CACHE, help="where the lists of surveys are kept")
    p.add_argument("--newer-by", type=int, default=6, help="years newer NOAA's survey must be to be taken over 3DEP's")
    p.add_argument("--no-noaa", action="store_true", help="3DEP's lidar only")
    p.add_argument("--ground-out", default="", help="also keep the survey's ground here (.npz) if the elevation service's is coarse")
    p.add_argument("--ground-always", action="store_true", help="keep the ground whatever the service has")
    p.add_argument("--coarse-dem", type=float, default=3.0, help="cells over this many world units are coarse")
    p.add_argument("--check-dem", action="store_true", help="only say how fine the elevation service's data over --bbox is")
    p.add_argument("--list", action="store_true", help="only list the surveys over --bbox and say which would be used")
    p.add_argument("--merge-ground", default="", help="put this ground (.npz from --ground-out) into --dem")
    p.add_argument("--dem", default="", help="the ground.dem --merge-ground changes")
    p.add_argument("--ccap", action="store_true", help="estimate the trees from NOAA C-CAP's 1 m canopy (ESA WorldCover's 10 m tree cover where C-CAP has none), not lidar")
    p.add_argument("--ccap-fallback", action="store_true", help="estimate them so (C-CAP, else WorldCover) where no lidar covers the box")
    p.add_argument("--no-gap-fill", action="store_true", help="leave the part of the box the survey has no points in without trees")
    p.add_argument("--tree-height", type=float, default=0.0, help="height of estimated trees in the woods (default: the region's)")
    p.add_argument("--print-bbox", default="", help="only print the box of this ground.dem (west,south,east,north)")
    p.add_argument("--preview", action="store_true", help="also write a PNG of the canopy and trees next to --out")
    args = p.parse_args()

    if args.print_bbox:
        _, west, south, east, north, _ = read_dem(args.print_bbox)
        print(f"{west!r},{south!r},{east!r},{north!r}")
        return
    if args.merge_ground:
        log(merge_ground(args.merge_ground, args.dem))
        return
    w, s, e, n = (float(v) for v in args.bbox.split(","))
    if args.check_dem:
        coarse, summary = dem_is_coarse((w, s, e, n), args.coarse_dem)
        log(f"{'coarse' if coarse else 'fine'}: {summary}")
        return

    if args.ccap:
        if not estimated_trees((w, s, e, n), args):
            sys.exit("Neither NOAA C-CAP's high resolution canopy nor ESA WorldCover has trees over that box.")
        return
    log("Finding the lidar surveys over the box (The National Map" + ("" if args.no_noaa else ", NOAA Digital Coast") + ")")
    found = want_ground = None
    tried = []
    while found is None:
        try:
            survey = pick_survey((w, s, e, n), args.project, args.index_cache, args.newer_by, noaa=not args.no_noaa, skip=tried)
        except SystemExit as no_lidar:
            # Without lidar, trees placed over C-CAP's 1 m canopy (or WorldCover's 10 m) are still better than the game's planted ones.
            if not args.ccap_fallback or args.list or not isinstance(no_lidar.code, str):
                raise
            log(no_lidar.code)
            if not estimated_trees((w, s, e, n), args):
                raise
            return
        log(f"Survey: {survey.describe()}, {survey.meta['points']:,} points in all")
        if args.list:
            return
        if want_ground is None:
            want_ground = bool(args.ground_out)
            if want_ground and not args.ground_always:
                try:
                    coarse, summary = dem_is_coarse((w, s, e, n), args.coarse_dem)
                except Exception as ex:
                    coarse, summary = False, f"couldn't ask the elevation service ({ex})"
                log(f"Elevation service over the box: {summary}; " + ("the ground will come from the lidar" if coarse else "its ground is kept"))
                want_ground = coarse
        found = read_survey(survey, (w, s, e, n), args)
        if found is None:
            # (Some sets have their ground unclassified over parts of a state; an older or NOAA one often has it.)
            message = f"{survey.name} has (almost) no ground returns classified over the box, so its trees can't be measured"
            if args.project:
                sys.exit(message + ".")
            log(message + "; trying the next survey")
            tried.append(survey.name)
    survey, box, k, grid = found
    chm, ground, near = grid.canopy_height()

    if want_ground:
        width, height = dem_grid((w, s, e, n))
        z = lidar_ground_onto(survey, grid, ground, near, w, s, e, n, width, height)
        os.makedirs(os.path.dirname(os.path.abspath(args.ground_out)), exist_ok=True)
        np.savez_compressed(args.ground_out, z=z, box=np.array([w, s, e, n]), survey=np.array(survey.name), credit=np.array(survey.credit))
        log(f"Ground from the lidar in {100 * np.mean(~np.isnan(z)):.0f}% of {width} x {height} cells -> {os.path.abspath(args.ground_out)}")

    log("Finding the trees")
    chm = despike(chm, (np.isfinite(grid.top) | (grid.ground_count > 0)).reshape(chm.shape))
    rows, cols, heights = find_tops(chm, args.cell_size, args.min_height, args.max_height)
    # Only those inside the latitude/longitude box (the set's frame can hold a little more round it).
    lon, lat = survey.crs.inverse(box[0] + (cols + 0.5) * args.cell_size / k, box[1] + (rows + 0.5) * args.cell_size / k)
    keep = (lon >= w) & (lon <= e) & (lat >= s) & (lat <= n)
    rows, cols, heights = rows[keep], cols[keep], heights[keep]
    radii = crown_radii(chm, rows, cols, heights, args.cell_size)
    number, size = clusters(rows, cols, radii, args.cell_size)
    gap = fill_gap(survey, grid, (w, s, e, n), args) if not args.no_gap_fill else None
    write_csv(args.out, survey, grid, rows, cols, heights, radii, number, size, args, gap)
    kinds = {kd: int(sum(1 for c in size if kind_of(c) == kd)) for kd in ("single", "group", "dense")}
    spread = (f"heights {np.percentile(heights, 10) * 3.28084:.0f}-{np.percentile(heights, 90) * 3.28084:.0f} ft (10th-90th percentile)"
              if heights.size else "no trees")
    log(f"{rows.size:,} trees{' from the lidar' if gap else ''}: {kinds['single']:,} single, {kinds['group']:,} in groups of 2-5, {kinds['dense']:,} in dense woods; {spread}")
    log(f"-> {os.path.abspath(args.out)} ({os.path.getsize(args.out) / 1e6:.1f} MB)")
    if args.preview:
        # Beside the cached lidar, not the output: it's big, and only for checking by eye.
        name = os.path.basename(re.sub(r"(\.csv)?(\.gz)?$", "", args.out))
        png = os.path.join(args.cache, f"{name}-preview.png")
        write_preview(png, chm, rows, cols, radii, size, args.cell_size)
        log(f"-> {os.path.abspath(png)}")


if __name__ == "__main__":
    main()


