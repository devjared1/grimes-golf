using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GrimesGolf.Core.Course;

/// <summary>
/// A course's published scorecard, as OpenGolfAPI has it (hole-by-hole par and yardage per tee, the tees' ratings and
/// slopes), saved beside the course as <see cref="FileName"/> so nothing needs the API again. It checks the import
/// (<see cref="ScorecardCheck"/>), and the game shows its tee yardages, ratings and slopes where it fits the course
/// (<see cref="ShownCard"/>; a published course carries a copy in its <c>course.json</c>). The game doesn't play from
/// it, and it isn't part of the course's fingerprint (that is worked out from the loaded holes, which never read it).
/// </summary>
/// <param name="Source">Where it came from ("OpenGolfAPI").</param>
/// <param name="SourceId">The course's id there.</param>
/// <param name="Fetched">When it was fetched (UTC, ISO 8601).</param>
/// <param name="Credit">The credit the data's license asks for.</param>
/// <param name="Match">How the course was matched to ours.</param>
public sealed record Scorecard(
    string Source, string SourceId, string Fetched, string Credit, ScorecardMatchInfo? Match,
    string Name, string? City, string? State, double Lat, double Lng, int? Par, int? Yards,
    string? Architect, int? YearBuilt,
    IReadOnlyList<ScorecardTee> Tees, IReadOnlyList<ScorecardHole> Holes, IReadOnlyList<ScorecardMonth> Climate)
{
    public const string FileName = "scorecard.json";
    public const string OpenGolfApi = "OpenGolfAPI";
    public const string OpenGolfApiCredit = "© OpenStreetMap contributors (ODbL 1.0) via OpenGolfAPI";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter<MatchConfidence>() },
        // (The game reads it too, the iPad's included: see CoreJsonContext.)
        TypeInfoResolver = Storage.CoreJsonContext.Resolver,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>Reads a saved <see cref="FileName"/>. Throws <see cref="InvalidDataException"/> if it can't be read.</summary>
    public static Scorecard Parse(string json)
    {
        try
        {
            var card = JsonSerializer.Deserialize<Scorecard>(json, Options) ?? throw new InvalidDataException("It's empty.");
            // (Lists left out read as empty: the game reads a copy that came off the internet, in a downloaded course.)
            return card with
            {
                Tees = card.Tees ?? [],
                Holes = (card.Holes ?? []).Select(h => h.Yards == null ? h with { Yards = new Dictionary<string, int>() } : h).ToList(),
                Climate = card.Climate ?? [],
            };
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{FileName} can't be read: {ex.Message}");
        }
    }

    /// <summary>
    /// The scorecard in OpenGolfAPI's course detail (<c>GET /api/v1/courses/{id}</c>): its tees, its holes'
    /// par, handicap and yardage per tee color, and its monthly climate normals. Throws <see cref="InvalidDataException"/>
    /// if it isn't a course.
    /// </summary>
    public static Scorecard FromOpenGolfApi(string json, DateTime fetchedUtc, ScorecardMatchInfo? match)
    {
        JsonNode root;
        try { root = JsonNode.Parse(json) ?? throw new InvalidDataException("The answer is empty."); }
        catch (JsonException ex) { throw new InvalidDataException($"The answer isn't JSON: {ex.Message}"); }
        if (root is not JsonObject c || Text(c, "id") is not { } id) throw new InvalidDataException("The answer isn't a course.");

        var tees = new List<ScorecardTee>();
        if (c["tees"] is JsonArray teeList)
            foreach (var t in teeList.OfType<JsonObject>())
                tees.Add(new ScorecardTee(Text(t, "tee_name") ?? Text(t, "tee_color") ?? "?", Text(t, "tee_color")?.ToLowerInvariant(),
                    Text(t, "gender"), Number(t, "course_rating"), Int(t, "slope"), Int(t, "par"), Int(t, "yardage")));

        var holes = new List<ScorecardHole>();
        if (c["holes_data"] is JsonArray holeList)
            foreach (var h in holeList.OfType<JsonObject>())
            {
                if (Int(h, "number") is not { } number) continue;
                var yards = new SortedDictionary<string, int>(StringComparer.Ordinal);
                if (h["yardages"] is JsonObject y)
                    foreach (var (key, value) in y)
                        if (value is JsonValue v && v.TryGetValue(out double d) && d > 0) yards[key.ToLowerInvariant()] = (int)Math.Round(d);
                holes.Add(new ScorecardHole(number, Int(h, "par"), Int(h, "handicap_index"), yards));
            }

        var climate = new List<ScorecardMonth>();
        if (c["climate"]?["monthly"] is JsonArray months)
            foreach (var m in months.OfType<JsonObject>())
                if (Int(m, "month") is { } month)
                    climate.Add(new ScorecardMonth(month, Number(m, "avg_low_f"), Number(m, "avg_high_f"), Number(m, "avg_wind_mph"), Number(m, "avg_precipitation_in")));

        return new Scorecard(OpenGolfApi, id, fetchedUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), OpenGolfApiCredit, match,
            Text(c, "course_name") ?? "?", Text(c, "city"), Text(c, "state"), Number(c, "lat") ?? Number(c, "latitude") ?? 0, Number(c, "lng") ?? Number(c, "longitude") ?? 0,
            Int(c, "par") ?? Int(c, "par_total"), Int(c, "yardage") ?? Int(c, "total_yardage"), Text(c, "architect"), Int(c, "year_built"),
            tees, holes.OrderBy(h => h.Number).ToList(), climate);
    }

    /// <summary>
    /// The tee colors the holes have yardages for: those every hole has first, and among them the longest first (by
    /// their total over the holes). The first is the card's back tees.
    /// </summary>
    public IReadOnlyList<string> TeeKeys()
    {
        var keys = Holes.SelectMany(h => h.Yards.Keys).Distinct().ToList();
        // ("web" is a column of yardages from elsewhere, usually a copy of one of the tees': left out when it is one.)
        var web = Holes.Where(h => h.Yards.ContainsKey("web")).ToList();
        if (web.Count > 0 && keys.Any(k => k != "web" && web.All(h => h.Yards.GetValueOrDefault(k) == h.Yards["web"]))) keys.Remove("web");
        return keys
            .OrderByDescending(k => Holes.Count(h => h.Yards.ContainsKey(k)))
            .ThenByDescending(k => Holes.Sum(h => h.Yards.GetValueOrDefault(k)))
            .ThenBy(k => k, StringComparer.Ordinal).ToList();
    }

    internal static string? Text(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue(out string? s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;

    internal static double? Number(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue(out double d) ? d : o[key] is JsonValue s && s.TryGetValue(out string? t) && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double p) ? p : null;

    internal static int? Int(JsonObject o, string key) => Number(o, key) is { } d ? (int)Math.Round(d) : null;
}

/// <summary>One tee set on the card: its name and color, for whom it's rated, its rating and slope, and its par and length.</summary>
public sealed record ScorecardTee(string Name, string? Color, string? Gender, double? Rating, int? Slope, int? Par, int? Yards);

/// <summary>One hole on the card: its par, handicap (stroke index), and yardage from each tee color.</summary>
public sealed record ScorecardHole(int Number, int? Par, int? Handicap, IReadOnlyDictionary<string, int> Yards);

/// <summary>A month's climate normals at the course (°F, mph, inches).</summary>
public sealed record ScorecardMonth(int Month, double? LowF, double? HighF, double? WindMph, double? PrecipitationIn);

/// <summary>How sure the match between our course and the scorecard's is.</summary>
public enum MatchConfidence { None, Low, Medium, High, Given }

/// <summary>How the scorecard was matched to our course: by name and place, or by an id given by hand.</summary>
public sealed record ScorecardMatchInfo(MatchConfidence Confidence, double NameScore, double DistanceKm, string How);

/// <summary>A course on OpenGolfAPI's lists (the search and state lists), to match ours against.</summary>
public sealed record ScorecardCandidate(string Id, string Name, string? City, string? State, double Lat, double Lng, int? Par, int? Holes)
{
    /// <summary>The courses in a list answer (<c>{"courses": [...], "total": n}</c>), and the total the list has.</summary>
    public static (IReadOnlyList<ScorecardCandidate> Courses, int Total) ParseList(string json)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(json); }
        catch (JsonException ex) { throw new InvalidDataException($"The answer isn't JSON: {ex.Message}"); }
        if (root?["courses"] is not JsonArray list) throw new InvalidDataException("The answer has no list of courses.");
        var courses = new List<ScorecardCandidate>();
        foreach (var c in list.OfType<JsonObject>())
        {
            if (Scorecard.Text(c, "id") is not { } id) continue;
            double? lat = Scorecard.Number(c, "lat") ?? Scorecard.Number(c, "latitude"), lng = Scorecard.Number(c, "lng") ?? Scorecard.Number(c, "longitude");
            if (lat == null || lng == null) continue;
            courses.Add(new ScorecardCandidate(id, Scorecard.Text(c, "course_name") ?? "", Scorecard.Text(c, "city"), Scorecard.Text(c, "state"),
                lat.Value, lng.Value, Scorecard.Int(c, "par") ?? Scorecard.Int(c, "par_total"), Scorecard.Int(c, "holes")));
        }
        int total = root is JsonObject o && Scorecard.Int(o, "total") is { } t ? t : courses.Count;
        return (courses, total);
    }
}

/// <summary>
/// Finds which of OpenGolfAPI's courses is ours: by name (the words that tell courses apart, so "Golf Club" and
/// "Country Club" don't count) and by distance from the middle of our map to where theirs is placed.
/// </summary>
public static class ScorecardMatch
{
    /// <summary>The best candidate and how sure that is, and the next best (often another course of the same club) and how sure that would be.</summary>
    public sealed record Result(ScorecardCandidate Course, ScorecardMatchInfo Info, ScorecardCandidate? RunnerUp, ScorecardMatchInfo? RunnerUpInfo);

    /// <summary>Candidates further than this from our course (km) aren't considered.</summary>
    public const double ReachKm = 25;

    /// <param name="names">What our course is called (its name, its layout's name, its name on the list it was made from).</param>
    /// <param name="holes">Our course's number of holes, and its par: a tie-break between courses of one club.</param>
    public static Result? Best(IEnumerable<string> names, double lat, double lng, int holes, int par, IEnumerable<ScorecardCandidate> candidates)
    {
        var ours = names.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
        var scored = candidates
            .Select(c =>
            {
                double d = DistanceKm(lat, lng, c.Lat, c.Lng);
                double name = ours.Count == 0 ? 0 : ours.Max(n => NameScore(n, c.Name));
                double score = name - d * 0.02 + (c.Holes == holes ? 0.05 : 0) + (c.Par == par ? 0.05 : 0);
                return (Course: c, Distance: d, Name: name, Score: score);
            })
            .Where(s => s.Distance <= ReachKm)
            .OrderByDescending(s => s.Score)
            .ToList();
        if (scored.Count == 0) return null;
        ScorecardMatchInfo Info((ScorecardCandidate Course, double Distance, double Name, double Score) s) =>
            new(Confidence(s.Name, s.Distance), Math.Round(s.Name, 2), Math.Round(s.Distance, 2), "name and place");
        var best = scored[0];
        var info = Info(best);
        var runner = scored.Count > 1 ? scored[1] : default;
        // Two courses of one club named nearly alike (a resort's North and South): the first is a guess between them.
        if (info.Confidence == MatchConfidence.High && runner.Course != null && best.Score - runner.Score < 0.05) info = info with { Confidence = MatchConfidence.Medium };
        return new Result(best.Course, info, runner.Course, runner.Course == null ? null : Info(runner));
    }

    /// <summary>
    /// High: named alike and within 3 km. Medium: named alike within 12 km, named the same within <see cref="ReachKm"/>
    /// (a course placed at its town, say), or half alike within 1 km. Low: partly alike, or nameless but under 1 km.
    /// </summary>
    public static MatchConfidence Confidence(double nameScore, double distanceKm) =>
        nameScore >= 0.6 && distanceKm <= 3 ? MatchConfidence.High
        : (nameScore >= 0.6 && distanceKm <= 12) || (nameScore >= 0.95 && distanceKm <= ReachKm) || (nameScore >= 0.5 && distanceKm <= 1) ? MatchConfidence.Medium
        : (nameScore >= 0.34 && distanceKm <= ReachKm) || distanceKm <= 1 ? MatchConfidence.Low
        : MatchConfidence.None;

    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "golf", "club", "course", "courses", "country", "the", "at", "of", "and", "cc", "gc", "gcc", "g", "c", "resort", "links",
        "municipal", "muni", "public", "private", "inc", "llc", "assn", "association",
    };

    private static readonly Dictionary<string, string> Spelled = new(StringComparer.Ordinal)
    {
        ["mt"] = "mount", ["st"] = "saint", ["ste"] = "sainte", ["ft"] = "fort", ["natl"] = "national", ["cntry"] = "country",
        ["ctry"] = "country", ["hts"] = "heights", ["pt"] = "point", ["lk"] = "lake", ["spgs"] = "springs",
    };

    /// <summary>
    /// How alike two course names are, 0 to 1: the share of the words that tell courses apart that both have (a name
    /// that is all common words is compared whole). A word counts as shared when one is the start of the other
    /// ("Hill" and "Hilltm"), and names that are the same run together ("SentryWorld", "Sentry World") score 1.
    /// One whose words are all in the other scores at least 0.8.
    /// </summary>
    public static double NameScore(string a, string b)
    {
        var (ta, ca) = Words(a);
        var (tb, cb) = Words(b);
        bool telling = ca.Count > 0 && cb.Count > 0;
        var x = (telling ? ca : ta).Distinct().ToList();
        var y = (telling ? cb : tb).Distinct().ToList();
        if (x.Count == 0 || y.Count == 0) return 0;
        if (string.Concat(x) == string.Concat(y)) return 1;
        static bool Shared(string w, List<string> other) =>
            other.Any(o => o == w || (Math.Min(o.Length, w.Length) >= 4 && (o.StartsWith(w, StringComparison.Ordinal) || w.StartsWith(o, StringComparison.Ordinal))));
        int inY = x.Count(w => Shared(w, y)), inX = y.Count(w => Shared(w, x));
        double dice = (double)(inY + inX) / (x.Count + y.Count);
        if (inY == x.Count || inX == y.Count) dice = Math.Max(dice, 0.8);
        return dice;
    }

    /// <summary>A name's words in order: all of them, and those that tell courses apart.</summary>
    private static (List<string> All, List<string> Telling) Words(string name)
    {
        var sb = new StringBuilder();
        foreach (char ch in name.ToLowerInvariant().Replace("&", " and ").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (ch is '\'' or '’') continue;   // (St. Andrew's = St Andrews)
            sb.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
        }
        var all = new List<string>();
        foreach (var w in sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            // (A lone "s" is an apostrophe written as a space: "Payne S Valley" is Payne's.)
            if (w == "s" && all.Count > 0) { all[^1] += "s"; continue; }
            all.Add(Spelled.GetValueOrDefault(w, w));
        }
        return (all, all.Where(w => !Common.Contains(w)).ToList());
    }

    /// <summary>Great-circle distance, km.</summary>
    public static double DistanceKm(double lat1, double lng1, double lat2, double lng2)
    {
        const double r = 6371;
        double p1 = lat1 * Math.PI / 180, p2 = lat2 * Math.PI / 180, dp = p2 - p1, dl = (lng2 - lng1) * Math.PI / 180;
        double h = Math.Sin(dp / 2) * Math.Sin(dp / 2) + Math.Cos(p1) * Math.Cos(p2) * Math.Sin(dl / 2) * Math.Sin(dl / 2);
        return 2 * r * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }
}

/// <summary>
/// Checks our import of a course against its scorecard, hole by hole: the pars, the lengths (ours measured the way the
/// game measures a hole, along its line of play: <see cref="Hole.LengthYards"/>), and holes that are probably out of
/// order (whose length fits another number on the card much better, or a whole course numbered from the wrong hole).
/// </summary>
public static class ScorecardCheck
{
    /// <summary>One of our holes, measured: its par, its length from its own (back) tee, and from each of its mapped tees, longest first.</summary>
    public sealed record OurHole(int Number, int Par, double Yards, IReadOnlyList<double> TeeYards);

    /// <summary>
    /// Our course's holes as the check compares them: each hole's length along its line from its own tee (the blue
    /// tees, <see cref="Hole.LengthYards"/>), and from each of its mapped tee boxes as the game would play it from
    /// there (<see cref="TeeBoxes.For"/>, <see cref="TeeBoxes.Play(Hole, TeeOption)"/>).
    /// </summary>
    public static IReadOnlyList<OurHole> Measure(Course course) =>
        course.Holes.Select(h => new OurHole(h.Number, h.Par, h.LengthYards,
            TeeBoxes.For(h, course.Holes).Select(t => TeeBoxes.Play(h, t).LengthYards).OrderByDescending(y => y).ToList())).ToList();

    /// <summary>A hole's length is off when it differs from the card's by more than this many yards and <see cref="LengthShare"/> of the card's.</summary>
    public const double LengthYards = 30, LengthShare = 0.10;

    /// <summary>What's wrong with a hole, if anything.</summary>
    [Flags]
    public enum Problem { None = 0, Par = 1, Length = 2, OutOfOrder = 4, Missing = 8 }

    /// <summary>
    /// One hole compared. <paramref name="CardYards"/> is the card's back tee (its longest set); <paramref name="Tees"/>
    /// has, for each tee color on the card, its yardage and the nearest of our tees' lengths to it.
    /// <paramref name="FitsHole"/> is the card's hole our length fits much better, when it's out of order.
    /// </summary>
    public sealed record HoleRow(int Number, int? Par, int? CardPar, double? Yards, int? CardYards,
        IReadOnlyList<(string Tee, int CardYards, double? Ours)> Tees, int? FitsHole, Problem Problems)
    {
        public double? Difference => Yards is { } y && CardYards is { } c ? y - c : null;
    }

    /// <summary>
    /// The whole comparison. <paramref name="Shift"/> is set when our holes fit the card much better numbered from
    /// another hole (ours n is the card's n + Shift, round the course: 9 on an 18-hole course is its nines swapped).
    /// <paramref name="Doubtful"/> is set when the card doesn't look like our course at all (most pars disagree, or the
    /// lengths are typically a quarter out, and no shift explains it): then the card is more likely wrong (another
    /// course of the club, a card mixed up on OpenGolfAPI's side) than our import. A card whose lengths fit hole by hole
    /// is ours, whatever its pars say. <paramref name="ParsUnusable"/> is set when the card's pars can't be right by
    /// the card's own word (see <see cref="ParsUsable"/>); they aren't compared then.
    /// </summary>
    public sealed record Report(IReadOnlyList<HoleRow> Holes, int OurHoles, int CardHoles, int? OurPar, int? CardPar, string? BackTee, int? Shift, bool Doubtful = false,
        bool ParsUnusable = false)
    {
        public int ParMismatches => Holes.Count(h => h.Problems.HasFlag(Problem.Par));
        public int LengthsOff => Holes.Count(h => h.Problems.HasFlag(Problem.Length));
        public int OutOfOrder => Holes.Count(h => h.Problems.HasFlag(Problem.OutOfOrder));
        public int Compared => Holes.Count(h => h.Difference != null);
        /// <summary>The mean difference in length from the card's back tees, yd (ours longer is positive).</summary>
        public double? MeanDifference => Compared == 0 ? null : Holes.Where(h => h.Difference != null).Average(h => h.Difference!.Value);
        public double? MeanAbsDifference => Compared == 0 ? null : Holes.Where(h => h.Difference != null).Average(h => Math.Abs(h.Difference!.Value));
        /// <summary>How much needs a look: pars and out-of-order holes count double, a shifted course a lot.</summary>
        public int Severity => 2 * ParMismatches + 2 * OutOfOrder + LengthsOff + (Shift != null ? 6 : 0) + (OurHoles != CardHoles ? 3 : 0);
    }

    public static Report Compare(IReadOnlyList<OurHole> ours, Scorecard card)
    {
        var keys = card.TeeKeys();
        string? back = keys.FirstOrDefault();
        var cardHoles = card.Holes.GroupBy(h => h.Number).ToDictionary(g => g.Key, g => g.First());
        int? CardYards(int number) => back != null && cardHoles.TryGetValue(number, out var h) && h.Yards.TryGetValue(back, out int y) ? y : null;

        bool parsUsable = ParsUsable(ours, card);
        var rows = new List<HoleRow>();
        foreach (var o in ours)
        {
            cardHoles.TryGetValue(o.Number, out var c);
            if (c == null) { rows.Add(new HoleRow(o.Number, o.Par, null, o.Yards, null, [], null, Problem.Missing)); continue; }
            int? cy = CardYards(o.Number);
            var problems = Problem.None;
            if (parsUsable && c.Par is { } cp && cp != o.Par) problems |= Problem.Par;
            if (cy is { } y && Off(o.Yards, y)) problems |= Problem.Length;
            int? fits = null;
            if (cy is { } own && Misfit(o.Yards, own) > 0.12)
            {
                // The card's hole this length fits best, if it fits that one far better (and its par is ours).
                var better = ours.Select(x => x.Number).Where(n => n != o.Number)
                    .Select(n => (Number: n, Yards: CardYards(n), Par: cardHoles.TryGetValue(n, out var ch) ? ch.Par : null))
                    .Where(x => x.Yards != null && (!parsUsable || x.Par == null || x.Par == o.Par))
                    .Select(x => (x.Number, Misfit: Misfit(o.Yards, x.Yards!.Value)))
                    .OrderBy(x => x.Misfit).FirstOrDefault();
                if (better.Number != 0 && better.Misfit < 0.05 && better.Misfit < Misfit(o.Yards, own) / 3)
                {
                    fits = better.Number;
                    problems |= Problem.OutOfOrder;
                }
            }
            var tees = keys.Where(k => c.Yards.ContainsKey(k))
                .Select(k => (Tee: k, CardYards: c.Yards[k], Ours: o.TeeYards.Count == 0 ? (double?)null : o.TeeYards.MinBy(t => Math.Abs(t - c.Yards[k]))))
                .ToList();
            rows.Add(new HoleRow(o.Number, o.Par, c.Par, o.Yards, cy, tees, fits, problems));
        }
        foreach (var c in card.Holes.Where(c => ours.All(o => o.Number != c.Number)))
            rows.Add(new HoleRow(c.Number, null, c.Par, null, CardYards(c.Number), [], null, Problem.Missing));

        int? cardPar = card.Holes.Count > 0 && card.Holes.All(h => h.Par != null) ? card.Holes.Sum(h => h.Par!.Value) : card.Par;
        int? shift = Shifted(ours, CardYards);
        var both = rows.Where(r => r.Par != null && r.CardPar != null).ToList();
        var misfits = rows.Where(r => r.Yards != null && r.CardYards != null).Select(r => Misfit(r.Yards!.Value, r.CardYards!.Value)).Order().ToList();
        // (Lengths that fit hole by hole, over most of a round, don't happen by chance.)
        bool lengthsFit = misfits.Count >= 9 && misfits.Count * 2 > ours.Count && misfits[misfits.Count / 2] < 0.05
            && rows.Count(r => r.Problems.HasFlag(Problem.Length)) * 5 <= misfits.Count;
        bool doubtful = shift == null && both.Count > 0 && !lengthsFit
            && ((parsUsable && both.Count(r => r.Par != r.CardPar) * 2 > both.Count) || (misfits.Count > 0 && misfits[misfits.Count / 2] > 0.25));
        return new Report(rows.OrderBy(r => r.Number).ToList(), ours.Count, card.Holes.Count, ours.Count == 0 ? null : ours.Sum(o => o.Par), cardPar, back,
            shift, doubtful, !parsUsable);
    }

    /// <summary>
    /// Whether the card's pars can be compared. OpenGolfAPI fills some courses' in with the same par for every hole, or
    /// with pars that add up to far more than the par it rates the course's own tees at; neither says anything of ours.
    /// </summary>
    private static bool ParsUsable(IReadOnlyList<OurHole> ours, Scorecard card)
    {
        var numbers = ours.Select(o => o.Number).ToHashSet();
        var pars = card.Holes.Where(h => numbers.Contains(h.Number) && h.Par != null).Select(h => h.Par!.Value).ToList();
        if (pars.Count < 18) return true;
        if (pars.Distinct().Count() == 1) return false;
        var rated = card.Tees.Where(t => t.Par is >= 54 and <= 80).Select(t => t.Par!.Value).ToList();
        return rated.Count == 0 || rated.Min(p => Math.Abs(p - pars.Sum())) <= 3;
    }

    /// <summary>Whether our length (yd) is off the card's: by more than <see cref="LengthYards"/> and <see cref="LengthShare"/> of it.</summary>
    public static bool IsOff(double ours, int card) => Off(ours, card);

    private static bool Off(double ours, int card) => Math.Abs(ours - card) > Math.Max(LengthYards, LengthShare * card);

    private static double Misfit(double ours, int card) => Math.Abs(ours - card) / Math.Max(card, 100);

    /// <summary>
    /// The shift (1 to n - 1) under which our holes fit the card far better than as numbered (under half the error,
    /// most holes within the length allowance), when the course as numbered is mostly off. Null if none.
    /// </summary>
    private static int? Shifted(IReadOnlyList<OurHole> ours, Func<int, int?> cardYards)
    {
        int n = ours.Count;
        if (n < 6) return null;
        var numbers = ours.Select(o => o.Number).ToList();
        (double Error, int Fit) Score(int shift)
        {
            double error = 0;
            int fit = 0, counted = 0;
            for (int i = 0; i < n; i++)
            {
                if (cardYards(numbers[(i + shift) % n]) is not { } y) continue;
                double e = Misfit(ours[i].Yards, y);
                error += e;
                counted++;
                if (!Off(ours[i].Yards, y)) fit++;
            }
            return (counted == 0 ? double.MaxValue : error / counted, fit);
        }
        var asIs = Score(0);
        if (asIs.Fit > n / 2) return null;
        var best = Enumerable.Range(1, n - 1).Select(s => (Shift: s, Score: Score(s))).MinBy(s => s.Score.Error);
        return best.Score.Error < asIs.Error / 2 && best.Score.Fit >= n * 2 / 3 ? best.Shift : null;
    }
}
