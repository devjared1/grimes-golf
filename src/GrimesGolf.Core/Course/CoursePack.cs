using System.Text.Json;
using System.Text.RegularExpressions;

namespace GrimesGolf.Core.Course;

/// <summary>
/// A course as a folder of files: <c>course.json</c> (who it is), <c>map.osm</c> (the OpenStreetMap data), and optionally
/// <c>ground.dem</c> (<see cref="ElevationGrid"/>), <c>trees.csv.gz</c> (<see cref="TreeSurvey"/>) and the scenery's
/// <c>horizon.dem</c> and <c>horizon.cover</c> (<see cref="Horizon"/>). Made by
/// <c>tools/make-course.ps1</c>.
/// </summary>
/// <param name="Id">Lower-case letters, digits and hyphens: the course's name on disk and in the catalog.</param>
/// <param name="Name">The course's name, as mapped (it picks out the course's outline in the map).</param>
/// <param name="Place">Where it is ("Moulton, AL"), if that's known.</param>
/// <param name="Version">Goes up each time the course is published again: the highest version on this PC is the one played.</param>
/// <param name="SceneryList">The manifest's <c>scenery</c> list, as one text (see <see cref="Scenery"/>).</param>
/// <param name="Part">
/// Which of the map's 18-hole courses this is, from 1, where the map holds two (<see cref="Course.Layouts"/>); 0 = the
/// map is one course. <c>tools/make-course.ps1</c> makes a folder for each.
/// </param>
/// <param name="Layout">What that part is called ("Holes 19-36"), for the name on the course list.</param>
/// <param name="RegionName">
/// The manifest's <c>region</c> ("lowcountry"), for a course that shouldn't look like where it is; without one the
/// region is worked out from the course's latitude and longitude (<see cref="Regions.Of"/>).
/// </param>
/// <param name="CardText">
/// The manifest's <c>scorecard</c>, as written: the copy of the course's <see cref="Scorecard"/> a published course
/// carries (see <see cref="LoadScorecard"/>), or "".
/// </param>
/// <param name="FixesText">The manifest's <see cref="HoleFixes.Key"/>, as written: hand-made corrections to the holes' order and pars, or "".</param>
public sealed partial record CoursePack(string Folder, string Id, string Name, string? Place, string Description, int Version, string SceneryList = "", string Landmarks = "",
    int Part = 0, string Layout = "", string RegionName = "", string CardText = "", string FixesText = "")
{
    /// <summary>
    /// The key in <c>course.json</c> a published course carries its scorecard under. Every version of the app reads the
    /// manifest by the keys it knows and passes over the rest, so one from before this key reads the course as before.
    /// </summary>
    public const string CardKey = "scorecard";

    /// <summary>
    /// The key in <c>course.json</c> a published course carries its <c>buildings.json</c> under
    /// (<see cref="BuildingSurvey"/>), passed over as <see cref="CardKey"/> is by versions that don't know it.
    /// </summary>
    public const string BuildingsKey = "buildings";

    /// <summary>The name players see: the course's, and which of its 18s this is if it's one of two.</summary>
    public string ShownName => Part == 0 || Layout.Length == 0 ? Name : $"{Name}: {Layout}";

    /// <summary>
    /// The scenery packs the manifest lists, each at a version or newer: <c>"scenery": ["trees-southeast@1"]</c>. They're
    /// shared by every course and downloaded apart from it (<see cref="SceneryStore"/>); without them the course plays
    /// the same, with the built-in scenery. What the course is drawn with is <see cref="TreePacks.Needs(IEnumerable{SceneryNeed}, Region)"/>:
    /// its trees follow its region, whatever is listed here (and most courses list nothing).
    /// </summary>
    public IReadOnlyList<SceneryNeed> Scenery => SceneryNeed.ParseList(SceneryList);

    public const string ManifestFile = "course.json", MapFile = "map.osm", GroundFile = "ground.dem", TreesFile = "trees.csv.gz";

    /// <summary>Optional scenery files: the land for kilometers around (see <see cref="Horizon"/>). Not needed to play.</summary>
    public const string HorizonFile = "horizon.dem", HorizonCoverFile = "horizon.cover";

    /// <summary>The name on the course list, and the one saved rounds and online lobbies know the course by.</summary>
    public string Title => Place == null ? ShownName : $"{ShownName} ({Place})";

    public static bool ValidId(string? id) => id != null && IdPattern().IsMatch(id);

    /// <summary>Reads a course folder's manifest. Throws <see cref="InvalidDataException"/> if it isn't a usable course.</summary>
    public static CoursePack Read(string folder)
    {
        string manifest = Path.Combine(folder, ManifestFile);
        if (!File.Exists(manifest)) throw new InvalidDataException($"No {ManifestFile}.");
        if (!File.Exists(Path.Combine(folder, MapFile))) throw new InvalidDataException($"No {MapFile}.");
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(manifest));
            var root = doc.RootElement;
            string? Text(string key) => root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
            string id = Text("id") ?? throw new InvalidDataException("It has no id.");
            if (!ValidId(id)) throw new InvalidDataException($"Its id '{id}' isn't lower-case letters, digits and hyphens.");
            string name = Text("name") ?? throw new InvalidDataException("It has no name.");
            int version = root.TryGetProperty("version", out var ver) && ver.TryGetInt32(out int n) && n > 0
                ? n : throw new InvalidDataException("It has no version.");
            // (Entries that can't be read are left out: a course never fails to load over scenery.)
            var scenery = root.TryGetProperty("scenery", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? SceneryNeed.Parse(e.GetString()) : null).OfType<SceneryNeed>()
                : [];
            // (The course's own scenery, as written: see CourseLandmarks.)
            string landmarks = root.TryGetProperty("landmarks", out var marks) && marks.ValueKind == JsonValueKind.Object ? marks.GetRawText() : "";
            int part = root.TryGetProperty("part", out var p) && p.TryGetInt32(out int which) && which > 0 ? which : 0;
            string card = root.TryGetProperty(CardKey, out var c) && c.ValueKind == JsonValueKind.Object ? c.GetRawText() : "";
            string fixes = root.TryGetProperty(HoleFixes.Key, out var f) && f.ValueKind == JsonValueKind.Object ? f.GetRawText() : "";
            return new CoursePack(folder, id, name, Text("place"), Text("description") ?? "", version, string.Join(",", scenery), landmarks,
                part, part == 0 ? "" : Text("layout") ?? $"Course {part}", Text("region") ?? "", card, fixes);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new InvalidDataException($"{ManifestFile} can't be read: {ex.Message}");
        }
    }

    /// <summary>Builds the course from its files.</summary>
    public Course Load() => Load(ground: true, trees: true, shapeWater: true);

    /// <param name="shapeWater">False leaves ponds as the elevation data has them (tests check the map against them).</param>
    /// <param name="levelTees">False leaves the tees as the elevation data has them (the course tool compares the two).</param>
    internal Course Load(bool ground, bool trees, bool shapeWater, bool levelTees = true)
    {
        using var map = File.OpenRead(Path.Combine(Folder, MapFile));
        string landmarks = LandmarksSource?.Invoke(Id) ?? Landmarks;
        var course = OsmCourse.Load(map, Name, ground ? Optional(GroundFile, ElevationGrid.Load) : null, shapeWater, trees ? Optional(TreesFile, TreeSurvey.Load) : null, Part, levelTees,
            HoleFixes.Parse(FixesText), landmarks);
        var region = Regions.Parse(RegionName) ?? (course.Frame is { } at
            ? Regions.Of(at.Lat0, at.Lon0, (course.Terrain?.Datum ?? 0) * Units.WorldToFeet) : Region.Southeast);
        // Where the region's unwatered ground isn't grass, it's a lie of its own on every hole; so is the floor of
        // the woods where that is pine straw (after the sand and marsh the map marks, which are that anywhere).
        var look = Regions.Look(region);
        bool straw = look.Woods != NativeGround.Grass && course.Woods.Count > 0;
        if (look.Native != NativeGround.Grass || straw)
        {
            var areas = course.Holes.Count == 0 || !straw ? null
                : course.Holes[0].NativeAreas.Concat(course.Woods.Select(w => new NativeArea(look.Woods, w))).ToList();
            course = course with { Holes = course.Holes.Select(h => h with { Native = look.Native, NativeAreas = areas ?? h.NativeAreas }).ToList() };
        }
        // Each surveyed tree's woods and wet ground, from the land cover around the course and its mapped water.
        if (course.Trees is { Count: > 0 } surveyed)
            course = course with { Trees = TreeSites.Mark(surveyed, LoadCover(), course.Frame, course.Holes.Count > 0 ? course.Holes[0].Water : []) };
        // And which of the region's kinds of tree don't grow in this part of it.
        if (course.Frame is { } spot && TreeShape.LackingAt(region, spot.Lat0, spot.Lon0) is var lacks && lacks != TreeForms.None && course.Trees is { } standing)
            course = course with { Trees = standing.Select(t => t with { Lacks = lacks }).ToList() };
        // The sea in the land around, where it's drawn over the course's ground, is water to the ball (SeaSheet): the
        // one thing in the land around that plays. Read now only where there's ground for it to cover.
        var horizon = new Lazy<Horizon?>(LoadHorizon);
        if (ground && course.Terrain is { } terrain && course.Frame is { } where && horizon.Value is { } land
            && SeaSheet.Find(land, where, terrain, course.TeePads) is { } sea)
            course = course with { Holes = course.Holes.Select(h => h with { Sea = sea }).ToList() };
        // (Like the trees, only for the whole course: the course list's summaries and regions don't show them.)
        var buildingSurvey = trees ? LoadBuildingSurvey() : null;
        var buildings = buildingSurvey != null ? LoadBuildings(course, buildingSurvey) : course.Buildings;
        // The credits: the map's, the land around's, and the lidar's that measured the buildings where it asks for one (NOAA's).
        var credits = new[] { course.Credit, HorizonCredit(), buildings != course.Buildings ? buildingSurvey?.Credit : null }
            .Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
        var built = course with
        {
            Region = region,
            Buildings = buildings,
            Credit = credits.Count > 0 ? string.Join("\n", credits) : null,
            Horizon = horizon,
            Landmarks = course.Frame is { } frame ? CourseLandmarks.Parse(landmarks, frame) : CourseLandmarks.None,
        };
        // (Worked out when first asked for: the course list reads hundreds of courses and shows none of it.)
        return built with { Card = new Lazy<ShownCard?>(() => LoadCard(built)) };
    }

    /// <summary>
    /// The course's scorecard: <c>scorecard.json</c> beside it (where <c>CourseTool scorecard</c> saves it), else the
    /// copy in its manifest (a downloaded course has only that); null if there's neither, or it can't be read.
    /// </summary>
    public Scorecard? LoadScorecard()
    {
        try
        {
            string file = Path.Combine(Folder, Scorecard.FileName);
            if (File.Exists(file)) return Scorecard.Parse(File.ReadAllText(file));
            return CardText.Length > 0 ? Scorecard.Parse(CardText) : null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The course's buildings.json: the file beside it (where <c>tools/fetch-buildings.py</c> writes it), else the copy
    /// in its manifest (a downloaded course has only that); null if there's neither, or it can't be read.
    /// </summary>
    public BuildingSurvey? LoadBuildingSurvey()
    {
        try
        {
            string file = Path.Combine(Folder, BuildingSurvey.FileName);
            if (File.Exists(file)) return BuildingSurvey.Parse(File.ReadAllText(file));
            // (Read from the manifest only now, not kept with the pack: it can be a few hundred kilobytes, and the
            // course list holds hundreds of packs.)
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Folder, ManifestFile)));
            return doc.RootElement.TryGetProperty(BuildingsKey, out var b) && b.ValueKind == JsonValueKind.Object ? BuildingSurvey.Parse(b.GetRawText()) : null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The course's buildings with its buildings.json in (<see cref="BuildingSurvey.Apply"/>). Never throws: a course
    /// never fails to load over scenery.
    /// </summary>
    private static IReadOnlyList<CourseBuilding> LoadBuildings(Course course, BuildingSurvey survey)
    {
        if (course.Frame is not { } frame) return course.Buildings;
        try { return survey.Apply(course.Buildings, frame, course.Extent.Expand(OsmCourse.BuildingMargin), course.Holes.FirstOrDefault(), course.Holes); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { return course.Buildings; }
    }

    /// <summary>What the game shows from the course's scorecard (<see cref="ShownCard"/>). Never throws: a course never fails to load over its card.</summary>
    private ShownCard? LoadCard(Course course)
    {
        try { return ShownCard.For(LoadScorecard(), course); }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException) { return null; }
    }

    /// <summary>
    /// Development runs only: where to read a course's landmarks from in place of its <c>course.json</c> (the checkout's
    /// <c>tools/landmarks/&lt;id&gt;.json</c>, so what the landmark editor saves shows without making the course
    /// again). Returns null to use the manifest's. Never set in a released app: two PCs playing online must read the same.
    /// </summary>
    public static Func<string, string?>? LandmarksSource { get; set; }

    /// <summary>
    /// The region the course is drawn as, from its map and ground alone (the trees and the shaping of its water, which
    /// take most of the time to load, don't come into it). Throws as <see cref="Load()"/> does.
    /// </summary>
    public Region FindRegion() => Load(ground: true, trees: false, shapeWater: false).Region;

    /// <summary>
    /// The land around the course for the scenery, or null if the course has none (or its files can't be read: a
    /// course never fails to load over scenery).
    /// </summary>
    public Horizon? LoadHorizon()
    {
        try
        {
            if (Optional(HorizonFile, ElevationGrid.Load) is not { } heights) return null;
            LandCoverGrid? cover = null;
            try { cover = Optional(HorizonCoverFile, LandCoverGrid.Load); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { }
            return new Horizon(heights, cover);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The land cover around the course, or null if it has none or it can't be read.</summary>
    private LandCoverGrid? LoadCover()
    {
        try { return Optional(HorizonCoverFile, LandCoverGrid.Load); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or EndOfStreamException) { return null; }
    }

    /// <summary>
    /// Who must be credited for the land around the course (the Copernicus elevation model, ESA WorldCover) and its
    /// shoreline (NOAA), a line each, as its cover file says, and for its trees where they were estimated from data
    /// whose license asks for it (ESA WorldCover: <see cref="TreeSurvey.CreditOf"/>); null when there's nobody to name.
    /// </summary>
    private string? HorizonCredit()
    {
        var cover = LoadCover();
        string? trees = null;
        try { trees = Optional(TreesFile, s => TreeSurvey.CreditOf(s)); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { }
        var lines = new[] { cover?.Credit, cover?.Shoreline?.Credit, trees }.Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
        return lines.Count > 0 ? string.Join("\n", lines) : null;
    }

    private T? Optional<T>(string file, Func<Stream, T> read) where T : class
    {
        string path = Path.Combine(Folder, file);
        if (!File.Exists(path)) return null;
        using var s = File.OpenRead(path);
        return read(s);
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex IdPattern();
}

/// <summary>A course's holes, par and length (yd).</summary>
public sealed record CourseSummary(int Holes, int Par, int Yards)
{
    public static CourseSummary Of(Course course) =>
        new(course.Holes.Count, course.Holes.Sum(h => h.Par), (int)Math.Round(course.Holes.Sum(h => h.LengthYards)));

    /// <summary>"18 holes  ·  Par 72  ·  6,412 yd"</summary>
    public override string ToString() => $"{Holes} holes  ·  Par {Par}  ·  {Yards:#,0} yd";
}

/// <summary>Where a course is, split for the course list's state filter.</summary>
public static class CoursePlace
{
    /// <summary>
    /// The state (or country) a place is in: what follows its last comma, or all of it if it has none. A US state is
    /// given by its full name whichever way it's written ("Moulton, AL" and "Mississippi" are in Alabama and Mississippi;
    /// "St Andrews, Scotland" in Scotland). Null if there's no place.
    /// </summary>
    public static string? State(string? place)
    {
        if (string.IsNullOrWhiteSpace(place)) return null;
        int comma = place.LastIndexOf(',');
        string state = (comma < 0 ? place : place[(comma + 1)..]).Trim();
        if (state.Length == 0) return null;
        if (UsStates.TryGetValue(state, out var name)) return name;
        return UsStates.Values.FirstOrDefault(n => n.Equals(state, StringComparison.OrdinalIgnoreCase)) ?? state;
    }

    /// <summary>
    /// Whether a course belongs on a list filtered to a state (null = any) and to what's typed in a search box: it's in
    /// that state, and every word typed is in its title or its state's full name (so "Alabama" finds "Moulton, AL").
    /// </summary>
    public static bool Matches(string title, string? place, string? state, string search)
    {
        string? inState = State(place);
        if (state != null && !string.Equals(inState, state, StringComparison.OrdinalIgnoreCase)) return false;
        string text = $"{title} {inState}";
        return search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The two-letter code of the US state a place is in ("AL" for "Moulton, AL" or "Alabama"); null if it isn't in one.</summary>
    public static string? StateCode(string? place) =>
        State(place) is { } state ? UsStates.FirstOrDefault(s => s.Value.Equals(state, StringComparison.OrdinalIgnoreCase)).Key : null;

    /// <summary>The states these places are in, in order, each once.</summary>
    public static List<string> States(IEnumerable<string?> places) =>
        places.Select(State).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

    private static readonly Dictionary<string, string> UsStates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AL"] = "Alabama", ["AK"] = "Alaska", ["AZ"] = "Arizona", ["AR"] = "Arkansas", ["CA"] = "California",
        ["CO"] = "Colorado", ["CT"] = "Connecticut", ["DE"] = "Delaware", ["DC"] = "District of Columbia", ["FL"] = "Florida",
        ["GA"] = "Georgia", ["HI"] = "Hawaii", ["ID"] = "Idaho", ["IL"] = "Illinois", ["IN"] = "Indiana",
        ["IA"] = "Iowa", ["KS"] = "Kansas", ["KY"] = "Kentucky", ["LA"] = "Louisiana", ["ME"] = "Maine",
        ["MD"] = "Maryland", ["MA"] = "Massachusetts", ["MI"] = "Michigan", ["MN"] = "Minnesota", ["MS"] = "Mississippi",
        ["MO"] = "Missouri", ["MT"] = "Montana", ["NE"] = "Nebraska", ["NV"] = "Nevada", ["NH"] = "New Hampshire",
        ["NJ"] = "New Jersey", ["NM"] = "New Mexico", ["NY"] = "New York", ["NC"] = "North Carolina", ["ND"] = "North Dakota",
        ["OH"] = "Ohio", ["OK"] = "Oklahoma", ["OR"] = "Oregon", ["PA"] = "Pennsylvania", ["RI"] = "Rhode Island",
        ["SC"] = "South Carolina", ["SD"] = "South Dakota", ["TN"] = "Tennessee", ["TX"] = "Texas", ["UT"] = "Utah",
        ["VT"] = "Vermont", ["VA"] = "Virginia", ["WA"] = "Washington", ["WV"] = "West Virginia", ["WI"] = "Wisconsin",
        ["WY"] = "Wyoming",
    };
}

/// <summary>The courses on this PC: the ones that came with the app and any downloaded since. Each is loaded on first use, then kept.</summary>
public static class CourseLibrary
{
    /// <summary>A course on the list (<see cref="Pack"/> says where its files are).</summary>
    public sealed class Entry(CoursePack pack)
    {
        private Course? _loaded;
        private readonly object _gate = new();

        private CourseSummary? _summary;
        /// <summary>The course's region once it's known (-1 until then).</summary>
        private volatile int _region = -1;

        public CoursePack Pack { get; } = pack;
        public string Name => Pack.Title;
        public string Description => Pack.Description;

        /// <summary>The course, built the first time it's asked for (safe from any thread). Throws if it can't be built.</summary>
        public Course Load()
        {
            lock (_gate) return _loaded ??= Pack.Load();
        }

        /// <summary>
        /// The course's holes, par and length, for a list of courses (safe from any thread). Read from the map alone, without
        /// the ground and trees, unless the course is loaded already; the course isn't kept. Throws if the map can't be read.
        /// </summary>
        public CourseSummary Summary()
        {
            lock (_gate) return _summary ??= CourseSummary.Of(_loaded ?? Pack.Load(ground: false, trees: false, shapeWater: false));
        }

        /// <summary>
        /// The region the course is drawn as, for choosing its scenery before it's loaded (safe from any thread). The
        /// loaded course's if there is one (waiting for a load under way); otherwise read from its map and ground, beside
        /// any load that starts meanwhile and not in its way. Throws if the course can't be read.
        /// </summary>
        public Region FindRegion()
        {
            if (_region >= 0) return (Region)_region;
            Course? loaded;
            lock (_gate) loaded = _loaded;
            var region = loaded?.Region ?? Pack.FindRegion();
            _region = (int)region;
            return region;
        }
    }

    private static volatile IReadOnlyList<Entry>? _all;

    /// <summary>The courses by name. Until <see cref="Scan"/> is called: those in a <c>courses</c> folder beside the program.</summary>
    public static IReadOnlyList<Entry> All
    {
        get
        {
            if (_all == null) Scan(Path.Combine(AppContext.BaseDirectory, "courses"));
            return _all!;
        }
    }

    /// <summary>
    /// Looks through these folders, each holding a folder per course, and makes that the list. If a course is in more
    /// than one the highest version wins (the earlier folder on a tie). A course that hasn't changed keeps what's loaded.
    /// </summary>
    /// <returns>What's wrong with any folders that were skipped.</returns>
    public static IReadOnlyList<string> Scan(params string[] folders)
    {
        var (packs, problems) = Find(folders);
        var old = _all ?? Array.Empty<Entry>();
        _all = packs.Select(p => old.FirstOrDefault(e => e.Pack == p) ?? new Entry(p)).ToList();
        return problems;
    }

    internal static (IReadOnlyList<CoursePack> Packs, IReadOnlyList<string> Problems) Find(params string[] folders)
    {
        var problems = new List<string>();
        var found = new Dictionary<string, CoursePack>();
        foreach (var root in folders.Where(Directory.Exists))
            foreach (var folder in Directory.GetDirectories(root).OrderBy(f => f, StringComparer.Ordinal))
            {
                if (Path.GetFileName(folder).StartsWith('.')) continue;   // (an install in progress)
                try
                {
                    var pack = CoursePack.Read(folder);
                    if (!found.TryGetValue(pack.Id, out var other) || pack.Version > other.Version) found[pack.Id] = pack;
                }
                catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    problems.Add($"Skipped the course in {folder}: {ex.Message}");
                }
            }
        return (found.Values.OrderBy(p => p.Title, StringComparer.OrdinalIgnoreCase).ToList(), problems);
    }
}
