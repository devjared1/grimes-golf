using System.Globalization;
using System.Net;
using System.Text;
using GrimesGolf.Core.Course;

/// <summary>
/// The <c>scorecard</c> command: matches local courses to their OpenGolfAPI course, fetches the scorecard once and
/// saves it beside the course (<see cref="Scorecard.FileName"/>), and checks our import against it
/// (<see cref="ScorecardCheck"/>). Requests go one at a time with a pause between, under a generic user agent, and
/// every answer is kept in a cache folder beside the courses, so running it again asks the API for nothing new.
/// </summary>
static class Scorecards
{
    public static int Run(string[] args)
    {
        string? id = null, report = null, target = null;
        bool all = false, rematch = false, offline = false, matchOnly = false, nearby = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--all": all = true; break;
                case "--rematch": rematch = true; break;
                case "--offline": offline = true; break;
                case "--match-only": matchOnly = true; break;
                case "--nearby": nearby = true; break;
                case "--id" when i + 1 < args.Length: id = args[++i]; break;
                case "--report" when i + 1 < args.Length: report = args[++i]; break;
                default:
                    if (target != null || args[i].StartsWith("--")) return Usage();
                    target = args[i];
                    break;
            }
        }
        if (target == null || (all && (id != null || nearby))) return Usage();
        string root = all ? target : Path.GetDirectoryName(Path.GetFullPath(target))!;
        var api = new OpenGolfApi(Path.Combine(root, ".opengolfapi"), offline);
        var lists = BucketList.Read(Path.Combine(root, "bucket-list.csv"));

        if (nearby) return Nearby(target, api, lists);

        if (!all)
        {
            var result = One(target, id, rematch, matchOnly, tryRunnerUp: !matchOnly, api, lists);
            Print(result, detail: true);
            if (report != null) WriteReport(report, Summary([result], api));
            return result.Error == null ? 0 : 1;
        }

        var (packs, problems) = CourseLibrary.Find(root);
        foreach (var problem in problems) Console.Error.WriteLine(problem);
        var results = new List<Result>();
        foreach (var pack in packs.OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            var r = One(pack.Folder, null, rematch, matchOnly, tryRunnerUp: false, api, lists);
            results.Add(r);
            Print(r, detail: false);
        }
        // The second pass: courses whose card has no holes, or doesn't look like the course, try the next best match (see One).
        if (!matchOnly)
            for (int i = 0; i < results.Count; i++)
                if (results[i].Card is { Holes.Count: 0 } || results[i].Check is { Doubtful: true })
                {
                    var r = One(packs.First(p => p.Id == results[i].Id).Folder, null, rematch: false, matchOnly, tryRunnerUp: true, api, lists);
                    if (r.Card != null && r.Card.SourceId != results[i].Card!.SourceId) { Console.Write("  (second try) "); Print(r, detail: false); }
                    if (r.Error == null) results[i] = r;
                }
        string summary = Summary(results, api);
        if (report != null) { WriteReport(report, summary); Console.WriteLine($"Report written to {report}"); }
        else Console.WriteLine(summary);
        return 0;
    }

    /// <summary>The line in a report under which what's written by hand is kept when the report is made again.</summary>
    const string ByHand = "<!-- Written by hand from here on: kept when the report is made again. -->";

    static void WriteReport(string file, string summary)
    {
        string kept = "";
        if (File.Exists(file) && File.ReadAllText(file) is var old && old.IndexOf(ByHand, StringComparison.Ordinal) is >= 0 and var at) kept = Environment.NewLine + old[at..];
        File.WriteAllText(file, summary.TrimEnd() + Environment.NewLine + kept);
    }

    static int Usage()
    {
        Console.Error.WriteLine("Usage: scorecard <course folder> [--id <OpenGolfAPI id>] [--rematch] [--offline] [--match-only] [--nearby] [--report <file.md>]  |  scorecard --all <folder of courses> [--rematch] [--offline] [--match-only] [--report <file.md>]");
        return 2;
    }

    /// <summary>What happened to one course: its match (or why there's none), and the check if there's a scorecard.</summary>
    sealed record Result(string Id, string Title, ScorecardMatch.Result? Match, Scorecard? Card, ScorecardCheck.Report? Check, string? Note, string? Error)
    {
        /// <summary>What the game shows from the card (null if nothing: see <see cref="ShownCard"/>).</summary>
        public ShownCard? Shown { get; init; }
    }

    static Result One(string folder, string? givenId, bool rematch, bool matchOnly, bool tryRunnerUp, OpenGolfApi api, Dictionary<string, string> lists)
    {
        CoursePack pack;
        Course course;
        try
        {
            pack = CoursePack.Read(folder);
            course = pack.Load(ground: false, trees: false, shapeWater: false);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or System.Xml.XmlException)
        {
            return new Result(Path.GetFileName(folder), folder, null, null, null, null, $"doesn't load: {ex.Message}");
        }
        try
        {
            string saved = Path.Combine(folder, Scorecard.FileName);
            Scorecard? card = null;
            ScorecardMatch.Result? match = null;
            string? note = null;
            if (File.Exists(saved))
            {
                // (A card chosen by hand stays through --rematch: only another --id replaces it.)
                var old = Scorecard.Parse(File.ReadAllText(saved));
                if (givenId == null ? !rematch || old.Match?.Confidence == MatchConfidence.Given : givenId == old.SourceId) card = old;
            }
            if (card == null && givenId != null)
            {
                card = Fetch(api, givenId, new ScorecardMatchInfo(MatchConfidence.Given, 0, 0, "id given"));
                // (How far it is from our map, and how alike the names are, for the record.)
                if (course.Frame is { } f)
                    card = card with { Match = card.Match! with { DistanceKm = Math.Round(ScorecardMatch.DistanceKm(f.Lat0, f.Lon0, card.Lat, card.Lng), 2), NameScore = Math.Round(ScorecardMatch.NameScore(pack.Name, card.Name), 2) } };
                File.WriteAllText(saved, card.ToJson());
            }
            else if (card == null)
            {
                if (course.Frame is not { } frame) return new Result(pack.Id, pack.Title, null, null, null, null, "has no place on the map to match by");
                match = Match(pack, course, frame, api, lists);
                if (match == null) note = "no course on OpenGolfAPI within 25 km";
                else if (match.Info.Confidence < MatchConfidence.Medium)
                    note = $"no sure match (nearest likely: \"{match.Course.Name}\", {match.Course.City}, {match.Info.DistanceKm:0.0} km, id {match.Course.Id}; pass --id to use it)";
                else if (matchOnly)
                    note = $"{match.Info.Confidence.ToString().ToLowerInvariant()} match: \"{match.Course.Name}\", {match.Course.City}, name {match.Info.NameScore:0.00}, {match.Info.DistanceKm:0.0} km, id {match.Course.Id}" +
                        (match.RunnerUp is { } u ? $" (next: \"{u.Name}\")" : "");
                else
                {
                    card = Fetch(api, match.Course.Id, match.Info);
                    File.WriteAllText(saved, card.ToJson());
                }
            }
            // OpenGolfAPI often has a club twice (once from the map, once from a scorecard), and only one has the holes;
            // and a club of several courses (which we may have split into several) matches each of ours alike. When
            // the card matched has no holes, or doesn't look like our course, the next best match is tried, and kept if
            // it fits better (on a second pass, so that every course gets its first match before the day's allowance
            // goes on second tries).
            var measured = ScorecardCheck.Measure(course);
            var check = card == null ? null : ScorecardCheck.Compare(measured, card);
            if (tryRunnerUp && card != null && (card.Holes.Count == 0 || check!.Doubtful) && card.Match?.Confidence != MatchConfidence.Given && course.Frame is { } at
                && Match(pack, course, at, api, lists) is { RunnerUp: { } next, RunnerUpInfo: { Confidence: >= MatchConfidence.Medium } nextInfo } && next.Id != card.SourceId)
            {
                string why = card.Holes.Count == 0 ? "has no holes" : "doesn't look like this course";
                var other = Fetch(api, next.Id, nextInfo with { How = $"name and place (the first match, {card.SourceId}, {why})" });
                var otherCheck = ScorecardCheck.Compare(measured, other);
                bool better = other.Holes.Count > 0 && (card.Holes.Count == 0 || (!otherCheck.Doubtful && otherCheck.Severity < check!.Severity
                    && (otherCheck.CardHoles == otherCheck.OurHoles || check.CardHoles != check.OurHoles)));
                if (better)
                {
                    (card, check) = (other, otherCheck);
                    File.WriteAllText(saved, card.ToJson());
                }
            }
            return new Result(pack.Id, pack.Title, match, card, check, note, null) { Shown = card == null ? null : ShownCard.For(card, course) };
        }
        catch (QuotaException ex)
        {
            return new Result(pack.Id, pack.Title, null, null, null, null, ex.Message);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or HttpRequestException or TaskCanceledException)
        {
            return new Result(pack.Id, pack.Title, null, null, null, null, ex.Message);
        }
    }

    /// <summary>
    /// Every course on OpenGolfAPI near ours (or named like it), checked against our holes, the best fit first: for
    /// finding the right card by hand (then <c>--id</c>). Nothing is saved but the answers, in the cache.
    /// </summary>
    static int Nearby(string folder, OpenGolfApi api, Dictionary<string, string> lists)
    {
        var pack = CoursePack.Read(folder);
        var course = pack.Load(ground: false, trees: false, shapeWater: false);
        if (course.Frame is not { } frame) { Console.Error.WriteLine($"{pack.Id}: has no place on the map to match by"); return 1; }
        var names = new List<string> { pack.Name, pack.Title, $"{pack.Name} {pack.Layout}" };
        if (lists.TryGetValue(pack.Id, out var listed)) names.Add(listed);
        var measured = ScorecardCheck.Measure(course);
        try
        {
            var near = Candidates(api, CoursePlace.StateCode(pack.Place), frame.Lat0, frame.Lon0)
                .Select(c => (Course: c, Km: ScorecardMatch.DistanceKm(frame.Lat0, frame.Lon0, c.Lat, c.Lng), Name: names.Max(n => ScorecardMatch.NameScore(n, c.Name))))
                .Where(c => c.Km <= 3 || (c.Km <= ScorecardMatch.ReachKm && c.Name >= 0.5))
                .OrderByDescending(c => c.Name - c.Km * 0.05).Take(10).ToList();
            var fits = new List<(string Line, double Order)>();
            foreach (var (c, km, name) in near)
            {
                var card = Fetch(api, c.Id, new ScorecardMatchInfo(MatchConfidence.Low, name, km, "nearby"));
                var check = ScorecardCheck.Compare(measured, card);
                string line = $"  {c.Id}  \"{c.Name}\", {c.City}  name {name:0.00}, {km:0.0} km  holes {check.OurHoles}/{check.CardHoles}  par {check.OurPar}/{check.CardPar}  " +
                    $"pars off {check.ParMismatches}, lengths off {check.LengthsOff}, out of order {check.OutOfOrder}, |difference| {check.MeanAbsDifference:0} yd" +
                    $"{(check.Shift is { } s ? $", numbered {s} holes out" : "")}{(check.Doubtful ? ", doubtful" : "")}{(ShownCard.For(card with { Match = card.Match! with { Confidence = MatchConfidence.Given } }, course) is { } shown ? $", would show {shown.Tees.Count} tees" : "")}";
                fits.Add((line, check.Compared == 0 ? double.MaxValue : check.MeanAbsDifference!.Value + 20 * check.ParMismatches));
            }
            Console.WriteLine($"{pack.Id}: \"{pack.Title}\", {pack.Place}: {near.Count} courses near or named like it ({api.Requests} requests)");
            foreach (var f in fits.OrderBy(f => f.Order)) Console.WriteLine(f.Line);
            return 0;
        }
        catch (Exception ex) when (ex is QuotaException or InvalidDataException or IOException or HttpRequestException or TaskCanceledException)
        {
            Console.Error.WriteLine($"{pack.Id}: {ex.Message}");
            return 1;
        }
    }

    /// <summary>Our course's best match on OpenGolfAPI, by its names (course.json's, its layout's, the list it was made from) and the middle of its map.</summary>
    static ScorecardMatch.Result? Match(CoursePack pack, Course course, GeoFrame frame, OpenGolfApi api, Dictionary<string, string> lists)
    {
        // (One of a club's courses that has a name of its own goes by that, with or without the club's: by the club's name
        // alone every one of them would match the club's first card alike.)
        var names = new List<string>();
        if (pack.Part > 0 && pack.Layout.Length > 0 && !pack.Layout.StartsWith("Holes ", StringComparison.Ordinal) && !pack.Layout.StartsWith("Course ", StringComparison.Ordinal))
            names.AddRange([pack.Layout, $"{pack.Name} {pack.Layout}"]);
        else
        {
            names.Add(pack.Name);
            if (lists.TryGetValue(pack.Id, out var listed)) names.Add(listed);
        }
        var candidates = Candidates(api, CoursePlace.StateCode(pack.Place), frame.Lat0, frame.Lon0);
        return ScorecardMatch.Best(names, frame.Lat0, frame.Lon0, course.Holes.Count, course.Holes.Sum(h => h.Par), candidates);
    }

    static Scorecard Fetch(OpenGolfApi api, string id, ScorecardMatchInfo info)
    {
        var (json, fetched) = api.Get($"/api/v1/courses/{Uri.EscapeDataString(id)}");
        return Scorecard.FromOpenGolfApi(json, fetched, info);
    }

    /// <summary>The courses to match against: the whole state's list (a page of 500 at a time), or those within 15 miles where the state isn't known.</summary>
    static List<ScorecardCandidate> Candidates(OpenGolfApi api, string? state, double lat, double lng)
    {
        var all = new List<ScorecardCandidate>();
        if (state == null)
        {
            var (json, _) = api.Get(string.Create(CultureInfo.InvariantCulture, $"/api/v1/courses/search?lat={lat:0.####}&lng={lng:0.####}&radius_mi=15&limit=100"));
            all.AddRange(ScorecardCandidate.ParseList(json).Courses);
            return all;
        }
        for (int offset = 0; ; offset += 500)
        {
            var (json, _) = api.Get($"/api/v1/courses/state/{state}?limit=500&offset={offset}");
            var (page, total) = ScorecardCandidate.ParseList(json);
            all.AddRange(page);
            if (page.Count == 0 || offset + 500 >= total) break;
        }
        return all;
    }

    static void Print(Result r, bool detail)
    {
        if (r.Error != null) { Console.WriteLine($"{r.Id}: {r.Error}"); return; }
        if (r.Card == null) { Console.WriteLine($"{r.Id}: {r.Note}"); return; }
        var c = r.Check!;
        var m = r.Card.Match;
        string how = m == null ? "" : m.Confidence == MatchConfidence.Given ? " (id given)" : $" ({m.Confidence.ToString().ToLowerInvariant()}: name {m.NameScore:0.00}, {m.DistanceKm:0.0} km)";
        Console.WriteLine($"{r.Id}: \"{r.Card.Name}\", {r.Card.City}, {r.Card.State}{how}  holes {c.OurHoles}/{c.CardHoles}  par {c.OurPar}/{c.CardPar}  " +
            $"pars off {c.ParMismatches}, lengths off {c.LengthsOff}, out of order {c.OutOfOrder}{(c.Shift is { } s ? $", numbered {s} holes out" : "")}{(c.Doubtful ? ", card doubtful" : "")}{(c.ParsUnusable ? ", card's pars unusable" : "")}" +
            (c.MeanDifference is { } d ? $", length vs {c.BackTee} {Signed(d)} yd a hole" : ""));
        if (!detail) return;
        Console.WriteLine($"  Card: {Scorecard.OpenGolfApi} {r.Card.SourceId}, fetched {r.Card.Fetched}; {r.Card.Credit}");
        foreach (var t in r.Card.Tees)
            Console.WriteLine($"  Tee {t.Name} ({t.Gender ?? "?"}): {t.Yards?.ToString() ?? "?"} yd, par {t.Par?.ToString() ?? "?"}, rating {t.Rating?.ToString("0.0", CultureInfo.InvariantCulture) ?? "?"}, slope {t.Slope?.ToString() ?? "?"}");
        foreach (var h in c.Holes)
        {
            string tees = string.Join("  ", h.Tees.Select(t => $"{t.Tee} {t.CardYards}{(t.Ours is { } o ? $"/{o:0}" : "")}"));
            var flags = new List<string>();
            if (h.Problems.HasFlag(ScorecardCheck.Problem.Par)) flags.Add($"par {h.Par} vs {h.CardPar}");
            if (h.Problems.HasFlag(ScorecardCheck.Problem.Length)) flags.Add($"length {Signed(h.Difference!.Value)} yd");
            if (h.FitsHole is { } f) flags.Add($"fits the card's hole {f}");
            if (h.Problems.HasFlag(ScorecardCheck.Problem.Missing)) flags.Add(h.Yards == null ? "not on our course" : "not on the card");
            Console.WriteLine($"  Hole {h.Number,2}: par {h.Par?.ToString() ?? "-"}/{h.CardPar?.ToString() ?? "-"}  {(h.Yards is { } y ? $"{y,4:0}" : "   -")}/{h.CardYards?.ToString() ?? "-",-4} yd   {tees}{(flags.Count > 0 ? "   <-- " + string.Join("; ", flags) : "")}");
        }
        Console.WriteLine("  (Lengths are ours/the card's; for each tee on the card, its yardage/the nearest of our mapped tees.)");
        if (r.Shown == null) Console.WriteLine("  The game shows nothing from this card (not matched surely, or it doesn't fit the course).");
        else
            foreach (var (color, t) in r.Shown.Tees)
                Console.WriteLine($"  The game shows our {color.ToString().ToLowerInvariant()} tees as the card's {t.Name} ({t.Key}): yardages on {t.Holes.Count} holes{(t.RatingText.Length > 0 ? ", " + t.RatingText.ToLowerInvariant() : "")}");
    }

    static string Summary(IReadOnlyList<Result> results, OpenGolfApi api)
    {
        var sb = new StringBuilder();
        var checkedOnes = results.Where(r => r.Check != null).ToList();
        var byConfidence = checkedOnes.GroupBy(r => r.Card!.Match?.Confidence ?? MatchConfidence.Given).OrderByDescending(g => g.Key).Select(g => $"{g.Count()} {g.Key.ToString().ToLowerInvariant()}");
        sb.AppendLine("# Scorecard check (OpenGolfAPI)");
        sb.AppendLine();
        sb.AppendLine($"Made by `CourseTool scorecard --all` on {DateTime.UtcNow:yyyy-MM-dd}. Scorecards: {Scorecard.OpenGolfApiCredit}.");
        sb.AppendLine("Our lengths are measured the way the game measures a hole (along its line, from the hole's own tee, which is the");
        sb.AppendLine("back tee); the card's are its longest tee set. A length is off past 30 yd and 10%; a hole is out of order when its");
        sb.AppendLine("length fits another hole on the card (of the same par) far better than its own.");
        sb.AppendLine();
        sb.AppendLine($"- Courses: {results.Count}");
        sb.AppendLine($"- Matched and checked: {checkedOnes.Count} ({string.Join(", ", byConfidence)})");
        int unsure = results.Count(r => r.Card == null && r.Error == null && r.Match != null);
        sb.AppendLine($"- Matched only loosely (not fetched; give `--id` to use the guess): {unsure}");
        sb.AppendLine($"- No course on OpenGolfAPI near: {results.Count(r => r.Card == null && r.Error == null && r.Match == null)}");
        var quota = results.Where(r => r.Error != null && r.Error.StartsWith(QuotaException.Prefix)).ToList();
        if (quota.Count > 0) sb.AppendLine($"- Not reached (the API's daily allowance ran out; run it again after it resets): {quota.Count}");
        var failed = results.Where(r => r.Error != null && !r.Error.StartsWith(QuotaException.Prefix)).ToList();
        if (failed.Count > 0) sb.AppendLine($"- Failed: {failed.Count}");
        var holed = checkedOnes.Where(r => r.Check!.CardHoles > 0).ToList();
        sb.AppendLine($"- Cards with hole-by-hole data: {holed.Count}; without (tees and totals only): {checkedOnes.Count - holed.Count}");
        var doubtful = holed.Where(r => r.Check!.Doubtful).ToList();
        sb.AppendLine($"- Cards that don't look like our course at all (most pars disagree, or lengths a quarter out; left out of what follows): {doubtful.Count}");
        var withHoles = holed.Where(r => !r.Check!.Doubtful).ToList();
        sb.AppendLine($"- Cards whose pars can't be right (the same for every hole, or far from the par its own tees are rated at), so only lengths are checked: {withHoles.Count(r => r.Check!.ParsUnusable)}");
        var parOff = withHoles.Where(r => r.Check!.ParMismatches > 0).ToList();
        sb.AppendLine($"- Disagree on par on at least one hole: {parOff.Count} ({parOff.Sum(r => r.Check!.ParMismatches)} holes)");
        sb.AppendLine($"- With holes probably out of order: {withHoles.Count(r => r.Check!.OutOfOrder > 0 || r.Check.Shift != null)}");
        sb.AppendLine($"- With a different number of holes from the card: {withHoles.Count(r => r.Check!.OurHoles != r.Check.CardHoles)}");
        var shown = checkedOnes.Where(r => r.Shown != null).ToList();
        sb.AppendLine($"- Whose card the game shows (tee yardages, rating and slope): {shown.Count}; with all three of our tees fitted to the card's: {shown.Count(r => r.Shown!.Tees.Count == 3)}");
        var diffs = withHoles.SelectMany(r => r.Check!.Holes).Where(h => h.Difference != null).Select(h => h.Difference!.Value).ToList();
        if (diffs.Count > 0)
            sb.AppendLine($"- Hole lengths, ours minus the card's back tees, over {diffs.Count} holes: median {Signed(Median(diffs))} yd, mean |difference| {diffs.Average(Math.Abs):0} yd; off by more than the allowance: {withHoles.Sum(r => r.Check!.LengthsOff)} holes");
        sb.AppendLine($"- API requests this run: {api.Requests} (the rest came from the cache){(api.Remaining is { } left ? $"; allowance left today: {left}" : "")}");
        sb.AppendLine();

        string Row(Result r)
        {
            var c = r.Check!;
            var specifics = new List<string>();
            if (c.OurHoles != c.CardHoles) specifics.Add($"{c.OurHoles} holes vs {c.CardHoles}");
            if (c.Shift is { } s) specifics.Add($"fits the card numbered {s} holes on{(s * 2 == c.OurHoles ? " (nines swapped)" : "")}");
            var pars = c.Holes.Where(h => h.Problems.HasFlag(ScorecardCheck.Problem.Par)).Select(h => $"{h.Number}: {h.Par} vs {h.CardPar}").ToList();
            if (pars.Count > 0) specifics.Add("par " + string.Join(", ", pars));
            var order = c.Holes.Where(h => h.FitsHole != null).Select(h => $"{h.Number}→{h.FitsHole}").ToList();
            if (order.Count > 0) specifics.Add("fits another hole: " + string.Join(", ", order));
            var lengths = c.Holes.Where(h => h.Problems.HasFlag(ScorecardCheck.Problem.Length)).OrderByDescending(h => Math.Abs(h.Difference!.Value)).Take(4)
                .Select(h => $"{h.Number}: {h.Yards:0} vs {h.CardYards}").ToList();
            if (lengths.Count > 0) specifics.Add($"length ({c.LengthsOff} off) " + string.Join(", ", lengths));
            var m = r.Card!.Match;
            string conf = m == null ? "" : m.Confidence.ToString().ToLowerInvariant();
            return $"| {r.Id} | {r.Card.Name} ({r.Card.City}) | {conf} | {c.OurPar}/{c.CardPar} | {c.Severity} | {string.Join("; ", specifics)} |";
        }
        const string head = "| Course | Card | Match | Par ours/card | Score | Specifics |\n| --- | --- | --- | --- | --- | --- |";

        sb.AppendLine("## Worst offenders");
        sb.AppendLine();
        sb.AppendLine("Ranked by a score: 2 a hole for a par that disagrees or a hole out of order, 1 for a length off, 6 for a course");
        sb.AppendLine("that fits the card numbered from another hole, 3 for a different number of holes.");
        sb.AppendLine();
        sb.AppendLine(head);
        foreach (var r in withHoles.Where(r => r.Check!.Severity > 0).OrderByDescending(r => r.Check!.Severity).ThenBy(r => r.Id).Take(30)) sb.AppendLine(Row(r));
        sb.AppendLine();
        sb.AppendLine("## Every course whose pars disagree");
        sb.AppendLine();
        sb.AppendLine(head);
        foreach (var r in parOff.OrderByDescending(r => r.Check!.ParMismatches).ThenBy(r => r.Id)) sb.AppendLine(Row(r));
        sb.AppendLine();
        if (doubtful.Count > 0)
        {
            sb.AppendLine("## Cards that don't look like our course");
            sb.AppendLine();
            sb.AppendLine("Probably the wrong card (another course of the club, or one mixed up on OpenGolfAPI's side) rather than a wrong");
            sb.AppendLine("import; worth a look, and `--id` if another card is the right one.");
            sb.AppendLine();
            sb.AppendLine(head);
            foreach (var r in doubtful.OrderBy(r => r.Id)) sb.AppendLine(Row(r));
            sb.AppendLine();
        }
        if (unsure > 0)
        {
            sb.AppendLine("## Not matched surely");
            sb.AppendLine();
            // (Without the guess's name: a course published under another name, -PublicName, matches loosely by place, and
            // the report shouldn't say what it really is. `scorecard <its folder>` prints the guess.)
            sb.AppendLine("The guesses aren't named here (a course published under another name is among them); `scorecard <folder>` prints each.");
            sb.AppendLine();
            foreach (var r in results.Where(r => r.Card == null && r.Error == null && r.Match != null))
                sb.AppendLine($"- {r.Id}: nearest likely {r.Match!.Info.DistanceKm:0.0} km away, names {(r.Match.Info.NameScore > 0 ? "partly alike" : "unlike")}");
            sb.AppendLine();
        }
        var none = results.Where(r => r.Card == null && r.Error == null && r.Match == null).ToList();
        if (none.Count > 0 || failed.Count > 0 || quota.Count > 0)
        {
            sb.AppendLine("## Not checked");
            sb.AppendLine();
            foreach (var r in none) sb.AppendLine($"- {r.Id}: {r.Note}");
            foreach (var r in failed) sb.AppendLine($"- {r.Id}: {r.Error}");
            if (quota.Count > 0) sb.AppendLine($"- Not reached before the allowance ran out: {string.Join(", ", quota.Select(r => r.Id))}");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    static string Signed(double v) => Math.Round(v) is var r && r > 0 ? $"+{r:0}" : $"{r:0}";

    static double Median(List<double> v)
    {
        var s = v.Order().ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
    }

    /// <summary>Each course's name on the list it was made from (bucket-list.csv's "List" column), by id.</summary>
    static class BucketList
    {
        public static Dictionary<string, string> Read(string file)
        {
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!File.Exists(file)) return names;
            var lines = File.ReadAllLines(file);
            if (lines.Length == 0) return names;
            var header = Fields(lines[0]);
            int id = header.IndexOf("Id"), list = header.IndexOf("List");
            if (id < 0 || list < 0) return names;
            foreach (var line in lines.Skip(1))
            {
                var f = Fields(line);
                if (f.Count > Math.Max(id, list) && f[list].Length > 0) names[f[id]] = f[list];
            }
            return names;
        }

        static List<string> Fields(string line)
        {
            var fields = new List<string>();
            var sb = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (quoted)
                {
                    if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else if (ch == '"') quoted = false;
                    else sb.Append(ch);
                }
                else if (ch == '"') quoted = true;
                else if (ch == ',') { fields.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(ch);
            }
            fields.Add(sb.ToString());
            return fields;
        }
    }
}

/// <summary>Thrown when the API's allowance is all but used up: the run stops asking and reports what's left.</summary>
sealed class QuotaException(string message) : Exception(Prefix + message)
{
    public const string Prefix = "not reached: ";
}

/// <summary>
/// OpenGolfAPI's reads, one request at a time: a pause between requests, a generic user agent and nothing else about
/// who's asking, and a wait and retry on errors and on 429 (too many requests). Every answer is kept on disk, so
/// asking again reads the file. It stops asking (<see cref="QuotaException"/>) when the day's allowance is nearly gone.
/// </summary>
sealed class OpenGolfApi
{
    const string Base = "https://api.opengolfapi.org";
    /// <summary>Stop with this many requests of the day's allowance left, for anything else that needs the API.</summary>
    const int Reserve = 5;
    static readonly TimeSpan Pause = TimeSpan.FromSeconds(1.5);

    readonly string _cache;
    readonly bool _offline;
    readonly HttpClient _http;
    DateTime _last = DateTime.MinValue;
    bool _stopped;

    public int Requests { get; private set; }
    public int? Remaining { get; private set; }

    public OpenGolfApi(string cacheFolder, bool offline)
    {
        _cache = cacheFolder;
        _offline = offline;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("GrimesGolf-CourseTool/1.0");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    /// <summary>The answer to a GET of <paramref name="path"/>, and when it was fetched (from the cache if it's there).</summary>
    public (string Json, DateTime Fetched) Get(string path)
    {
        string file = Path.Combine(_cache, Key(path) + ".json");
        if (File.Exists(file)) return (File.ReadAllText(file), File.GetLastWriteTimeUtc(file));
        if (_offline) throw new QuotaException($"offline, and {path} isn't in the cache");
        if (_stopped) throw new QuotaException("the API's allowance for today is used up");

        TimeSpan[] waits = [TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(180)];
        for (int attempt = 0; ; attempt++)
        {
            var wait = _last + Pause - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) Thread.Sleep(wait);
            _last = DateTime.UtcNow;
            Requests++;
            HttpResponseMessage response;
            try
            {
                response = _http.GetAsync(Base + path).GetAwaiter().GetResult();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && attempt < waits.Length)
            {
                Console.Error.WriteLine($"  ({path}: {ex.Message}; trying again in {waits[attempt].TotalSeconds:0} s)");
                Thread.Sleep(waits[attempt]);
                continue;
            }
            using (response)
            {
                if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var values) && int.TryParse(values.FirstOrDefault(), out int left)) Remaining = left;
                string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                if (response.IsSuccessStatusCode)
                {
                    Directory.CreateDirectory(_cache);
                    File.WriteAllText(file + ".part", body);
                    File.Move(file + ".part", file, overwrite: true);
                    if (Remaining is <= Reserve) _stopped = true;
                    return (body, DateTime.UtcNow);
                }
                if (response.StatusCode == HttpStatusCode.TooManyRequests && Remaining is <= Reserve)
                {
                    _stopped = true;
                    throw new QuotaException("the API's allowance for today is used up");
                }
                bool retry = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
                if (!retry || attempt >= waits.Length)
                    throw new HttpRequestException($"{path}: {(int)response.StatusCode} {response.ReasonPhrase} {Trim(body)}");
                var after = response.Headers.RetryAfter?.Delta ?? waits[attempt];
                if (after > TimeSpan.FromMinutes(5)) { _stopped = true; throw new QuotaException($"the API asks to wait {after.TotalMinutes:0} minutes"); }
                Console.Error.WriteLine($"  ({path}: {(int)response.StatusCode}; trying again in {after.TotalSeconds:0} s)");
                Thread.Sleep(after);
            }
        }
    }

    static string Trim(string s) => s.Length > 200 ? s[..200] + "..." : s;

    /// <summary>A file name for a request ("courses_state_AK_limit_500_offset_0").</summary>
    static string Key(string path)
    {
        var sb = new StringBuilder();
        foreach (char ch in path.Replace("/api/v1/", ""))
            sb.Append(char.IsAsciiLetterOrDigit(ch) || ch is '-' or '.' ? ch : '_');
        return sb.ToString().Trim('_');
    }
}
