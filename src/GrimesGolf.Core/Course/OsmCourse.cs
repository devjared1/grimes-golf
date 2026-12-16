using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace GrimesGolf.Core.Course;

/// <summary>
/// Builds a <see cref="Course"/> from OpenStreetMap data (an .osm XML file, e.g. from <c>tools/fetch-osm-course.ps1</c>).
/// Uses golf=hole lines (ref, par, name), golf=tee/green/fairway/bunker, water hazards and natural=water, ditches and
/// streams, golf=cartpath (or paths tagged golf_cart=yes), woods, and the leisure=golf_course outline as the out-of-bounds line. Coordinates are projected to world units around the
/// course center: X north, Z east.
/// Holes without a mapped fairway get one generated along the hole line. Duplicate or missing hole numbers are
/// repaired by routing (the next hole's tee is the one nearest the previous green). What was fixed or generated is
/// listed in <see cref="Course.Notes"/>.
/// </summary>
public static class OsmCourse
{
    public const string Credit = "Course map © OpenStreetMap contributors (ODbL)";

    /// <summary>Width of generated fairways (35 yd), and of the apron generated in front of par-3 greens.</summary>
    public const double FairwayWidth = 32, ApronWidth = 24;
    /// <summary>Generated fairways start this far from the tee on par 4s and 5s (about 100 yd).</summary>
    public const double FairwayStart = 90;
    /// <summary>Width of a cart path mapped as a line without a width tag (wu).</summary>
    public const double CartPathWidth = 2.5;

    /// <summary>
    /// The widest a waterway mapped as a line is drawn (wu). Anything wider is mapped as an area; a wider tag is a slip
    /// (feet for meters, say) that would flood the holes either side.
    /// </summary>
    public const double MaxWaterwayWidth = 30;

    private const double EarthRadius = 6371008.8;
    /// <summary>How far the modeled ground extends past the course (beyond it the ground continues flat).</summary>
    private const double TerrainMargin = 200;
    /// <summary>How far past the course surveyed trees are kept (inside the modeled ground).</summary>
    private const double TreeMargin = 150;
    /// <summary>How far past the course's holes and outline its buildings are kept (as its other features are: their boxes reaching into it).</summary>
    public const double BuildingMargin = 150;

    private sealed record Way(long Id, List<long> Nodes, Dictionary<string, string> Tags)
    {
        public bool Closed => Nodes.Count >= 4 && Nodes[0] == Nodes[^1];
        public string? Tag(string k) => Tags.GetValueOrDefault(k);
    }

    private sealed record Relation(long Id, List<(long Ref, string Role)> Members, Dictionary<string, string> Tags);

    private sealed record HoleLine(long WayId, int? Ref, int? Par, string Name, List<P2> Route, string Course = "");

    /// <param name="trees">Surveyed trees (any that are far outside the course are left out).</param>
    /// <param name="part">
    /// Which of the map's 18-hole courses to play, from 1, where its holes make more than one
    /// (<see cref="Course.Layouts"/>); 0 plays the map's holes as one course.
    /// </param>
    public static Course Load(Stream osm, string? name = null, ElevationGrid? elevation = null, IReadOnlyList<TreeSurvey.Tree>? trees = null, int part = 0) =>
        Load(osm, name, elevation, shapeWater: true, trees, part);

    /// <param name="shapeWater">False leaves ponds as the elevation data has them (tests check the map against them).</param>
    /// <param name="levelTees">False leaves the tees as the elevation data has them (the course tool compares the two).</param>
    /// <param name="fixes">The course's hand-made corrections to its holes' order and pars (<see cref="HoleFixes"/>), if any.</param>
    /// <param name="landmarks">The course's landmarks (JSON), for the footbridges they name: those are kept, where other footpaths aren't.</param>
    internal static Course Load(Stream osm, string? name, ElevationGrid? elevation, bool shapeWater, IReadOnlyList<TreeSurvey.Tree>? survey, int part = 0,
                                bool levelTees = true, HoleFixes? fixes = null, string? landmarks = null)
    {
        XDocument doc;
        using (var reader = XmlReader.Create(osm, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
            doc = XDocument.Load(reader);
        var root = doc.Root ?? throw new InvalidDataException("Empty OSM file.");

        var nodes = new Dictionary<long, (double Lat, double Lon)>();
        foreach (var n in root.Elements("node"))
            nodes[Long(n, "id")] = (Dbl(n, "lat"), Dbl(n, "lon"));
        var ways = root.Elements("way").Select(w => new Way(
                Long(w, "id"),
                w.Elements("nd").Select(nd => Long(nd, "ref")).Where(nodes.ContainsKey).ToList(),
                Tags(w)))
            .ToDictionary(w => w.Id);
        var relations = root.Elements("relation").Select(r => new Relation(
                Long(r, "id"),
                r.Elements("member").Where(m => (string?)m.Attribute("type") == "way")
                    .Select(m => (Long(m, "ref"), (string?)m.Attribute("role") ?? "")).ToList(),
                Tags(r)))
            .ToList();

        // Areas: closed ways, plus the outer rings of multipolygon relations (their inner rings are kept beside them:
        // for water, they're its islands).
        var areas = new List<(Dictionary<string, string> Tags, List<long> Ring)>();
        var innerRings = new Dictionary<List<long>, List<List<long>>>(ReferenceEqualityComparer.Instance);
        foreach (var w in ways.Values.Where(w => w.Closed)) areas.Add((w.Tags, w.Nodes));
        foreach (var r in relations.Where(r => r.Tags.GetValueOrDefault("type") == "multipolygon"))
        {
            IEnumerable<List<long>> Members(Func<string, bool> role) =>
                r.Members.Where(m => role(m.Role)).Select(m => ways.GetValueOrDefault(m.Ref)).OfType<Way>().Select(w => w.Nodes);
            var inner = AssembleRings(Members(role => role == "inner"));
            foreach (var ring in AssembleRings(Members(role => role is "outer" or "")))
            {
                areas.Add((r.Tags, ring));
                if (inner.Count > 0) innerRings[ring] = inner;
            }
        }

        var holeWays = ways.Values.Where(w => w.Tag("golf") == "hole" && w.Nodes.Count >= 2).ToList();
        if (holeWays.Count == 0) throw new InvalidDataException("No golf=hole lines in the OSM data.");

        // The course outline (the named one, else the largest) and the projection origin at its center.
        var outlines = areas.Where(a => a.Tags.GetValueOrDefault("leisure") == "golf_course").ToList();
        if (name != null && outlines.Any(a => Named(a.Tags, name)))
            outlines = outlines.Where(a => Named(a.Tags, name)).ToList();
        var originNodes = (outlines.Count > 0 ? outlines.SelectMany(a => a.Ring) : holeWays.SelectMany(w => w.Nodes)).Select(id => nodes[id]).ToList();
        double lat0 = (originNodes.Min(n => n.Lat) + originNodes.Max(n => n.Lat)) / 2;
        double lon0 = (originNodes.Min(n => n.Lon) + originNodes.Max(n => n.Lon)) / 2;
        double k = Math.PI / 180 * EarthRadius, kLon = k * Math.Cos(lat0 * Math.PI / 180);
        P2 Project(long id) => new((nodes[id].Lat - lat0) * k, (nodes[id].Lon - lon0) * kLon);
        Polygon Poly(List<long> ring) => new(ring.Take(ring.Count - 1).Select(Project).ToList());

        var notes = new List<string>();
        var lines = holeWays.Select(w => new HoleLine(
            w.Id, HoleNumber(w.Tag("ref")), Int(w.Tag("par")), w.Tag("name") ?? "", w.Nodes.Select(Project).ToList(),
            w.Tag("golf:course:name") ?? w.Tag("golf:course") ?? w.Tag("course") ?? "")).ToList();

        var boundary = outlines.Select(a => Poly(a.Ring)).Where(p => p.Points.Count >= 3).ToList();
        // Courses often sit side by side, and a box round one catches its neighbors' holes: only the named course's count.
        if (name != null && boundary.Count > 0 && outlines.Any(a => Named(a.Tags, name)))
        {
            bool Inside(HoleLine l) => l.Route.Count(p => boundary.Any(b => b.Contains(p))) * 2 >= l.Route.Count;
            var ours = lines.Where(Inside).ToList();
            if (ours.Count > 0 && ours.Count < lines.Count)
            {
                notes.Add($"Left out {lines.Count - ours.Count} hole lines outside the outline of {name} (a neighboring course's).");
                lines = ours;
            }
        }
        var extent = Bounds.Of(lines.SelectMany(l => l.Route));
        if (boundary.Count > 0) extent = boundary.Aggregate(extent, (e, p) => e.Union(p.Box));
        var near = extent.Expand(150);   // (BuildingMargin: buildings.json's are kept as near)
        bool Near(Polygon p) => p.Box.Max.X >= near.Min.X && p.Box.Min.X <= near.Max.X && p.Box.Max.Z >= near.Min.Z && p.Box.Min.Z <= near.Max.Z;

        List<Polygon> AreasWhere(Func<Dictionary<string, string>, bool> pick) =>
            areas.Where(a => pick(a.Tags)).Select(a => Poly(a.Ring)).Where(p => p.Points.Count >= 3 && Near(p)).ToList();
        // Mown areas and bunkers have soft, curved edges: the mapped outlines' corners are rounded off.
        List<Polygon> Mown(string golf) => AreasWhere(t => t.GetValueOrDefault("golf") == golf).Select(p => p.Rounded()).ToList();
        var greens = Mown("green");
        var tees = Mown("tee");
        var bunkers = Mown("bunker");
        var mappedFairways = Mown("fairway");
        // Water keeps its islands: each of a relation's inner rings is cut out of the outer ring it lies in.
        var water = areas
            .Where(a => a.Tags.GetValueOrDefault("golf") is "water_hazard" or "lateral_water_hazard" || a.Tags.GetValueOrDefault("natural") == "water")
            .Select(a =>
            {
                var outer = Poly(a.Ring);
                if (outer.Points.Count < 3 || !innerRings.TryGetValue(a.Ring, out var inner)) return outer;
                var islands = inner.Select(Poly).Where(i => i.Points.Count >= 3 && outer.Contains(i.Points[0])).ToList();
                return islands.Count == 0 ? outer : outer with { Holes = islands };
            })
            .Where(p => p.Points.Count >= 3 && Near(p))
            // A green, tee or bunker drawn on the water with no island mapped under it is one all the same.
            .Select(p =>
            {
                var built = greens.Concat(tees).Concat(bunkers).Where(b => p.Contains(b.Centroid)).ToList();
                return built.Count == 0 ? p : p with { Holes = p.Holes.Concat(built).ToList() };
            })
            .ToList();
        // The grass a course maps besides its fairways (for a desert course, where the grass ends: see Hole.Turf). A
        // few patches of it aren't the course's grass mapped; most courses map none.
        var turf = AreasWhere(t => t.GetValueOrDefault("golf") == "rough" || t.GetValueOrDefault("landuse") == "grass");
        if (turf.Count < MappedTurfAtLeast) turf.Clear();
        // Ground the map marks as something other than grass, and golf has no word for: sand that isn't a bunker
        // (dunes, beaches, washes, waste areas) and marsh. Each keeps the clearings mapped inside it.
        static NativeGround? NativeKind(Dictionary<string, string> t) => t.ContainsKey("golf") ? null : t.GetValueOrDefault("natural") switch
        {
            "sand" or "beach" or "dune" => NativeGround.Sand,
            "wetland" when t.GetValueOrDefault("wetland") is not ("swamp" or "mangrove") => NativeGround.Marsh,
            _ => null,
        };
        var native = areas
            .Where(a => NativeKind(a.Tags) != null)
            .Select(a =>
            {
                var outer = Poly(a.Ring);
                if (outer.Points.Count >= 3 && innerRings.TryGetValue(a.Ring, out var inner))
                    outer = outer with { Holes = inner.Select(Poly).Where(i => i.Points.Count >= 3 && outer.Contains(i.Points[0])).ToList() };
                return new NativeArea(NativeKind(a.Tags)!.Value, outer);
            })
            .Where(n => n.Shape is Polygon { Points.Count: >= 3 } p && Near(p))
            .ToList();
        var woods = AreasWhere(t => t.GetValueOrDefault("natural") == "wood" || t.GetValueOrDefault("landuse") == "forest");
        // Buildings (scenery only): the clubhouse and its like, not sheds too small to make out.
        var buildings = AreasWhere(t => t.GetValueOrDefault("building") is { } kind && kind != "no")
            .Where(p => (p.Box.Max.X - p.Box.Min.X) * (p.Box.Max.Z - p.Box.Min.Z) >= 20).Select(p => new CourseBuilding(p)).ToList();

        // Ditches and streams mapped as lines are water too, as wide as tagged.
        var waterLines = ways.Values
            .Where(w => !w.Closed && w.Nodes.Count >= 2 && w.Tag("waterway") is "ditch" or "drain" or "stream" or "river" or "canal")
            .Select(w => new Strip(w.Nodes.Select(Project).ToList(), WaterwayWidth(w)))
            .Where(s => s.Box.Max.X >= near.Min.X && s.Box.Min.X <= near.Max.X && s.Box.Max.Z >= near.Min.Z && s.Box.Min.Z <= near.Max.Z)
            .ToList();
        var allWater = water.Cast<Shape>().Concat(waterLines).ToList();

        // Cart paths: lines as wide as tagged (about 3 yd if not), or mapped as areas (area=yes). Bridges carry them over water.
        bool NearBox(Bounds b) => b.Max.X >= near.Min.X && b.Min.X <= near.Max.X && b.Max.Z >= near.Min.Z && b.Min.Z <= near.Max.Z;
        // (Other footpaths are left out, but for a bridge the course's landmarks name as a stone one: the Swilcan Bridge is a footbridge.)
        var named = CourseLandmarks.Parse(landmarks, new GeoFrame(lat0, lon0, k, kLon));
        var pathLines = ways.Values
            .Where(w => w.Nodes.Count >= 2 && !(w.Closed && w.Tag("area") == "yes"))
            .Where(w => IsCartPath(w.Tags) || named.StoneBridges.Count > 0 && IsFootbridge(w.Tags))
            .Select(w => (Way: w, Shape: (Shape)new Strip(w.Nodes.Select(Project).ToList(), TaggedWidth(w) ?? CartPathWidth)))
            .Where(x => NearBox(x.Shape.Box) && (IsCartPath(x.Way.Tags) || named.IsStoneBridge(x.Shape)))
            .ToList();
        var cartPaths = pathLines.Select(x => x.Shape)
            .Concat(AreasWhere(t => IsCartPath(t) && t.GetValueOrDefault("area") == "yes"))
            .ToList();
        var bridges = pathLines.Where(x => x.Way.Tag("bridge") is { } b && b != "no").Select(x => x.Shape).ToList();

        // Hole lines run tee to green; flip any drawn the other way.
        lines = lines.Select(l =>
        {
            if (!DrawnBackwards(l.Route, greens, tees)) return l;
            notes.Add($"Hole line {l.WayId} was drawn green-to-tee; reversed.");
            return l with { Route = Enumerable.Reverse(l.Route).ToList() };
        }).ToList();

        // Two courses mapped as one (36 holes or more): one of them is played, with the other's holes still on the ground.
        var layouts = Layouts(lines, name);
        if (part != 0)
        {
            if (part < 1 || part > layouts.Count)
                throw new InvalidDataException(layouts.Count == 0 ? $"The map's holes don't split into courses, so there is no course {part} of them."
                                                                  : $"The map's holes make {layouts.Count} courses: there is no course {part}.");
            lines = layouts[part - 1].Lines;
        }

        lines = WithoutSecondCourse(lines, notes);
        var numbered = Renumber(lines, notes);
        // (Where the map's numbers or pars are known to be wrong: course.json's holeFixes.)
        if (fixes != null) numbered = fixes.Apply(numbered, l => l.Par, (l, par) => l with { Par = par }, notes);

        if (boundary.Count == 0)
        {
            const double OutOfBoundsMargin = 60;
            notes.Add($"No golf course outline mapped; out of bounds is {OutOfBoundsMargin * Units.WorldToYards:0} yd outside the holes.");
            var b = extent.Expand(OutOfBoundsMargin);
            boundary.Add(new Polygon(new[] { b.Min, new P2(b.Max.X, b.Min.Z), b.Max, new P2(b.Min.X, b.Max.Z) }));
            extent = b;
        }
        else
        {
            foreach (var (n, l) in numbered)
                if (!boundary.Any(p => p.Contains(l.Route[0])) || !boundary.Any(p => p.Contains(l.Route[^1])))
                    notes.Add($"Hole {n}'s tee or green is outside the mapped course outline (it will play as out of bounds).");
        }

        // Fairways: mapped ones, plus generated strips for holes that have none along their line.
        var fairways = new List<Shape>(mappedFairways);
        var generated = new List<int>();
        foreach (var (n, l) in numbered)
        {
            double len = Length(l.Route);
            bool mapped = new[] { 0.4, 0.6, 0.8 }.Any(f => mappedFairways.Any(fw => fw.Contains(PointAt(l.Route, len * f))));
            if (mapped) continue;
            var green = greens.Where(g => g.DistanceTo(l.Route[^1]) < 25).OrderBy(g => g.DistanceTo(l.Route[^1])).FirstOrDefault();
            double reach = len - 10;
            if (green != null)
                for (double s = 0; s < len; s += 1) if (green.Contains(PointAt(l.Route, s))) { reach = s; break; }
            int par = l.Par ?? GuessPar(len);
            var strip = par <= 3
                ? (reach > 60 ? new Strip(SubPath(l.Route, reach - 30, reach - 4), ApronWidth) : null)
                : new Strip(SubPath(l.Route, Math.Min(FairwayStart, reach * 0.3), reach - 6), FairwayWidth);
            if (strip == null) continue;
            fairways.Add(strip);
            generated.Add(n);
        }
        if (generated.Count > 0)
            notes.Add($"Fairways aren't mapped for {(generated.Count == numbered.Count ? "any hole" : "holes " + string.Join(", ", generated))}; " +
                      $"generated {FairwayWidth * Units.WorldToYards:0}-yd fairways along the hole lines.");

        var holes = numbered.Select(x =>
        {
            var (n, l) = x;
            P2 tee = l.Route[0], pin = l.Route[^1];
            double len = Length(l.Route);
            int par = l.Par ?? GuessPar(len);
            if (l.Par == null) notes.Add($"Hole {n} has no par tagged; using {par} from its length.");

            if (!greens.Any(g => g.Contains(pin)))
            {
                var g = greens.Where(g => g.DistanceTo(pin) < 25).OrderBy(g => g.DistanceTo(pin)).FirstOrDefault();
                if (g != null) { pin = g.Centroid; notes.Add($"Hole {n}'s line ends off the green; pin moved to the green's center."); }
            }

            var aim = AimFor(l.Route, par, pin);

            var route = l.Route.ToList();
            route[0] = tee; route[^1] = pin;
            var frame = Bounds.Of(route.Concat(greens.Where(g => g.Contains(pin)).SelectMany(g => g.Points))).Expand(35);
            return new Hole(n, l.Name, par, tee, pin, aim, fairways, greens, bunkers, allWater, frame)
            {
                Tees = tees, CartPaths = cartPaths, Bridges = bridges, Boundary = boundary, Route = route, Turf = turf, NativeAreas = native,
            };
        }).ToList();

        // Ground heights, in the same frame (and relative to the height at the course origin).
        Terrain? terrain = null;
        if (elevation != null)
        {
            bool covered = new[] { extent.Min, extent.Max }.All(p => elevation.Covers(lat0 + p.X / k, lon0 + p.Z / kLon));
            if (covered) terrain = new Terrain(elevation, lat0, lon0, k, kLon, extent.Expand(TerrainMargin), greens, bunkers, shapeWater ? allWater : null);
            else notes.Add("The elevation data doesn't cover the whole course; playing it flat.");
        }
        // Every tee is built level (see TeeGround), with the ground eased in round it; greens, sand and ponds keep their shape.
        var teePads = TeeGround.Pads(holes);
        // (Of the water, only ponds that lie level: a creek or a ditch is drawn on the ground, and moves with it.)
        if (levelTees) terrain?.LevelTees(teePads, greens.Cast<Shape>().Concat(bunkers).Concat(allWater.Where(w => terrain.WaterLevel(w) != null)).ToList(),
            new HashSet<Shape>(greens, ReferenceEqualityComparer.Instance));

        // Surveyed trees, in the same frame; those far outside the course can't be seen from it.
        List<CourseTree>? trees = null;
        if (survey != null)
        {
            var keep = extent.Expand(TreeMargin);
            // (Nor does one stand in water: the survey sees branches hanging over a pond, and puts a trunk under them.)
            trees = survey.AsParallel().AsOrdered().Select(t => new CourseTree(new P2((t.Lat - lat0) * k, (t.Lon - lon0) * kLon), t.Height, t.Crown, t.Kind, Conifer: t.Conifer))
                .Where(t => keep.Contains(t.At) && !allWater.Any(w => w.Box.Contains(t.At) && w.Contains(t.At)))
                .ToList();
            if (trees.Count == 0) { notes.Add("The tree survey doesn't cover the course; planting trees instead."); trees = null; }
        }

        string courseName = name ?? outlines.Select(a => a.Tags.GetValueOrDefault("name")).FirstOrDefault(n => n != null) ?? "OpenStreetMap course";
        return new Course(courseName, holes)
        {
            SharedLayout = true,
            Layouts = layouts.Select(l => l.Name).ToList(),
            Extent = extent,
            Woods = woods,
            Buildings = buildings,
            Credit = Credit,
            Notes = notes,
            Terrain = terrain,
            Trees = trees,
            TeePads = teePads,
            Frame = new GeoFrame(lat0, lon0, k, kLon),
        };
    }

    /// <summary>
    /// The 18-hole courses a map's hole lines make, where it has 36 or more (a club with two courses or more, mapped
    /// under one outline); none if they are one course, or don't make two whole ones. Two ways of numbering are known:
    /// <list type="bullet">
    /// <item>1 to 36 (or 54…), each number once: every 18 in turn is a course, numbered from 1. What's left over
    /// at the end is a course too if it's nine holes or more.</item>
    /// <item>1 to 18 over again for each course: golfers walk from each green to the next tee, so each course is a
    /// way round from a hole 1 to a hole 18, and together they are the ways round with the least walking between
    /// holes. Where the map says which course a hole is of (see <see cref="CourseOf"/>), a way round keeps to one
    /// course. Lines that are in no whole way round (a par-3 course, a practice hole numbered 19) are in none.</item>
    /// </list>
    /// A course is named as the map names it, where its holes say; "Course 2" or "Holes 19-36" where they don't.
    /// </summary>
    private static List<(string Name, List<HoleLine> Lines)> Layouts(List<HoleLine> lines, string? club = null)
    {
        var none = new List<(string, List<HoleLine>)>();
        if (lines.Count < 36) return none;
        var byRef = lines.Where(l => l.Ref is >= 1).GroupBy(l => l.Ref!.Value).ToDictionary(g => g.Key, g => g.OrderBy(l => l.WayId).ToList());
        var courseOf = CourseOf(lines);
        string Key(HoleLine l) => courseOf.TryGetValue(l.WayId, out var c) ? c.ToLowerInvariant() : "";

        var courses = new List<List<HoleLine>>();
        var fallback = new List<string>();
        if (byRef.Count == lines.Count && byRef.Keys.Max() == lines.Count)
        {
            for (int from = 1; from <= lines.Count; from += 18)
            {
                int to = Math.Min(from + 17, lines.Count), before = from - 1;
                if (to - before < 9) break;   // (a few odd holes at the end: practice ones, most likely)
                courses.Add(Enumerable.Range(from, to - before).Select(n => byRef[n][0] with { Ref = n - before }).ToList());
                fallback.Add($"Holes {from}-{to}");
            }
        }
        else
        {
            // Ways round: each hole 1 starts one, and each is carried on from hole to hole. Which of the next number's
            // lines follows which of this number's is the pairing with the least walking in all, and since that can be
            // chosen for every pair of numbers apart from the others, the whole is the least walking there can be.
            // Going from a hole of one named course to a hole of another counts as a walk nobody would make.
            if (!byRef.TryGetValue(1, out var starts) || starts.Count < 2 || starts.Count > MaxCoursesInAMap) return none;
            var rounds = starts.Select(l => new List<HoleLine> { l }).ToList();
            for (int n = 2; n <= 18; n++)
            {
                if (!byRef.TryGetValue(n, out var next) || next.Count > MaxCoursesInAMap) return none;
                var going = rounds.Where(r => r.Count == n - 1).ToList();
                var named = going.Select(r => r.Select(Key).FirstOrDefault(k => k != "") ?? "").ToList();
                var follows = LeastWalking(going.Select(r => r[^1]).ToList(), next,
                    (i, j) => named[i] == Key(next[j]) ? 0 : named[i] == "" || Key(next[j]) == "" ? UnnamedHole : AnotherCourse);
                for (int i = 0; i < going.Count; i++)
                    if (follows[i] >= 0) going[i].Add(next[follows[i]]);
            }
            // (A way round that had to cross from one named course to another isn't a course.)
            courses = rounds.Where(r => r.Count == 18 && r.Select(Key).Where(k => k != "").Distinct().Count() <= 1).ToList();
            fallback = courses.Select((_, i) => $"Course {i + 1}").ToList();
        }
        if (courses.Count < 2) return none;

        // Its name: the one its holes agree on, without the club's name in front, unless two courses would share it.
        var names = courses.Select((c, i) =>
        {
            var said = c.Where(l => Key(l) != "").Select(l => courseOf[l.WayId]).ToList();
            if (said.Count < 3 || said.Select(s => s.ToLowerInvariant()).Distinct().Count() > 1) return fallback[i];
            string name = said.GroupBy(s => s).OrderByDescending(g => g.Count()).First().Key;
            if (!string.IsNullOrWhiteSpace(club) && name.Length > club.Length && name.StartsWith(club, StringComparison.OrdinalIgnoreCase))
                name = name[club.Length..];
            name = name.Trim(' ', '-', '(', ')', ':', ',');
            if (name.Length == 0) return fallback[i];
            return name == name.ToLowerInvariant() ? char.ToUpperInvariant(name[0]) + name[1..] : name;
        }).ToList();
        for (int i = 0; i < names.Count; i++)
            if (names.Count(n => string.Equals(n, names[i], StringComparison.OrdinalIgnoreCase)) > 1) names[i] = fallback[i];
        return courses.Select((c, i) => (names[i], c)).ToList();
    }

    /// <summary>
    /// Added to the walk between a named course's hole and one the map names no course for: a nine-hole short course
    /// whose holes are all named shouldn't carry on round the back nine of the course beside it, nor that course's front
    /// nine carry on into the short course.
    /// </summary>
    private const double UnnamedHole = 500;

    /// <summary>Added to the walk from a hole of one named course to a hole of another, in world units: further than any course is across.</summary>
    private const double AnotherCourse = 1e7;

    /// <summary>
    /// Which course of the club each hole line is of, by its way's id, where the map says. Mappers say it three ways:
    /// a tag for it (golf:course:name, course), the course's name as the hole's own name on every hole of it
    /// ("Old Macdonald"), or in front of the hole's number ("Pacific Dunes Hole 5", "Stadium 5", "Sand Valley - 5").
    /// A hole's own name ("Gotcha") says nothing.
    /// </summary>
    private static Dictionary<long, string> CourseOf(List<HoleLine> lines)
    {
        static string Tidy(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
        var shared = lines.Where(l => l.Name != "").GroupBy(l => Tidy(l.Name).ToLowerInvariant()).Where(g => g.Count() >= 9).Select(g => g.Key).ToHashSet();
        var found = new Dictionary<long, string>();
        foreach (var l in lines)
        {
            string name = Tidy(l.Name), course = "";
            if (l.Course.Trim() != "") course = Tidy(l.Course);
            else if (shared.Contains(name.ToLowerInvariant())) course = name;
            else if (l.Ref != null)
            {
                var m = System.Text.RegularExpressions.Regex.Match(name, @"^(.*?)[\s\-–:,]*(?:\bhole\b)?[\s#]*(\d+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (m.Success && int.TryParse(m.Groups[2].Value, out int n) && n == l.Ref) course = m.Groups[1].Value.Trim();
            }
            if (course != "") found[l.WayId] = course;
        }
        // (One hole called "Lucky 7" isn't a course: a name counts when a few holes carry it.)
        foreach (var few in found.GroupBy(f => f.Value.ToLowerInvariant()).Where(g => g.Count() < 3).SelectMany(g => g).ToList())
            found.Remove(few.Key);
        return found;
    }

    /// <summary>Fewer mapped areas of rough and grass than this aren't a course's grass mapped.</summary>
    private const int MappedTurfAtLeast = 9;

    /// <summary>More courses than this under one outline isn't a club: it's a map that can't be made sense of this way.</summary>
    private const int MaxCoursesInAMap = 6;

    /// <summary>
    /// Which of <paramref name="to"/> each of <paramref name="from"/> is followed by (-1 = none: there are fewer to go
    /// to), each of <paramref name="to"/> following one at most, with the least walking from green to tee in all.
    /// </summary>
    private static int[] LeastWalking(List<HoleLine> from, List<HoleLine> to, Func<int, int, double>? more = null)
    {
        var best = new int[from.Count];
        var trial = new int[from.Count];
        Array.Fill(best, -1);
        double least = double.MaxValue;
        int pairs = Math.Min(from.Count, to.Count);
        void Try(int i, int paired, double walked)
        {
            if (walked >= least) return;
            if (i == from.Count)
            {
                if (paired == pairs) { least = walked; trial.CopyTo(best, 0); }
                return;
            }
            for (int j = 0; j < to.Count; j++)
            {
                if (Array.IndexOf(trial, j, 0, i) >= 0) continue;
                trial[i] = j;
                Try(i + 1, paired + 1, walked + from[i].Route[^1].DistanceTo(to[j].Route[0]) + (more?.Invoke(i, j) ?? 0));
            }
            if (from.Count - i > pairs - paired) { trial[i] = -1; Try(i + 1, paired, walked); }
        }
        Try(0, 0, 0);
        return best;
    }

    /// <summary>
    /// Sometimes a second course is inside the same outline (a par-3 course at a resort), so with more than 18 lines some
    /// numbers are there twice. Golfers walk from each green to the next tee: starting from the highest number there's
    /// only one of, each duplicate is settled by which line is nearest its neighbor on the way round, and the rest go.
    /// </summary>
    private static List<HoleLine> WithoutSecondCourse(List<HoleLine> lines, List<string> notes)
    {
        if (lines.Count <= 18) return lines;
        var byRef = lines.Where(l => l.Ref != null).GroupBy(l => l.Ref!.Value).ToDictionary(g => g.Key, g => g.ToList());
        var single = byRef.Where(g => g.Value.Count == 1).Select(g => g.Key).ToList();
        if (single.Count == 0 || single.Count == byRef.Count) return lines;

        static double Apart(P2 a, P2 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        var chosen = single.ToDictionary(n => n, n => byRef[n][0]);
        int start = single.Max(), last = byRef.Keys.Max(), first = byRef.Keys.Min();
        var next = chosen[start];
        for (int n = start - 1; n >= first; n--)
        {
            if (!byRef.TryGetValue(n, out var options)) continue;
            next = chosen[n] = options.MinBy(l => Apart(l.Route[^1], next.Route[0]))!;
        }
        var previous = chosen[start];
        for (int n = start + 1; n <= last; n++)
        {
            if (!byRef.TryGetValue(n, out var options)) continue;
            previous = chosen[n] = options.MinBy(l => Apart(previous.Route[^1], l.Route[0]))!;
        }
        var kept = lines.Where(l => l.Ref == null || chosen[l.Ref.Value] == l).ToList();
        notes.Add($"Left out {lines.Count - kept.Count} hole lines with the same numbers as this course's (a second course inside its outline).");
        return kept;
    }

    /// <summary>How near a green or a tee the end of a hole line has to be to be on it (wu).</summary>
    private const double OnItsEnd = 8;

    /// <summary>
    /// Whether a hole line was drawn from its green to its tee. OpenStreetMap has them drawn tee to green and nearly all
    /// are, so one is only taken to be backwards where its own ends say so: it starts on a green, or ends on a tee, and
    /// neither end says otherwise. (The nearest green and tee, however far, don't tell: where a hole's own aren't mapped
    /// they're its neighbors', and a tee is mostly beside the last hole's green, so it would look backwards.)
    /// </summary>
    private static bool DrawnBackwards(IReadOnlyList<P2> route, List<Polygon> greens, List<Polygon> tees)
    {
        static bool On(List<Polygon> set, P2 p) => set.Any(s => s.DistanceTo(p) < OnItsEnd);
        bool asDrawn = On(tees, route[0]) || On(greens, route[^1]);
        return !asDrawn && (On(greens, route[0]) || On(tees, route[^1]));
    }

    /// <summary>
    /// A hole line's number: its ref, or the hole in front of a ref that says the club's course as well ("16 - #2" is
    /// the 16th of Pinehurst's No. 2; the other courses' lines are left out by the outline).
    /// </summary>
    private static int? HoleNumber(string? tag) =>
        Int(tag) ?? (tag != null && System.Text.RegularExpressions.Regex.Match(tag, @"^\s*(\d{1,2})\s*-\s*#\s*\d+\s*$") is { Success: true } m ? Int(m.Groups[1].Value) : null);

    private static List<(int Number, HoleLine Line)> Renumber(List<HoleLine> lines, List<string> notes)
    {
        var result = new Dictionary<int, HoleLine>();
        var loose = new List<HoleLine>();
        foreach (var g in lines.GroupBy(l => l.Ref))
        {
            if (g.Key is int n && n >= 1 && n <= lines.Count && g.Count() == 1) result[n] = g.First();
            else loose.AddRange(g);
        }
        for (int n = 1; n <= lines.Count && loose.Count > 0; n++)
        {
            if (result.ContainsKey(n)) continue;
            var prev = result.GetValueOrDefault(n - 1);
            var pick = prev == null ? loose[0] : loose.OrderBy(l => l.Route[0].DistanceTo(prev.Route[^1])).First();
            loose.Remove(pick);
            result[n] = pick;
            if (pick.Ref == null) notes.Add($"Hole line {pick.WayId} has no number; playing it as hole {n}.");
            else if (pick.Ref != n) notes.Add($"Hole line {pick.WayId} is tagged as hole {pick.Ref} (a duplicate); playing it as hole {n}, which its tee's position fits.");
        }
        return result.OrderBy(kv => kv.Key).Select(kv => (kv.Key, kv.Value)).ToList();
    }

    /// <summary>Joins way node lists end to end into closed rings; pieces that don't close are dropped.</summary>
    private static List<List<long>> AssembleRings(IEnumerable<List<long>> parts)
    {
        var open = parts.Where(p => p.Count >= 2).Select(p => p.ToList()).ToList();
        var rings = new List<List<long>>();
        while (open.Count > 0)
        {
            var ring = open[0];
            open.RemoveAt(0);
            while (ring[0] != ring[^1])
            {
                int i = open.FindIndex(p => p[0] == ring[^1] || p[^1] == ring[^1]);
                if (i < 0) break;
                var next = open[i];
                open.RemoveAt(i);
                if (next[0] != ring[^1]) next.Reverse();
                ring.AddRange(next.Skip(1));
            }
            if (ring.Count >= 4 && ring[0] == ring[^1]) rings.Add(ring);
        }
        return rings;
    }

    /// <summary>
    /// Where a tee shot is aimed on a hole with this line: the pin on a par 3 or a short hole; otherwise the dog-leg
    /// point if it's in driving range, or about 250 yd down the line.
    /// </summary>
    public static P2 AimFor(IReadOnlyList<P2> route, int par, P2 pin)
    {
        double len = Length(route);
        if (par <= 3 || len < 250) return pin;
        if (route.Count > 2 && route[0].DistanceTo(route[1]) is >= 150 and <= 280) return route[1];
        return PointAt(route, Math.Min(230, len - 100));
    }

    public static double Length(IReadOnlyList<P2> route)
    {
        double len = 0;
        for (int i = 1; i < route.Count; i++) len += route[i - 1].DistanceTo(route[i]);
        return len;
    }

    /// <summary>The point <paramref name="s"/> world units along the route (clamped to its ends).</summary>
    public static P2 PointAt(IReadOnlyList<P2> route, double s)
    {
        for (int i = 1; i < route.Count; i++)
        {
            double seg = route[i - 1].DistanceTo(route[i]);
            if (s <= seg) return route[i - 1] + (route[i] - route[i - 1]) * (seg == 0 ? 0 : Math.Max(s, 0) / seg);
            s -= seg;
        }
        return route[^1];
    }

    /// <summary>The part of the route between <paramref name="from"/> and <paramref name="to"/> world units along it.</summary>
    public static List<P2> SubPath(IReadOnlyList<P2> route, double from, double to)
    {
        var pts = new List<P2> { PointAt(route, from) };
        double s = 0;
        for (int i = 1; i < route.Count - 1; i++)
        {
            s += route[i - 1].DistanceTo(route[i]);
            if (s > from && s < to) pts.Add(route[i]);
        }
        pts.Add(PointAt(route, to));
        return pts;
    }

    /// <summary>The tagged width (world units), or a typical one for the kind of waterway.</summary>
    private static double WaterwayWidth(Way w) =>
        Math.Min(TaggedWidth(w) ?? w.Tag("waterway") switch { "stream" => 3, "river" or "canal" => 10, _ => 1.5 }, MaxWaterwayWidth);

    /// <summary>OpenStreetMap's <c>width</c> tag: a number of its own metric units, read as world units (they are the same size).</summary>
    private static double? TaggedWidth(Way w) =>
        double.TryParse(w.Tag("width")?.Replace(" m", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : null;

    /// <summary>golf=cartpath, or a path or track tagged for golf carts.</summary>
    private static bool IsCartPath(Dictionary<string, string> t) =>
        t.GetValueOrDefault("golf") == "cartpath"
        || (t.GetValueOrDefault("golf_cart") is "designated" or "yes" && t.GetValueOrDefault("highway") is "path" or "track" or "service" or "footway");

    private static bool IsFootbridge(Dictionary<string, string> t) =>
        t.GetValueOrDefault("bridge") is { } b && b != "no"
        && (t.GetValueOrDefault("golf") == "path" || t.GetValueOrDefault("highway") is "path" or "footway");

    private static int GuessPar(double units) => units < 230 ? 3 : units < 430 ? 4 : 5;

    private static bool Named(Dictionary<string, string> tags, string name) =>
        tags.GetValueOrDefault("name")?.Contains(name, StringComparison.OrdinalIgnoreCase) == true;

    private static Dictionary<string, string> Tags(XElement e) =>
        e.Elements("tag").GroupBy(t => (string?)t.Attribute("k") ?? "").ToDictionary(g => g.Key, g => (string?)g.First().Attribute("v") ?? "");

    private static long Long(XElement e, string attr) => long.Parse((string?)e.Attribute(attr) ?? "0", CultureInfo.InvariantCulture);
    private static double Dbl(XElement e, string attr) => double.Parse((string?)e.Attribute(attr) ?? "0", CultureInfo.InvariantCulture);
    private static int? Int(string? s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;
}
