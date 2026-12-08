using GrimesGolf.Core.Course;

namespace GrimesGolf.Core.Storage;

/// <summary>How a number compares with a typical amateur's.</summary>
public enum StatRating { None, Poor, Average, Good }

/// <summary>
/// A player's averages over their finished rounds and saved shots, for the home screen's Stats card.
/// Score and putts are per 18 holes (a 9-hole round counts as half). Fairways are the tee shots on par 4s and 5s that
/// stopped on the fairway; a green is hit in regulation when the ball is on it with two strokes to spare for par.
/// Fairways, greens and putts come from the holes whose shots were saved; the driver's numbers from every real
/// driver shot (on the course and at the range). A number is null when there's nothing to average.
/// </summary>
public sealed record PlayerStats(int Rounds, double? Score, double? ScoreToPar, double? FairwaysPct, double? GreensPct,
    double? Putts, double? DriverCarry, double? DriverMph)
{
    public static readonly PlayerStats Empty = new(0, null, null, null, null, null, null, null);

    // What a good / an average amateur does (per 18 holes, or %, yards, mph).
    public const double GoodToPar = 10, AverageToPar = 20;
    public const double GoodFairways = 55, AverageFairways = 40;
    public const double GoodGreens = 40, AverageGreens = 22;
    public const double GoodPutts = 32, AveragePutts = 36;
    public const double GoodCarry = 240, AverageCarry = 205;
    public const double GoodMph = 150, AverageMph = 132;

    public StatRating ScoreRating => Lower(ScoreToPar, GoodToPar, AverageToPar);
    public StatRating FairwaysRating => Higher(FairwaysPct, GoodFairways, AverageFairways);
    public StatRating GreensRating => Higher(GreensPct, GoodGreens, AverageGreens);
    public StatRating PuttsRating => Lower(Putts, GoodPutts, AveragePutts);
    public StatRating CarryRating => Higher(DriverCarry, GoodCarry, AverageCarry);
    public StatRating MphRating => Higher(DriverMph, GoodMph, AverageMph);

    private static StatRating Higher(double? v, double good, double average) =>
        v is not { } x ? StatRating.None : x >= good ? StatRating.Good : x >= average ? StatRating.Average : StatRating.Poor;

    private static StatRating Lower(double? v, double good, double average) =>
        v is not { } x ? StatRating.None : x <= good ? StatRating.Good : x <= average ? StatRating.Average : StatRating.Poor;

    /// <summary>The stats of <paramref name="player"/> (any case) from the finished rounds and every saved shot.</summary>
    public static PlayerStats Of(IEnumerable<SavedRound> rounds, IEnumerable<ShotRecord> shots, string player)
    {
        bool Mine(string name) => name.Equals(player, StringComparison.OrdinalIgnoreCase);
        var mine = shots.Where(s => !s.Replay && Mine(s.Player)).ToList();

        int count = 0, holes = 0, strokes = 0, toPar = 0;
        int fairwayChances = 0, fairways = 0, greenChances = 0, greens = 0, puttHoles = 0, putts = 0;
        foreach (var round in rounds)
        {
            if (round.Players.FirstOrDefault(p => Mine(p.Name)) is not { } card) continue;
            var numbers = History.HoleNumbers(round);
            var inRound = mine.Where(s => s.Course != null && s.Course.Equals(round.Course, StringComparison.OrdinalIgnoreCase)
                                          && s.At >= round.Started.AddMinutes(-1) && s.At <= round.Updated.AddMinutes(1)).ToList();
            bool any = false;
            for (int i = 0; i < card.Scores.Length && i < round.Pars.Length; i++)
            {
                if (card.Scores[i] is not int score) continue;
                any = true;
                int par = round.Pars[i];
                holes++;
                strokes += score;
                toPar += score - par;

                var hole = inRound.Where(s => s.Hole == numbers[i] && s.Stroke != null).OrderBy(s => s.Stroke).ThenBy(s => s.At).ToList();
                if (hole.Count == 0) continue;
                if (par >= 4 && hole.FirstOrDefault(s => s.Stroke == 1) is { RestLie: { } tee })
                {
                    fairwayChances++;
                    if (tee == Lie.Fairway) fairways++;
                }
                // The first shot that finished on the green (or in the hole: then there were no putts).
                // Picked up before reaching it: a green missed, and no putts to count.
                var on = hole.FirstOrDefault(s => s.RestLie == Lie.Green || Holed(s));
                greenChances++;
                if (on == null) continue;
                int toGreen = on.Stroke!.Value;
                if (toGreen <= par - 2) greens++;
                puttHoles++;
                putts += Math.Max(0, score - toGreen);
            }
            if (any) count++;
        }

        var drives = mine.Where(s => !s.Demo && s.Club.Equals("DR", StringComparison.OrdinalIgnoreCase) && s.BallMph > 0 && s.CarryYards > 0).ToList();
        return new PlayerStats(count,
            holes > 0 ? 18.0 * strokes / holes : null,
            holes > 0 ? 18.0 * toPar / holes : null,
            fairwayChances > 0 ? 100.0 * fairways / fairwayChances : null,
            greenChances > 0 ? 100.0 * greens / greenChances : null,
            puttHoles > 0 ? 18.0 * putts / puttHoles : null,
            drives.Count > 0 ? drives.Average(s => s.CarryYards) : null,
            drives.Count > 0 ? drives.Average(s => s.BallMph) : null);
    }

    private static bool Holed(ShotRecord s) => s.Result is { } r && (r.StartsWith("Holed", StringComparison.Ordinal) || r.StartsWith("Hole in one", StringComparison.Ordinal));
}
