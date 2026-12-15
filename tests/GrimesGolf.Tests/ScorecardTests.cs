using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

public sealed class ScorecardTests
{
    // A trimmed copy of OpenGolfAPI's course detail (GET /api/v1/courses/{id}), with the fields the scorecard reads.
    private const string Detail = """
        {"id":"abc-123","course_name":"Test Golf Course","city":"Moulton","state":"AL","lat":34.5,"lng":-87.3,"par":11,"yardage":1100,
         "architect":"Someone","year_built":1990,
         "tees":[{"tee_key":"black-male","tee_name":"Black","tee_color":"black","gender":"Male","course_rating":72.6,"slope":134,"par":11,"yardage":1100},
                 {"tee_key":"white-male","tee_name":"White","tee_color":"white","gender":"Male","course_rating":69.4,"slope":128,"par":11,"yardage":1000}],
         "holes_data":[
           {"number":1,"par":4,"handicap_index":3,"yardages":{"black":360,"white":330,"web":360}},
           {"number":2,"par":3,"handicap_index":2,"yardages":{"black":155,"white":140,"web":155}},
           {"number":3,"par":5,"handicap_index":1,"yardages":{"black":480,"white":450}}],
         "climate":{"monthly":[{"month":1,"avg_low_f":13,"avg_high_f":18,"avg_wind_mph":13.7,"avg_precipitation_in":2.84}]}}
        """;

    private static Scorecard Card(string json = Detail) =>
        Scorecard.FromOpenGolfApi(json, new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc), new ScorecardMatchInfo(MatchConfidence.High, 1, 0.1, "name and place"));

    [Fact]
    public void The_card_is_read_from_the_course_detail()
    {
        var card = Card();
        Assert.Equal("abc-123", card.SourceId);
        Assert.Equal(Scorecard.OpenGolfApiCredit, card.Credit);
        Assert.Equal("2026-12-12T10:00:00Z", card.Fetched);
        Assert.Equal(3, card.Holes.Count);
        Assert.Equal(4, card.Holes[0].Par);
        Assert.Equal(330, card.Holes[0].Yards["white"]);
        Assert.Equal(2, card.Tees.Count);
        Assert.Equal(134, card.Tees[0].Slope);
        Assert.Equal(72.6, card.Tees[0].Rating);
        Assert.Single(card.Climate);
        // ("web" is a second copy of the back tees' yardages: left out where there are real tees.)
        Assert.Equal(new[] { "black", "white" }, card.TeeKeys());
    }

    [Fact]
    public void A_saved_card_reads_back_the_same()
    {
        var card = Card();
        var again = Scorecard.Parse(card.ToJson());
        Assert.Equal(card.SourceId, again.SourceId);
        Assert.Equal(card.Match, again.Match);
        Assert.Equal(card.Tees, again.Tees);
        Assert.Equal(card.Holes.Select(h => (h.Number, h.Par, string.Join(",", h.Yards))), again.Holes.Select(h => (h.Number, h.Par, string.Join(",", h.Yards))));
        Assert.Contains("\"credit\": \"© OpenStreetMap contributors (ODbL 1.0) via OpenGolfAPI\"", card.ToJson());
    }

    [Fact]
    public void Something_that_isnt_a_course_doesnt_read() =>
        Assert.Throws<InvalidDataException>(() => Card("""{"error":"not found"}"""));

    [Theory]
    [InlineData("Anchorage Golf Course", "Anchorage Golf Course", 1.0)]
    [InlineData("Yeaman's Hall Club", "Yeamans Hall Country Club", 1.0)]
    [InlineData("Payne's Valley", "Payne S Valley", 1.0)]
    [InlineData("SentryWorld Golf Course", "SentryWorld", 1.0)]
    [InlineData("SentryWorld Golf Course", "Sentry World Golf Center", 0.8)]
    [InlineData("Spyglass Hill Golf Course", "Spyglass Hilltm Golf Course", 1.0)]
    [InlineData("Mt. Pleasant Country Club", "Mount Pleasant Golf Club", 1.0)]
    [InlineData("Pinehurst No. 2", "Pinehurst Resort Country Club No 2", 1.0)]
    [InlineData("Bandon Dunes", "Bandon Dunes Pacific", 0.8)]
    [InlineData("Sycamore Hills Golf Club", "Chestnut Hills Golf Club", 0.5)]
    [InlineData("Wynn Golf Course", "Las Vegas Country Club", 0.0)]
    public void Names_are_compared_by_the_words_that_tell_courses_apart(string ours, string theirs, double score) =>
        Assert.Equal(score, ScorecardMatch.NameScore(ours, theirs), 2);

    [Theory]
    [InlineData(1.0, 0.5, MatchConfidence.High)]
    [InlineData(0.8, 8, MatchConfidence.Medium)]
    [InlineData(1.0, 20, MatchConfidence.Medium)]      // the same name, placed at its town
    [InlineData(0.5, 0.8, MatchConfidence.Medium)]
    [InlineData(0.5, 1.4, MatchConfidence.Low)]
    [InlineData(0, 0.6, MatchConfidence.Low)]          // nameless, but right there
    [InlineData(0, 5, MatchConfidence.None)]
    public void How_sure_a_match_is_comes_from_name_and_distance(double name, double km, MatchConfidence expected) =>
        Assert.Equal(expected, ScorecardMatch.Confidence(name, km));

    [Fact]
    public void The_best_match_is_the_course_named_alike_nearby()
    {
        var candidates = new[]
        {
            new ScorecardCandidate("far", "Deer Run Golf Course", "Elsewhere", "AL", 35.5, -87.3, 72, 18),
            new ScorecardCandidate("near", "Deer Run Golf Course", "Moulton", "AL", 34.501, -87.301, 72, 18),
            new ScorecardCandidate("other", "Moulton Country Club", "Moulton", "AL", 34.5, -87.3, 72, 18),
        };
        var match = ScorecardMatch.Best(["Deer Run"], 34.5, -87.3, 18, 72, candidates)!;
        Assert.Equal("near", match.Course.Id);
        Assert.Equal(MatchConfidence.High, match.Info.Confidence);
        Assert.NotNull(match.RunnerUp);
        Assert.Null(ScorecardMatch.Best(["Deer Run"], 40, -100, 18, 72, candidates));
    }

    [Fact]
    public void Two_courses_of_one_club_named_alike_are_only_a_medium_match()
    {
        var candidates = new[]
        {
            new ScorecardCandidate("a", "Teton Pines", "Wilson", "WY", 34.5, -87.3, 72, 18),
            new ScorecardCandidate("b", "Teton Pines Country Club Resort", "Jackson", "WY", 34.501, -87.3, 72, 18),
        };
        var match = ScorecardMatch.Best(["Teton Pines Country Club"], 34.5, -87.3, 18, 72, candidates)!;
        Assert.Equal(MatchConfidence.Medium, match.Info.Confidence);
        Assert.Equal(MatchConfidence.High, match.RunnerUpInfo!.Confidence);
    }

    [Fact]
    public void The_state_lists_are_read()
    {
        var (courses, total) = ScorecardCandidate.ParseList("""
            {"limit":500,"courses":[{"id":"x","course_name":"A","city":"B","state":"AK","lat":61.1,"lng":-149.8,"par":72,"holes":18},
                                    {"id":"y","course_name":"No place","lat":null,"lng":null}],"total":31}
            """);
        Assert.Equal(31, total);
        Assert.Equal("x", Assert.Single(courses).Id);   // (a course with no place can't be matched by it)
    }

    private static ScorecardCheck.OurHole H(int number, int par, double yards, params double[] tees) => new(number, par, yards, tees);

    [Fact]
    public void A_course_that_agrees_with_its_card_has_nothing_to_look_at()
    {
        var report = ScorecardCheck.Compare([H(1, 4, 352, 352, 325), H(2, 3, 160, 160, 138), H(3, 5, 470, 470)], Card());
        Assert.Equal(0, report.ParMismatches);
        Assert.Equal(0, report.LengthsOff);
        Assert.Equal(0, report.OutOfOrder);
        Assert.Equal(0, report.Severity);
        Assert.Equal("black", report.BackTee);
        Assert.Equal(12, report.CardPar);   // (the holes' pars, where the card has them all)
        Assert.Equal(-13 / 3.0, report.MeanDifference!.Value, 3);
        // For each tee on the card, the nearest of our tees to its yardage.
        Assert.Equal(("white", 330, (double?)325), report.Holes[0].Tees[1]);
    }

    [Fact]
    public void A_par_that_disagrees_and_a_length_that_is_off_are_flagged()
    {
        var report = ScorecardCheck.Compare([H(1, 5, 352), H(2, 3, 230), H(3, 5, 470)], Card());
        Assert.Equal(ScorecardCheck.Problem.Par, report.Holes[0].Problems);
        Assert.Equal(ScorecardCheck.Problem.Length, report.Holes[1].Problems);
        Assert.Equal(1, report.ParMismatches);
        Assert.Equal(1, report.LengthsOff);
    }

    [Fact]
    public void A_hole_whose_length_fits_another_number_is_out_of_order()
    {
        // Ours 2 and 3 are both par 4s of the card's hole 1's length.
        var card = Card(Detail.Replace("\"number\":3,\"par\":5", "\"number\":3,\"par\":4"));
        var report = ScorecardCheck.Compare([H(1, 4, 480), H(2, 3, 155), H(3, 4, 362)], card);
        Assert.Equal(3, report.Holes[0].FitsHole);
        Assert.Equal(1, report.Holes[2].FitsHole);
        Assert.Equal(2, report.OutOfOrder);
    }

    [Fact]
    public void A_course_numbered_from_the_wrong_hole_is_found()
    {
        // An 18-hole card whose holes have distinct lengths; ours are the same holes with the nines swapped.
        var lengths = new[] { 380, 165, 520, 410, 350, 195, 440, 555, 300, 175, 505, 390, 330, 210, 460, 540, 400, 425 };
        var pars = lengths.Select(y => y < 250 ? 3 : y > 480 ? 5 : 4).ToArray();
        string holes = string.Join(",", lengths.Select((y, i) => $"{{\"number\":{i + 1},\"par\":{pars[i]},\"yardages\":{{\"blue\":{y}}}}}"));
        var card = Card($$"""{"id":"x","course_name":"Swapped","holes_data":[{{holes}}]}""");
        var ours = Enumerable.Range(0, 18).Select(i => H(i + 1, pars[(i + 9) % 18], lengths[(i + 9) % 18] + 4)).ToList();
        var report = ScorecardCheck.Compare(ours, card);
        Assert.Equal(9, report.Shift);
        Assert.True(report.ParMismatches > 0);
        Assert.Equal(0, ScorecardCheck.Compare(ours.Select((o, i) => o with { Par = pars[i], Yards = lengths[i] }).ToList(), card).Severity);
    }

    [Fact]
    public void A_web_column_that_isnt_a_copy_of_a_tee_is_kept()
    {
        // (As OpenGolfAPI has one club: a par-3 course's card, with the real course's yardages in "web".)
        var card = Card("""
            {"id":"x","course_name":"Mixed","holes_data":[
              {"number":1,"par":3,"yardages":{"mens":67,"ladies":67,"web":563}},
              {"number":2,"par":3,"yardages":{"mens":62,"ladies":62,"web":387}}]}
            """);
        Assert.Equal("web", card.TeeKeys()[0]);
    }

    [Fact]
    public void A_card_that_doesnt_look_like_our_course_is_doubtful()
    {
        var parThrees = Card(Detail.Replace("\"par\":4,", "\"par\":3,").Replace("\"par\":5,", "\"par\":3,"));
        Assert.True(ScorecardCheck.Compare([H(1, 4, 360), H(2, 3, 155), H(3, 5, 480)], parThrees).Doubtful);
        Assert.False(ScorecardCheck.Compare([H(1, 4, 360), H(2, 3, 155), H(3, 5, 480)], Card()).Doubtful);
    }

    /// <summary>A round of 18 holes of ours, and a card with these pars, lengths a given share of ours, its tees rated at par 72.</summary>
    private static (List<ScorecardCheck.OurHole> Ours, Scorecard Card) Round(Func<int, int> cardPar, double lengths)
    {
        var ours = Enumerable.Range(1, 18).Select(n => n % 9 is 3 or 7 ? H(n, 3, 150 + 5 * n) : n % 9 is 5 or 0 ? H(n, 5, 500 + 5 * n) : H(n, 4, 350 + 5 * n)).ToList();
        var card = new Scorecard(Scorecard.OpenGolfApi, "x", "2026-12-12T10:00:00Z", Scorecard.OpenGolfApiCredit, new ScorecardMatchInfo(MatchConfidence.High, 1, 0.2, "name and place"),
            "Test", null, null, 0, 0, null, null, null, null, [new ScorecardTee("Blue", "blue", "Male", 72.0, 130, 72, null)],
            ours.Select(o => new ScorecardHole(o.Number, cardPar(o.Number), null, new Dictionary<string, int> { ["blue"] = (int)(o.Yards * (o.Number % 2 == 0 ? lengths : 2 - lengths)) })).ToList(), []);
        return (ours, card);
    }

    [Fact]
    public void Pars_that_cant_be_right_by_the_cards_own_word_arent_compared()
    {
        // The same par for every hole; and pars that add up to 90 where the tees are rated at 72.
        foreach (var pars in new Func<int, int>[] { _ => 4, _ => 5, n => n % 2 == 0 ? 5 : 4 })
        {
            var (ours, card) = Round(pars, 1.02);
            var report = ScorecardCheck.Compare(ours, card);
            Assert.True(report.ParsUnusable);
            Assert.Equal(0, report.ParMismatches);
            Assert.False(report.Doubtful);
        }
    }

    [Fact]
    public void A_card_whose_lengths_fit_hole_by_hole_is_ours_whatever_its_pars()
    {
        // Pars that add up to 72 but are dealt out to the wrong holes (most of them disagree).
        int Dealt(int n) => n % 2 == 0 ? 3 : 5;
        var (ours, card) = Round(Dealt, 1.02);
        var fits = ScorecardCheck.Compare(ours, card);
        Assert.False(fits.ParsUnusable);
        Assert.True(fits.ParMismatches > 9);
        Assert.False(fits.Doubtful);
        // The same pars with lengths that don't fit: another course's card.
        (ours, card) = Round(Dealt, 1.35);
        Assert.True(ScorecardCheck.Compare(ours, card).Doubtful);
    }

    [Fact]
    public void Holes_missing_from_either_side_are_listed()
    {
        var report = ScorecardCheck.Compare([H(1, 4, 360), H(2, 3, 155)], Card());
        Assert.Equal(2, report.OurHoles);
        Assert.Equal(3, report.CardHoles);
        Assert.Equal(ScorecardCheck.Problem.Missing, report.Holes.Single(h => h.Number == 3).Problems);
    }

    [Fact]
    public void Our_holes_are_measured_along_their_line_from_each_mapped_tee()
    {
        var course = new Course("Test", TestCourse.Holes);
        var measured = ScorecardCheck.Measure(course);
        Assert.Equal(TestCourse.Holes.Select(h => h.LengthYards), measured.Select(m => m.Yards));
        // (The hand-made holes have only their own tee.)
        Assert.All(measured, m => Assert.Equal(m.Yards, Assert.Single(m.TeeYards), 3));
    }

    [Fact]
    public void A_place_has_a_state_code()
    {
        Assert.Equal("AL", CoursePlace.StateCode("Moulton, AL"));
        Assert.Equal("OR", CoursePlace.StateCode("Oregon"));
        Assert.Null(CoursePlace.StateCode("St Andrews, Scotland"));
        Assert.Null(CoursePlace.StateCode(null));
    }

    [Fact]
    public void The_scorecard_isnt_part_of_the_fingerprint()
    {
        // The fingerprint is worked out from the loaded course, and loading a course never reads its scorecard.
        string folder = Path.Combine(Path.GetTempPath(), "gg-scorecard-" + Guid.NewGuid().ToString("N"));
        var source = CourseLibrary.All.Single(e => e.Pack.Id == "deer-run").Pack.Folder;
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var f in Directory.GetFiles(source)) File.Copy(f, Path.Combine(folder, Path.GetFileName(f)));
            string before = CourseFingerprint.Of(CoursePack.Read(folder).Load());
            File.WriteAllText(Path.Combine(folder, Scorecard.FileName), Card().ToJson());
            Assert.Equal(before, CourseFingerprint.Of(CoursePack.Read(folder).Load()));
            // Nor is the copy a published course carries in its course.json.
            string manifest = Path.Combine(folder, CoursePack.ManifestFile);
            var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(manifest))!.AsObject();
            json[CoursePack.CardKey] = System.Text.Json.Nodes.JsonNode.Parse(Card().ToJson());
            File.WriteAllText(manifest, json.ToJsonString());
            File.Delete(Path.Combine(folder, Scorecard.FileName));
            var pack = CoursePack.Read(folder);
            Assert.Equal("abc-123", pack.LoadScorecard()!.SourceId);
            Assert.Equal(before, CourseFingerprint.Of(pack.Load()));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
