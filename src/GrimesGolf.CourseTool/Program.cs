using GrimesGolf.Core.Course;

// Checks course folders and gets them ready to publish (used by tools/make-course.ps1 and tools/publish-courses.ps1):
//   check <course folder>
//   publish <out folder> <folder of courses>...
//   merge <out folder> <live catalog.json, or "none"> [id to remove]...
//   anonymize <map.osm> <name in the map> <name to publish it under>
//   scenery <out folder> <live catalog.json, or "none"> <pack id> <version> <platform> <pack file>
switch (args)
{
    case ["check", var folder]:
        return Check(folder);
    case ["publish", var outFolder, .. var roots] when roots.Length > 0:
        return Publish(outFolder, roots);
    case ["merge", var outFolder, var liveCatalog, .. var remove]:
        return Merge(outFolder, liveCatalog, remove);
    case ["anonymize", var map, var mappedName, var publicName]:
        return Anonymize(map, mappedName, publicName);
    case ["scenery", var outFolder, var liveCatalog, var id, var version, var platform, var packFile]:
        return Scenery(outFolder, liveCatalog, id, version, platform, packFile);
    default:
        Console.Error.WriteLine("Usage: check <course folder>  |  publish <out folder> <folder of courses>...  |  merge <out folder> <live catalog.json, or none> [id to remove]...  |  anonymize <map.osm> <name in the map> <name to publish it under>  |  scenery <out folder> <live catalog.json, or none> <pack id> <version> <platform> <pack file>");
        return 2;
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
    Console.WriteLine($"  Elevation: {(course.Terrain == null ? "none (flat)" : $"yes, {course.Terrain.Datum * Units.WorldToFeet:#,0} ft above sea level")}");
    if (pack.Scenery.Count > 0) Console.WriteLine($"  Scenery packs: {string.Join(", ", pack.Scenery)}");
    Console.WriteLine($"  Trees: {(course.Trees == null ? "not surveyed (the scenery plants its own)" : $"{course.Trees.Count:#,0} surveyed")}");
    foreach (var h in course.Holes)
    {
        // A par that doesn't fit the length usually means a mistake in the map: worth a look on openstreetmap.org.
        bool odd = h.Par switch { 3 => h.LengthYards > 280, 4 => h.LengthYards is < 230 or > 520, 5 => h.LengthYards < 400, _ => true };
        // The white and red tees: a mapped tee box, or (marked +) one the game makes because none is mapped at that length.
        var tees = TeeBoxes.Colors(h, course.Holes);
        string Tee(TeeOption t) => $"{t.Yards,4:0}{(h.Tees.Any(box => box.Contains(t.At)) || t.At == h.Tee ? " " : "+")}";
        Console.WriteLine($"  Hole {h.Number,2}: par {h.Par}, {h.LengthYards,4:0} yd, white {Tee(tees[1])}, red {Tee(tees[2])}{(odd ? "   <-- check this par against the scorecard" : "")}");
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
