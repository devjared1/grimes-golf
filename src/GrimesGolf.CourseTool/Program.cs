using GrimesGolf.Core.Course;

// Checks course folders and gets them ready to publish (used by tools/make-course.ps1 and tools/publish-courses.ps1):
//   check <course folder>
//   split <course folder> <folder of courses> [--same-version]
//   layouts <folder of courses>
//   regions <folder of courses>
//   sea <folder of courses> [course id]
//   needs <course folder>
//   trees-kind <course folder>
//   ambience <out folder>
//   crowd <out folder>
//   publish <out folder> <folder of courses>...
//   merge <out folder> <live catalog.json, or "none"> [id to remove]...
//   anonymize <map.osm> <name in the map> <name to publish it under>
//   scenery <out folder> <live catalog.json, or "none"> <pack id> <version> <platform> <pack file>
//   tees <folder of courses> [course id]...
//   scorecard <course folder> [--id <OpenGolfAPI id>] [--rematch] [--offline] [--match-only] [--report <file.md>]
//   scorecard --all <folder of courses> [--rematch] [--offline] [--match-only] [--report <file.md>]
//   shore <course folder, or folder of courses> [course id]... [--source=auto|cusp|osm|water] [--only-without] [--raise-version]   (Shore.cs)
//   ponds <folder of courses> [course id]... [--tsv <file>] [--fingerprints <file>]   (Ponds.cs)
switch (args)
{
    case ["ponds", var root, .. var rest]:
        return Ponds.Run(root, rest);
    case ["scorecard", .. var rest]:
        return Scorecards.Run(rest);
    case ["shore", var root, .. var rest]:
        return Shore.Run(root, rest.Where(a => !a.StartsWith("--")).ToArray(), rest.FirstOrDefault(a => a.StartsWith("--source="))?["--source=".Length..] ?? "auto",
            raiseVersion: rest.Contains("--raise-version"), onlyWithout: rest.Contains("--only-without"));
    case ["tees", var root, .. var ids]:
        return Tees(root, ids);
    case ["check", var folder]:
        return Check(folder);
    case ["split", var folder, var root, .. var rest] when rest is [] or ["--same-version"]:
        return Split(folder, root, bumpVersion: rest.Length == 0);
    case ["layouts", var root]:
        return Layouts(root);
    case ["regions", var root]:
        return RegionsOf(root);
    case ["sea", var root, .. var rest] when rest.Length <= 1:
        return SeaOf(root, rest.Length == 1 ? rest[0] : null);
    case ["needs", var folder]:
        return Needs(folder);
    case ["trees-kind", var folder]:
        return TreesKind(folder);
    case ["ambience", var outFolder]:
        return AmbienceTo(outFolder);
    case ["crowd", var outFolder]:
        return CrowdTo(outFolder);
    case ["publish", var outFolder, .. var roots] when roots.Length > 0:
        return Publish(outFolder, roots);
    case ["merge", var outFolder, var liveCatalog, .. var remove]:
        return Merge(outFolder, liveCatalog, remove);
    case ["anonymize", var map, var mappedName, var publicName]:
        return Anonymize(map, mappedName, publicName);
    case ["scenery", var outFolder, var liveCatalog, var id, var version, var platform, var packFile]:
        return Scenery(outFolder, liveCatalog, id, version, platform, packFile);
    default:
        Console.Error.WriteLine("Usage: check <course folder>  |  split <course folder> <folder of courses> [--same-version]  |  layouts <folder of courses>  |  regions <folder of courses>  |  sea <folder of courses> [course id]  |  tees <folder of courses> [course id]... [--steep <file.tsv>]  |  needs <course folder>  |  trees-kind <course folder>  |  ambience <out folder>  |  crowd <out folder>  |  publish <out folder> <folder of courses>...  |  merge <out folder> <live catalog.json, or none> [id to remove]...  |  anonymize <map.osm> <name in the map> <name to publish it under>  |  scenery <out folder> <live catalog.json, or none> <pack id> <version> <platform> <pack file>  |  scorecard <course folder> [--id <OpenGolfAPI id>]  |  scorecard --all <folder of courses> [--report <file.md>]");
        return 2;
}

// For every course (or those named): how steep its tees were and are now they're built level, how much ground that
// moved, and how near the nearest scenery is to any tee (changes nothing). Naming courses also lists each tee.
static int Tees(string root, string[] args)
{
    // (--steep <file>: a row per pad with a shoulder steeper than 100%, saying where and what is beside it.)
    string? steepFile = null;
    var idList = new List<string>();
    for (int i = 0; i < args.Length; i++)
    {
        if (args[i] == "--steep" && i + 1 < args.Length) steepFile = args[++i];
        else idList.Add(args[i]);
    }
    var ids = idList.ToArray();
    var steepRows = new System.Collections.Concurrent.ConcurrentBag<string>();
    var (packs, problems) = CourseLibrary.Find(root);
    foreach (var problem in problems) Console.Error.WriteLine(problem);
    var chosen = packs.Where(p => ids.Length == 0 || ids.Contains(p.Id)).ToList();
    bool each = ids.Length > 0;
    var lines = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
    var rows = new System.Collections.Concurrent.ConcurrentBag<double[]>();
    static double Pct(double v) => Math.Round(v * 100, 1);
    Parallel.ForEach(chosen, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, pack =>
    {
        try
        {
            var before = pack.Load(ground: true, trees: false, shapeWater: true, levelTees: false);
            var after = pack.Load();
            var pads = after.TeePads;
            var props = LandmarkProps.Of(after).Where(pr => pr.Kind != PropKind.RopeLine).ToList();
            var named = after.Landmarks.Trees.Select(n => n.At).ToHashSet();
            var trees = after.StandingTrees?.Where(t => !named.Contains(t.At)).ToList();
            var sb = new System.Text.StringBuilder();
            double slopeBefore = 0, slopeAfter = 0, cut = 0, shoulderBefore = 0, shoulderAfter = 0;
            double tree = double.PositiveInfinity, prop = double.PositiveInfinity, seaBefore = double.NaN, seaAfter = double.NaN, aboveSea = double.NaN;
            Sea? sea = null, cleared = null;
            if (after.Frame is { } frame && pack.LoadHorizon() is { } horizon && Sea.Find(horizon, frame) is { } found)
            {
                sea = found;
                cleared = TeeGround.ClearOfTees(found, frame, pads);
            }
            foreach (var pad in pads)
            {
                double padBefore = 0, padAfter = 0, padCut = 0, ringBefore = 0, ringAfter = 0, steepD = 0, steepWas = 0;
                P2 steepAt = default;
                var b = pad.Box.Expand(TeeGround.FlatMargin + TeeGround.Blend);
                double level = double.NaN;
                for (double x = Math.Floor(b.Min.X); x <= b.Max.X; x += 1)
                    for (double z = Math.Floor(b.Min.Z); z <= b.Max.Z; z += 1)
                    {
                        var p = new P2(x, z);
                        double d = pad.DistanceTo(p);
                        if (d > TeeGround.FlatMargin + TeeGround.Blend) continue;
                        double gb = before.Terrain is { } tb ? tb.Gradient(p).Length : 0, ga = after.Terrain is { } ta ? ta.Gradient(p).Length : 0;
                        if (d <= 0)
                        {
                            padBefore = Math.Max(padBefore, gb); padAfter = Math.Max(padAfter, ga);
                            if (before.Terrain != null && after.Terrain != null) padCut = Math.Max(padCut, Math.Abs(after.Terrain.HeightAt(p) - before.Terrain.HeightAt(p)));
                            level = after.Terrain?.HeightAt(p) ?? 0;
                        }
                        else
                        {
                            ringBefore = Math.Max(ringBefore, gb);
                            if (ga > ringAfter) { ringAfter = ga; steepAt = p; steepD = d; steepWas = gb; }
                        }
                    }
                if (steepFile != null && ringAfter > 1 && after.Holes.Count > 0 && after.Terrain is { } tt)
                {
                    var h0 = after.Holes[0];
                    var feats = h0.Greens.Select(s => (Kind: "green", S: s)).Concat(h0.Bunkers.Select(s => (Kind: "bunker", S: s)))
                        .Concat(h0.Water.Select(s => (Kind: tt.WaterLevel(s) != null ? "pond" : "creek", S: s)));
                    var nearestFeature = feats.Select(f => (Kind: f.Kind, D: f.S.DistanceTo(steepAt))).DefaultIfEmpty((Kind: "none", D: double.PositiveInfinity)).MinBy(f => f.D);
                    string fk = nearestFeature.Kind;
                    double fd = nearestFeature.D;
                    double otherPad = pads.Where(q => !ReferenceEquals(q, pad)).Select(q => q.DistanceTo(steepAt)).DefaultIfEmpty(double.PositiveInfinity).Min();
                    double seaD = after.Holes[0].Sea is { } sh && after.Frame is { } fr2 ? -sh.Sea.ShoreAt(fr2.Lat(steepAt), fr2.Lon(steepAt)) : double.NaN;
                    steepRows.Add(string.Join("\t", new[] { pack.Id, $"{pad.Box.Center.X:0}", $"{pad.Box.Center.Z:0}", pad is Polygon ? "mapped" : "pad",
                        $"{padBefore:0.00}", $"{padCut:0.00}", $"{ringBefore:0.00}", $"{ringAfter:0.00}", $"{steepWas:0.00}", $"{steepD:0.0}",
                        fk, $"{fd:0.0}", $"{otherPad:0.0}", $"{seaD:0}" }));
                }
                slopeBefore = Math.Max(slopeBefore, padBefore); slopeAfter = Math.Max(slopeAfter, padAfter); cut = Math.Max(cut, padCut);
                shoulderBefore = Math.Max(shoulderBefore, ringBefore); shoulderAfter = Math.Max(shoulderAfter, ringAfter);
                double padTree = trees == null || trees.Count == 0 ? double.PositiveInfinity : trees.Min(t => pad.DistanceTo(t.At));
                tree = Math.Min(tree, padTree);
                foreach (var pr in props)
                {
                    var (f, r) = PropShapes.Footprint(pr);
                    prop = Math.Min(prop, pad.DistanceTo(pr.At) - Math.Sqrt(f * f + r * r));
                }
                string seaText = "";
                if (sea != null && cleared != null && after.Frame is { } fr)
                {
                    double s0 = TeeGround.SeaDistance(sea, fr, pad), s1 = TeeGround.SeaDistance(cleared, fr, pad);
                    seaBefore = double.IsNaN(seaBefore) ? s0 : Math.Min(seaBefore, s0);
                    seaAfter = double.IsNaN(seaAfter) ? s1 : Math.Min(seaAfter, s1);
                    if (!double.IsNaN(level) && after.Terrain != null)
                    {
                        double up = level + after.Terrain.Datum - sea.Level;
                        if (s0 < 300) aboveSea = double.IsNaN(aboveSea) ? up : Math.Min(aboveSea, up);
                        seaText = $"  sea {s0,6:0} -> {s1,6:0} wu, pad {up,6:0.0} wu above it";
                    }
                }
                if (each)
                    sb.AppendLine($"    {(pad is Polygon ? "mapped" : "pad   ")} at {pad.Box.Center.X,7:0},{pad.Box.Center.Z,7:0}  slope {Pct(padBefore),5}% -> {Pct(padAfter),4}%  cut/fill {padCut,4:0.0}  shoulder {Pct(ringBefore),5}% -> {Pct(ringAfter),5}%  tree {(double.IsPositiveInfinity(padTree) ? "    -" : padTree.ToString("0.0").PadLeft(5))}{seaText}{string.Concat(after.Holes.Where(h => pad.DistanceTo(h.Tee) <= 1).Select(h => $"  (hole {h.Number}'s tee)"))}");
            }
            rows.Add([slopeBefore, slopeAfter, cut, tree, prop, seaBefore, seaAfter, shoulderBefore, shoulderAfter]);
            string F(double v) => double.IsPositiveInfinity(v) || double.IsNaN(v) ? "    -" : $"{v,5:0.0}";
            lines[pack.Id] = $"{pack.Id,-48} {pads.Count,3} pads{(after.Terrain == null ? " (flat)" : "       ")}  slope {Pct(slopeBefore),5}% -> {Pct(slopeAfter),4}%  cut/fill {cut,4:0.0}  shoulder {Pct(shoulderBefore),5}% -> {Pct(shoulderAfter),5}%  tree {F(tree)}  prop {F(prop)}  sea {F(seaBefore)} -> {F(seaAfter)} (pad above it {F(aboveSea)})\n" + sb;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or System.Xml.XmlException)
        {
            lines[pack.Id] = $"{pack.Id}: {ex.Message}\n";
        }
    });
    foreach (var id in lines.Keys.Order()) Console.Write(lines[id]);
    if (steepFile != null)
        File.WriteAllLines(steepFile, steepRows.Order().Prepend("course\tx\tz\tkind\tpad_slope_before\tcut\tshoulder_before\tshoulder_after\tthere_before\tfrom_pad\tnearest\tnearest_d\tother_pad\tsea_d"));
    var all = rows.ToList();
    if (all.Count > 0)
    {
        Console.WriteLine($"{all.Count} courses. Steepest tee before: {Pct(all.Max(r => r[0]))}%, after: {Pct(all.Max(r => r[1]))}%. Most ground moved on a tee: {all.Max(r => r[2]):0.0} wu.");
        Console.WriteLine($"Courses with a tee steeper than 2% before: {all.Count(r => r[0] > 0.02)}, after: {all.Count(r => r[1] > 0.02)}. Steepest shoulder before: {Pct(all.Max(r => r[7]))}%, after: {Pct(all.Max(r => r[8]))}%; courses with a shoulder steeper than 100% before: {all.Count(r => r[7] > 1)}, after: {all.Count(r => r[8] > 1)}, steeper than 200%: {all.Count(r => r[7] > 2)} -> {all.Count(r => r[8] > 2)}.");
        Console.WriteLine($"Nearest standing tree to any tee: {all.Min(r => r[3]):0.0} wu; nearest prop: {(all.Any(r => !double.IsPositiveInfinity(r[4])) ? all.Min(r => r[4]).ToString("0.0") : "none")}.");
        var coastal = all.Where(r => !double.IsNaN(r[5])).ToList();
        if (coastal.Count > 0) Console.WriteLine($"Courses by open water: {coastal.Count}; nearest sea to a tee before: {coastal.Min(r => r[5]):0} wu, after: {coastal.Min(r => r[6]):0} wu.");
    }
    return 0;
}

static int Anonymize(string map, string mappedName, string publicName)
{
    try
    {
        OsmAnonymizer.Rewrite(map, mappedName, publicName);
        return 0;
    }
    catch (Exception ex) when (ex is InvalidDataException or IOException or System.Xml.XmlException)
    {
        Console.Error.WriteLine($"{map}: {ex.Message}");
        return 1;
    }
}

// Turns what was just built in the out folder into what to upload: its catalog becomes the live one plus these courses,
// and only the zips that need uploading are left beside it.
static int Merge(string outFolder, string liveCatalog, string[] remove)
{
    string catalog = Path.Combine(outFolder, CourseCatalog.FileName);
    try
    {
        var live = liveCatalog == "none" ? Array.Empty<CatalogCourse>() : CourseCatalog.Parse(File.ReadAllBytes(liveCatalog));
        // (The scenery packs on the live list stay on it: tools/publish-scenery.ps1 changes those.)
        var scenery = liveCatalog == "none" ? Array.Empty<CatalogScenery>() : CourseCatalog.ParseScenery(File.ReadAllBytes(liveCatalog));
        var built = CourseCatalog.Parse(File.ReadAllBytes(catalog));
        foreach (var id in remove.Where(id => live.All(c => c.Id != id) && built.All(c => c.Id != id)))
        {
            Console.Error.WriteLine($"There's no course '{id}' to remove.");
            return 1;
        }
        var (courses, upload) = CourseCatalog.Merge(live, built, remove);

        foreach (var b in built.Where(b => upload.All(u => u.Id != b.Id)))
        {
            File.Delete(Path.Combine(outFolder, b.File));
            var current = live.FirstOrDefault(c => c.Id == b.Id);
            if (current != null && !remove.Contains(b.Id)) Console.WriteLine($"{b.Id}: version {current.Version} is already up, so this version {b.Version} isn't uploaded (raise the version in course.json to replace it).");
        }
        foreach (var u in upload) Console.WriteLine($"{u.Id}: uploading version {u.Version}.");
        foreach (var c in courses.Where(c => built.All(b => b.Id != c.Id))) Console.WriteLine($"{c.Id}: not on this PC; version {c.Version} stays on the list.");
        foreach (var id in remove) Console.WriteLine($"{id}: taking it off the list.");
        File.WriteAllText(catalog, CourseCatalog.ToJson(courses, scenery));
        return 0;
    }
    catch (Exception ex) when (ex is InvalidDataException or IOException)
    {
        Console.Error.WriteLine($"Couldn't work out the new course list: {ex.Message}");
        return 1;
    }
}

// Gets a built scenery pack ready to upload: the out folder gets the live catalog with this pack added, and the pack
// beside it under its published name (or no pack, if the live list already has this version or a newer one).
static int Scenery(string outFolder, string liveCatalog, string id, string versionText, string platform, string packFile)
{
    try
    {
        if (!int.TryParse(versionText, out int version)) throw new InvalidDataException($"'{versionText}' isn't a version number.");
        byte[]? liveBytes = liveCatalog == "none" ? null : File.ReadAllBytes(liveCatalog);
        var courses = liveBytes == null ? Array.Empty<CatalogCourse>() : CourseCatalog.Parse(liveBytes);
        var live = liveBytes == null ? Array.Empty<CatalogScenery>() : CourseCatalog.ParseScenery(liveBytes);
        var built = SceneryStore.Publish(id, version, platform, packFile, outFolder);
        var (scenery, upload) = CourseCatalog.MergeScenery(live, new[] { built });
        if (upload.Count == 0)
        {
            File.Delete(Path.Combine(outFolder, built.File));
            int current = live.First(s => s.Id == id && s.Platform == platform).Version;
            Console.WriteLine($"{id} ({platform}): version {current} is already up, so this version {version} isn't uploaded (raise the version in tools/scenery/packs.json to replace it).");
        }
        else Console.WriteLine($"{built.File}: {built.Bytes / 1e6:0.0} MB, uploading version {version}.");
        File.WriteAllText(Path.Combine(outFolder, CourseCatalog.FileName), CourseCatalog.ToJson(courses, scenery));
        return 0;
    }
    catch (Exception ex) when (ex is InvalidDataException or IOException)
    {
        Console.Error.WriteLine($"Couldn't get the scenery pack ready: {ex.Message}");
        return 1;
    }
}

// A map of two 18-hole courses (36 holes, see OsmCourse) becomes two course folders: this one plays the first 18, and
// each of the others gets a folder of its own beside the rest of the courses, <id>-2 and so on, with the same files.
// A course that is one course, or is split already, is left as it is.
static int Split(string folder, string root, bool bumpVersion)
{
    try
    {
        var pack = CoursePack.Read(folder);
        if (pack.Part != 0) { Console.WriteLine($"{pack.Id}: already one of a split course ({pack.Layout})."); return 0; }
        IReadOnlyList<string> layouts;
        using (var map = File.OpenRead(Path.Combine(folder, CoursePack.MapFile))) layouts = OsmCourse.Load(map, pack.Name).Layouts;
        if (layouts.Count < 2) return 0;

        string manifest = Path.Combine(folder, CoursePack.ManifestFile);
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(manifest))!.AsObject();
        // (A course's hole fixes are for its own holes: the other parts get theirs from tools/hole-fixes, by their own ids.)
        var fixes = json[HoleFixes.Key]?.DeepClone();
        string Write(string id, int part, int version)
        {
            json.Remove(HoleFixes.Key);
            if (part == 1 && fixes != null) json[HoleFixes.Key] = fixes.DeepClone();
            json["id"] = id;
            json["part"] = part;
            json["layout"] = layouts[part - 1];
            json["version"] = version;
            return json.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        }

        for (int part = 2; part <= layouts.Count; part++)
        {
            string id = $"{pack.Id}-{part}", target = Path.Combine(root, id), fresh = Path.Combine(root, $".new-{id}");
            int version = 1;
            try { if (Directory.Exists(target)) version = CoursePack.Read(target).Version + 1; }
            catch (InvalidDataException) { }
            if (Directory.Exists(fresh)) Directory.Delete(fresh, recursive: true);
            Directory.CreateDirectory(fresh);
            try
            {
                foreach (var file in Directory.GetFiles(folder).Where(f => Path.GetFileName(f) != CoursePack.ManifestFile))
                    File.Copy(file, Path.Combine(fresh, Path.GetFileName(file)));
                File.WriteAllText(Path.Combine(fresh, CoursePack.ManifestFile), Write(id, part, version));
                var made = CoursePack.Read(fresh).Load();   // (proves it loads before it replaces anything)
                if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
                Directory.Move(fresh, target);
                Console.WriteLine($"{id}: {pack.Name}: {layouts[part - 1]}, {made.Holes.Count} holes, version {version}, in {target}");
            }
            finally
            {
                if (Directory.Exists(fresh)) Directory.Delete(fresh, recursive: true);
            }
        }
        File.WriteAllText(manifest, Write(pack.Id, 1, pack.Version + (bumpVersion ? 1 : 0)));
        Console.WriteLine($"{pack.Id}: now {pack.Name}: {layouts[0]} (the map's holes make {layouts.Count} courses).");
        return 0;
    }
    catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or System.Xml.XmlException)
    {
        Console.Error.WriteLine($"{folder}: couldn't split this course. {ex.Message}");
        return 1;
    }
}

// Lists the courses with more than 18 holes, and the 18-hole courses each would be split into (changes nothing).
static int Layouts(string root)
{
    var (packs, problems) = CourseLibrary.Find(root);
    foreach (var problem in problems) Console.Error.WriteLine(problem);
    foreach (var pack in packs.Where(p => p.Part == 0))
    {
        try
        {
            using var map = File.OpenRead(Path.Combine(pack.Folder, CoursePack.MapFile));
            var course = OsmCourse.Load(map, pack.Name);
            if (course.Holes.Count <= 18) continue;
            Console.WriteLine($"{pack.Id}: {course.Holes.Count} holes, {(course.Layouts.Count > 1 ? "splits into " + string.Join(", ", course.Layouts) : "doesn't split")}");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or System.Xml.XmlException)
        {
            Console.Error.WriteLine($"{pack.Id}: {ex.Message}");
        }
    }
    return 0;
}

// Lists each course with the region it's drawn as (changes nothing): the place to look for one on the wrong side of a line.
// Lists the courses whose land around has a sea (SeaSheet), and how much of the ground in bounds the sea covers, by
// what it was before the sea played: what is now water (a penalty), and the built surfaces kept dry under its level.
// With a course id, also where on each hole the sea is nearest its line (for --ball-at in the game).
static int SeaOf(string root, string? only)
{
    var (packs, problems) = CourseLibrary.Find(root);
    foreach (var problem in problems) Console.Error.WriteLine(problem);
    const double step = 4;
    foreach (var pack in packs.Where(p => only == null || p.Id == only))
    {
        try
        {
            var course = pack.Load(ground: true, trees: false, shapeWater: true);
            if (course.Holes.Count == 0 || course.Holes[0].Sea is not { } sea) continue;
            var hole = course.Holes[0];
            var dry = hole with { Sea = null };
            var wet = new Dictionary<Lie, int>();
            var kept = new Dictionary<Lie, int>();
            // (Of the new water: what the survey itself has as water, flattened to its level or under it; and what is
            // inland of the shore the sea has.)
            int flooded = 0, inland = 0;
            var e = course.Extent;
            for (double x = e.Min.X; x <= e.Max.X; x += step)
                for (double z = e.Min.Z; z <= e.Max.Z; z += step)
                {
                    var p = new P2(x, z);
                    if (!sea.Covers(p)) continue;
                    var before = dry.LieAt(p);
                    if (before is Lie.OutOfBounds or Lie.Water) continue;
                    var counts = hole.LieAt(p) == Lie.Water ? wet : kept;
                    counts[before] = counts.GetValueOrDefault(before) + 1;
                    if (counts != wet) continue;
                    if (course.Terrain!.HeightAt(p) > sea.Surface + 0.1) flooded++;
                    if (course.Frame is { } fr && sea.Sea.ShoreAt(fr.Lat(p), fr.Lon(p)) < 0) inland++;
                }
            string List(Dictionary<Lie, int> counts) => string.Join(", ", counts.OrderByDescending(c => c.Value).Select(c => $"{c.Key} {c.Value * step * step:0}"));
            string lineSource = pack.LoadHorizon()?.Cover?.Shoreline?.Source ?? "cover";
            Console.WriteLine($"{pack.Id,-48} level {sea.Top:0.0}  line {lineSource,-20}  now water in bounds {wet.Values.Sum() * step * step,8:0} m² ({List(wet)}), {flooded * step * step:0} above the survey's water, {inland * step * step:0} inland of the shore  kept dry: {List(kept)}");
            if (only == null) continue;
            foreach (var h in course.Holes)
            {
                if (h.Route is not { Count: >= 2 } route) continue;
                (P2 Sea, P2 On, double Gap)? best = null;
                double length = OsmCourse.Length(route);
                for (double s = 0; s <= length; s += 5)
                {
                    var on = OsmCourse.PointAt(route, s);
                    for (double r = 10; r <= 250 && (best == null || r < best.Value.Gap); r += 5)
                        for (int k = 0; k < 36; k++)
                        {
                            var p = on + new P2(Math.Cos(k * Math.PI / 18), Math.Sin(k * Math.PI / 18)) * r;
                            if (h.LieAt(p) == Lie.Water && sea.Covers(p) && (best == null || r < best.Value.Gap)) { best = (p, on, r); break; }
                        }
                }
                // Where the sea crosses the straight line from the tee to the pin (yd from the tee).
                var line = new List<string>();
                double span = h.Tee.DistanceTo(h.Pin);
                double? from = null;
                for (double s = 0; s <= span + 0.5; s += 1)
                {
                    var p = h.Tee + (h.Pin - h.Tee) * (Math.Min(s, span) / span);
                    bool inSea = sea.Covers(p) && h.LieAt(p) == Lie.Water;
                    if (inSea && from == null) from = s;
                    if ((!inSea || s + 1 > span + 0.5) && from is { } f) { line.Add($"{f * Units.WorldToYards:0}-{s * Units.WorldToYards:0}"); from = null; }
                }
                if (line.Count > 0) Console.WriteLine($"  hole {h.Number}: tee {h.Tee.X:0.0},{h.Tee.Z:0.0} to pin {h.Pin.X:0.0},{h.Pin.Z:0.0} crosses the sea at {string.Join(", ", line)} yd");
                if (best is { } b)
                    Console.WriteLine($"  hole {h.Number}: sea {b.Gap * Units.WorldToYards:0} yd off the line at {b.Sea.X:0.0},{b.Sea.Z:0.0} (from {b.On.X:0.0},{b.On.Z:0.0}, {HoleRound.LieName(h.LieAt(b.On))}; {(h.InBounds(b.Sea) ? "in bounds" : "out of bounds")})");
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or System.Xml.XmlException)
        {
            Console.Error.WriteLine($"{pack.Id}: {ex.Message}");
        }
    }
    return 0;
}

static int RegionsOf(string root)
{
    var (packs, problems) = CourseLibrary.Find(root);
    foreach (var problem in problems) Console.Error.WriteLine(problem);
    foreach (var pack in packs)
    {
        try
        {
            var course = pack.Load(ground: true, trees: false, shapeWater: false);
            string named = Regions.Parse(pack.RegionName) == null ? "" : " (named in course.json)";
            Console.WriteLine($"{Regions.Look(course.Region).Name,-28}{pack.Id}  ({pack.Place ?? "?"}){named}");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or System.Xml.XmlException)
        {
            Console.Error.WriteLine($"{pack.Id}: {ex.Message}");
        }
    }
    return 0;
}

// Prints the scenery packs a course is drawn with, one to a line (changes nothing): its region's trees, and whatever
// else its manifest lists. tools/make-course.ps1 writes them into the manifest as its "scenery".
static int Needs(string folder)
{
    try
    {
        var pack = CoursePack.Read(folder);
        foreach (var need in TreePacks.Needs(pack.Scenery, pack.FindRegion())) Console.WriteLine(need);
        return 0;
    }
    catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or System.Xml.XmlException)
    {
        Console.Error.WriteLine($"{folder}: couldn't work out this course's scenery. {ex.Message}");
        return 1;
    }
}

// Fills in the course's tree survey with which trees are conifers, from the land cover around it (horizon.cover) and
// each crown's shape (TreeSurvey.MarkConifers). Done when the course is made, so how it plays comes from its own trees
// file: the app never reads the cover to decide it. A course without both files, or whose cover can't tell evergreen
// from deciduous there, is left as it is. Prints the course's conifers and broadleaves before and after.
static int TreesKind(string folder)
{
    string trees = Path.Combine(folder, CoursePack.TreesFile), coverFile = Path.Combine(folder, CoursePack.HorizonCoverFile);
    string part = trees + ".part";
    try
    {
        var pack = CoursePack.Read(folder);
        if (!File.Exists(trees) || !File.Exists(coverFile))
        {
            Console.WriteLine($"{pack.Id}: needs both {CoursePack.TreesFile} and {CoursePack.HorizonCoverFile}; left as it is.");
            return 0;
        }
        LandCoverGrid cover;
        using (var s = File.OpenRead(coverFile)) cover = LandCoverGrid.Load(s);
        var before = pack.Load(ground: true, trees: true, shapeWater: false);
        if (TreeSurvey.WhyNotFromCover(cover, before.Region) is { } why)
        {
            Console.WriteLine($"{pack.Id}: {why}; trees left to their shape.");
            return 0;
        }
        TreeSurvey.ConiferCount count;
        using (var input = File.OpenRead(trees))
        using (var output = File.Create(part))
            count = TreeSurvey.MarkConifers(input, output, cover);
        using (var check = File.OpenRead(part)) TreeSurvey.Load(check);   // (proves it reads before it replaces anything)
        File.Move(part, trees, overwrite: true);
        var after = pack.Load(ground: true, trees: true, shapeWater: false);
        string Forms(Course c)
        {
            var forms = (c.Trees ?? []).Select(t => TreeShape.FormOf(t, c.Region)).ToList();
            int palms = forms.Count(f => f == TreeForm.Palm), columns = forms.Count(f => f == TreeForm.Column);
            return $"{forms.Count(f => f == TreeForm.Conifer):#,0} conifers, {forms.Count(f => f == TreeForm.Broadleaf):#,0} broadleaves{(palms > 0 ? $", {palms:#,0} palms" : "")}{(columns > 0 ? $", {columns:#,0} columns" : "")}";
        }
        Console.WriteLine($"{pack.Id} ({Regions.Look(before.Region).Name}): survey {count.Conifers:#,0} conifers, {count.Broadleaves:#,0} broadleaves, {count.Undecided:#,0} by shape; " +
            $"on the course before {Forms(before)}; after {Forms(after)}");
        return 0;
    }
    catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or EndOfStreamException or FormatException or System.Xml.XmlException)
    {
        Console.Error.WriteLine($"{folder}: couldn't mark the trees' kinds. {ex.Message}");
        return 1;
    }
    finally
    {
        if (File.Exists(part)) File.Delete(part);
    }
}

static int Check(string folder)
{
    CoursePack pack;
    Course course;
    try
    {
        pack = CoursePack.Read(folder);
        course = pack.Load();
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"{folder}: this course doesn't load. {ex.Message}");
        return 1;
    }
    Console.WriteLine($"{pack.Title}, version {pack.Version}");
    Console.WriteLine($"  {course.Holes.Count} holes, par {course.Holes.Sum(h => h.Par)}, {course.Holes.Sum(h => h.LengthYards):#,0} yd");
    Console.WriteLine($"  Region: {Regions.Look(course.Region).Name}{(Regions.Parse(pack.RegionName) == null ? "" : " (named in course.json)")}");
    Console.WriteLine($"  Elevation: {(course.Terrain == null ? "none (flat)" : $"yes, {course.Terrain.Datum * Units.WorldToFeet:#,0} ft above sea level")}");
    Console.WriteLine($"  Scenery packs: {string.Join(", ", TreePacks.Needs(pack.Scenery, course.Region))}");
    Console.WriteLine($"  Trees: {(course.Trees == null ? "not surveyed (the scenery plants its own)" : $"{course.Trees.Count:#,0} surveyed")}");
    foreach (var h in course.Holes)
    {
        // A par that doesn't fit the length usually means a mistake in the map: worth a look on openstreetmap.org.
        bool odd = h.Par switch { 3 => h.LengthYards > 280, 4 => h.LengthYards is < 230 or > 520, 5 => h.LengthYards < 400, _ => true };
        // The white and red tees: a mapped tee box, or (marked +) one the game makes because none is mapped at that length.
        var tees = TeeBoxes.Colors(h, course.Holes);
        string Tee(TeeOption t) => $"{t.Yards,4:0}{(h.Tees.Any(box => box.Contains(t.At)) || t.At == h.Tee ? " " : "+")}";
        Console.WriteLine($"  Hole {h.Number,2}: par {h.Par}, {h.LengthYards,4:0} yd, white {Tee(tees[1])}, red {Tee(tees[2])}{(h.Name == "" ? "" : $"  \"{h.Name}\"")}{(odd ? "   <-- check this par against the scorecard" : "")}");
    }
    Console.WriteLine($"  Tees: {string.Join(", ", Enum.GetValues<TeeColor>().Select(c => $"{c} {TeeBoxes.Play(course, c).Holes.Sum(h => h.LengthYards):#,0} yd"))}  (+ = no tee box mapped there: the game makes one)");
    if (course.Notes.Count > 0) Console.WriteLine("  What the import fixed or generated:");
    foreach (var note in course.Notes) Console.WriteLine($"    {note}");
    Console.WriteLine($"  Fingerprint: {CourseFingerprint.Of(course)}");
    return 0;
}

static int Publish(string outFolder, string[] roots)
{
    var (packs, problems) = CourseLibrary.Find(roots);
    foreach (var problem in problems) Console.Error.WriteLine(problem);
    if (problems.Count > 0) return 1;
    var entries = new List<CatalogCourse>();
    foreach (var pack in packs)
    {
        var entry = CourseStore.Publish(pack, pack.Load(), outFolder);
        entries.Add(entry);
        Console.WriteLine($"{entry.File}: {pack.Title}, {entry.Bytes / 1e6:0.0} MB, {entry.Holes} holes");
    }
    File.WriteAllText(Path.Combine(outFolder, CourseCatalog.FileName), CourseCatalog.ToJson(entries));
    return 0;
}

// Every region's background sound as a .wav (inland, and beside the sea), to listen to outside the game.
// The crowd's sounds made from code (its murmur between shots, a boo, and the stand-in groan), to listen to.
static int CrowdTo(string outFolder)
{
    Directory.CreateDirectory(outFolder);
    int effects = GrimesGolf.Core.Audio.SoundSynth.SampleRate;
    WriteWav(Path.Combine(outFolder, "murmur.wav"), GrimesGolf.Core.Audio.CrowdNoise.Murmur(), GrimesGolf.Core.Audio.CrowdNoise.SampleRate);
    WriteWav(Path.Combine(outFolder, "boo.wav"), GrimesGolf.Core.Audio.CrowdNoise.Finish(GrimesGolf.Core.Audio.CrowdNoise.Boo(effects)), effects);
    WriteWav(Path.Combine(outFolder, "groan.wav"), GrimesGolf.Core.Audio.CrowdNoise.Finish(GrimesGolf.Core.Audio.CrowdNoise.Groan(effects)), effects);
    return 0;
}

static void WriteWav(string file, short[] samples, int rate)
{
    using (var w = new BinaryWriter(File.Create(file)))
    {
        int bytes = samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(bytes);
        foreach (short v in samples) w.Write(v);
    }
    double level = Math.Sqrt(samples.Average(v => (double)v * v)) / short.MaxValue, peak = samples.Max(v => Math.Abs((int)v)) / (double)short.MaxValue;
    Console.WriteLine($"{Path.GetFileName(file),-28} {samples.Length / (double)rate:0.0} s, level {20 * Math.Log10(level):0.0} dB, peak {20 * Math.Log10(peak):0.0} dB");
}

static int AmbienceTo(string outFolder)
{
    Directory.CreateDirectory(outFolder);
    foreach (var region in Enum.GetValues<Region>())
        foreach (bool sea in new[] { false, true })
        {
            var samples = GrimesGolf.Core.Audio.Ambience.Loop(GrimesGolf.Core.Audio.Ambience.For(region, sea));
            string file = Path.Combine(outFolder, $"{region.ToString().ToLowerInvariant()}{(sea ? "-sea" : "")}.wav");
            using var w = new BinaryWriter(File.Create(file));
            int rate = GrimesGolf.Core.Audio.Ambience.SampleRate, bytes = samples.Length * 2;
            w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(bytes);
            foreach (short v in samples) w.Write(v);
            double level = Math.Sqrt(samples.Average(v => (double)v * v)) / short.MaxValue, peak = samples.Max(v => Math.Abs((int)v)) / (double)short.MaxValue;
            Console.WriteLine($"{Path.GetFileName(file),-28} level {20 * Math.Log10(level):0.0} dB, peak {20 * Math.Log10(peak):0.0} dB");
        }
    return 0;
}
