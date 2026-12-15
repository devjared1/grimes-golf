namespace GrimesGolf.Core.Course;

/// <summary>
/// What the game shows from a course's published scorecard (<see cref="Scorecard"/>): for each of our tees (blue, white,
/// red) that one of the card's tee sets fits, that set's name, rating and slope, and its yardage for each hole where it
/// agrees with ours. Shown on Game Setup's tee buttons, the hole card and the scorecard, with the card's credit beside
/// it. Display only: the holes are played from where they're mapped, so nothing here changes play or the course's
/// fingerprint, and our own measured lengths are what's shown wherever the card has nothing that fits.
/// </summary>
/// <param name="Credit">The credit the card's license asks for, shown wherever its numbers are.</param>
public sealed record ShownCard(string Credit, IReadOnlyDictionary<TeeColor, FittedTee> Tees)
{
    /// <summary>
    /// One of the card's tee sets is taken for one of ours only if its yardages are typically (the median over the
    /// holes) within this share of ours from that tee.
    /// </summary>
    public const double FitShare = 0.08;

    /// <summary>The card's tee set for these tees of ours, or null if none fits.</summary>
    public FittedTee? For(TeeColor tees) => Tees.GetValueOrDefault(tees);

    /// <summary>The length to show for a hole as played from these tees: the card's where it has one that agrees with ours, else ours.</summary>
    public double Yards(TeeColor tees, Hole hole) =>
        For(tees) is { } t && t.Holes.TryGetValue(hole.Number, out int y) ? y : hole.LengthYards;

    /// <summary>The length to show for these holes as played from these tees (see <see cref="Yards(TeeColor, Hole)"/>).</summary>
    public double Yards(TeeColor tees, IEnumerable<Hole> holes) => holes.Sum(h => Yards(tees, h));

    /// <summary>The line for the course's credits: who the card's numbers are from.</summary>
    public string CreditLine => $"Yardages, rating and slope {Credit}";

    /// <summary>A hole's length to show: the card's (see <see cref="Yards(TeeColor, Hole)"/>) if the course has a card, else ours.</summary>
    public static double YardsOf(Course course, Hole hole) => course.Card?.Value is { } card ? card.Yards(course.Tees, hole) : hole.LengthYards;

    /// <summary>The course's credits, with the card's line added when its numbers are shown.</summary>
    public static string? CreditOf(Course course) =>
        course.Card?.Value is { } card ? (course.Credit is { } credit ? $"{credit}\n{card.CreditLine}" : card.CreditLine) : course.Credit;

    /// <summary>
    /// Whether the card can be shown at all: matched surely (high or medium, or chosen by hand with <c>--id</c>), with
    /// holes, looking like our course (<see cref="ScorecardCheck.Report.Doubtful"/>), and numbered as ours are (a card
    /// that fits our holes only numbered from another hole would put each hole's yardage on the wrong one).
    /// </summary>
    public static bool Usable(Scorecard card, ScorecardCheck.Report check) =>
        card.Match?.Confidence is MatchConfidence.High or MatchConfidence.Medium or MatchConfidence.Given
        && card.Holes.Count > 0 && !check.Doubtful && check.Shift == null;

    /// <summary>What to show from <paramref name="card"/> for <paramref name="course"/> (as mapped: its blue tees), or null if nothing.</summary>
    public static ShownCard? For(Scorecard? card, Course course)
    {
        if (card == null || course.Practice != null || course.Holes.Count == 0) return null;
        return For(card, course, Enum.GetValues<TeeColor>().ToDictionary(t => t, t => TeeBoxes.Play(course, t).Holes));
    }

    /// <summary>
    /// As <see cref="For(Scorecard?, Course)"/>, given the course's holes as played from each of our tees. Each of our
    /// tees, from the back, takes the card's tee set that fits it best (<see cref="FitShare"/>; one of the same name
    /// where it fits nearly as well), each set at most once; then each hole takes the set's yardage where it agrees with
    /// our length from that tee (as the check counts a length off: <see cref="ScorecardCheck.LengthYards"/>).
    /// </summary>
    public static ShownCard? For(Scorecard? card, Course course, IReadOnlyDictionary<TeeColor, IReadOnlyList<Hole>> teed)
    {
        if (card == null || course.Practice != null || course.Holes.Count == 0) return null;
        if (!Usable(card, ScorecardCheck.Compare(ScorecardCheck.Measure(course), card))) return null;
        var cardHoles = card.Holes.GroupBy(h => h.Number).ToDictionary(g => g.Key, g => g.First());
        // ("web" is yardages from elsewhere, with no tee set of its own on the card.)
        var keys = card.TeeKeys().Where(k => k != "web").ToList();
        var used = new HashSet<string>(StringComparer.Ordinal);
        var tees = new Dictionary<TeeColor, FittedTee>();
        foreach (var color in Enum.GetValues<TeeColor>())
        {
            if (!teed.TryGetValue(color, out var ours) || ours.Count == 0) continue;
            double? Fit(string key)
            {
                var misfits = ours.Where(h => cardHoles.TryGetValue(h.Number, out var c) && c.Yards.ContainsKey(key))
                    .Select(h => Math.Abs(h.LengthYards - cardHoles[h.Number].Yards[key]) / Math.Max(cardHoles[h.Number].Yards[key], 100)).Order().ToList();
                // (A set with yardages for under half our holes says too little.)
                return misfits.Count * 2 < ours.Count ? null : misfits[misfits.Count / 2];
            }
            var fits = keys.Where(k => !used.Contains(k)).Select(k => (Key: k, Fit: Fit(k))).Where(f => f.Fit <= FitShare).ToList();
            if (fits.Count == 0) continue;
            double best = fits.Min(f => f.Fit!.Value);
            string name = color.ToString().ToLowerInvariant();
            var pick = fits.Any(f => f.Key == name && f.Fit <= best + 0.02) ? fits.First(f => f.Key == name) : fits.First(f => f.Fit == best);
            used.Add(pick.Key);
            var holes = new SortedDictionary<int, int>();
            foreach (var h in ours)
                if (cardHoles.TryGetValue(h.Number, out var c) && c.Yards.TryGetValue(pick.Key, out int y) && !ScorecardCheck.IsOff(h.LengthYards, y))
                    holes[h.Number] = y;
            var rated = Rated(card, pick.Key);
            tees[color] = new FittedTee(pick.Key, rated?.Name ?? Title(pick.Key), rated?.Gender, rated?.Rating, rated?.Slope, holes);
        }
        return tees.Count == 0 ? null : new ShownCard(card.Credit, tees);
    }

    /// <summary>The card's tee set of this color (by its color, or its name where it has none): the men's rating where there are two.</summary>
    private static ScorecardTee? Rated(Scorecard card, string key)
    {
        var sets = card.Tees.Where(t => string.Equals(t.Color ?? t.Name, key, StringComparison.OrdinalIgnoreCase)).ToList();
        return sets.FirstOrDefault(t => t.Rating != null && (t.Gender == null || t.Gender.StartsWith("M", StringComparison.OrdinalIgnoreCase)))
            ?? sets.FirstOrDefault(t => t.Rating != null) ?? sets.FirstOrDefault();
    }

    private static string Title(string key) => key.Length == 0 ? key : char.ToUpperInvariant(key[0]) + key[1..];
}

/// <summary>
/// One of the card's tee sets, as taken for one of our tees: its key on the card (its color), its name, for whom it's
/// rated, its course rating and slope, and its yardage by hole number for the holes where it agrees with ours.
/// </summary>
public sealed record FittedTee(string Key, string Name, string? Gender, double? Rating, int? Slope, IReadOnlyDictionary<int, int> Holes)
{
    /// <summary>
    /// The colors of the tee markers for this set, as the card names it: from its name ("Black", "Royal Blue",
    /// "Blue/White" for a combo, one marker of each), else its color on the card; empty where neither is a color
    /// ("Championship", "Member"), and the game keeps its own color for our tees. Scenery only.
    /// </summary>
    public IReadOnlyList<MarkerPaint> MarkerColors => MarkerPaint.Of(Name) is { Count: > 0 } named ? named : MarkerPaint.Of(Key);

    /// <summary>"Rating 72.6 · Slope 134" (and "(women's)" for a set rated for women only), or "" if the card has neither.</summary>
    public string RatingText
    {
        get
        {
            var parts = new List<string>();
            if (Rating is { } r) parts.Add($"Rating {r.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}");
            if (Slope is { } s) parts.Add($"Slope {s}");
            if (parts.Count == 0) return "";
            bool women = Gender is { } g && (g.StartsWith("F", StringComparison.OrdinalIgnoreCase) || g.StartsWith("W", StringComparison.OrdinalIgnoreCase) || g.StartsWith("L", StringComparison.OrdinalIgnoreCase));
            return string.Join(" · ", parts) + (women ? " (women's)" : "");
        }
    }
}

/// <summary>A tee marker's paint (linear 0-1 color; metal for gold, silver, copper and bronze).</summary>
public sealed record MarkerPaint(string Word, float R, float G, float B, bool Metal = false)
{
    private static readonly Dictionary<string, MarkerPaint> Words = new MarkerPaint[]
    {
        new("black", 0.04f, 0.04f, 0.04f),
        new("blue", 0.20f, 0.35f, 0.85f),
        new("navy", 0.08f, 0.12f, 0.40f),
        new("white", 0.92f, 0.92f, 0.90f),
        new("red", 0.82f, 0.14f, 0.12f),
        new("green", 0.12f, 0.52f, 0.20f),
        new("gold", 0.90f, 0.68f, 0.18f, true),
        new("silver", 0.78f, 0.79f, 0.81f, true),
        new("copper", 0.75f, 0.42f, 0.22f, true),
        new("bronze", 0.62f, 0.42f, 0.20f, true),
        new("yellow", 0.95f, 0.85f, 0.15f),
        new("orange", 0.95f, 0.48f, 0.08f),
        new("tangerine", 0.95f, 0.52f, 0.12f),
        new("purple", 0.42f, 0.18f, 0.60f),
        new("gray", 0.50f, 0.50f, 0.50f),
        new("grey", 0.50f, 0.50f, 0.50f),
        new("brown", 0.40f, 0.25f, 0.12f),
        new("tan", 0.80f, 0.68f, 0.50f),
        new("teal", 0.05f, 0.50f, 0.50f),
        new("aqua", 0.20f, 0.78f, 0.80f),
        new("maroon", 0.48f, 0.05f, 0.12f),
        new("burgundy", 0.50f, 0.06f, 0.16f),
        new("rust", 0.62f, 0.26f, 0.10f),
        new("pink", 0.95f, 0.50f, 0.70f),
    }.ToDictionary(p => p.Word, StringComparer.Ordinal);

    /// <summary>
    /// The colors a tee set's name says, in order, at most two (a combo's two sets: "Blue/White", "White-Gold Combo");
    /// empty if it names none.
    /// </summary>
    public static IReadOnlyList<MarkerPaint> Of(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return [];
        var words = new string(name.ToLowerInvariant().Select(ch => char.IsLetter(ch) ? ch : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Select(w => Words.GetValueOrDefault(w)).OfType<MarkerPaint>().Distinct().Take(2).ToList();
    }
}
