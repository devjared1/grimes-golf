using System.Globalization;
using System.IO.Compression;

namespace GrimesGolf.Core.Course;

/// <summary>How a tree stands: on its own, in a group of 2-5 whose crowns touch, or in woods (6 or more).</summary>
public enum TreeKind { Single, Group, Dense }

/// <summary>A tree on the course: where its trunk is, how tall it is and how far its crown reaches (radius), in world units.</summary>
/// <param name="Species">
/// A tree the course's landmarks name (<see cref="CourseLandmarks.Trees"/>, a stand's): the species to draw it as, by
/// its id in the tree packs ("monterey-cypress"). Null for a surveyed tree, whose species the scenery picks.
/// </param>
/// <param name="Conifer">
/// Drawn, and played, as a conifer or not: a named tree's species, or a surveyed tree's <c>conifer</c> column (see
/// <see cref="TreeSurvey"/>); null = guessed from its shape (<see cref="TreeShape.IsConifer"/>).
/// </param>
/// <param name="Lean">How far it leans from upright (degrees), toward <paramref name="Facing"/>. Drawn only: it plays upright.</param>
/// <param name="Facing">A compass bearing (degrees, 0 = north) it is turned to, and leans toward.</param>
/// <param name="Wet">
/// Whether it stands on wet ground (<see cref="TreeSites.Mark"/>): scenery only, it picks which species is drawn and
/// nothing about how a ball plays.
/// </param>
/// <param name="Understory">
/// A palm under the canopy that the survey couldn't see (<see cref="Understory"/>): always a palm, wherever it stands.
/// </param>
/// <param name="Lacks">
/// The forms its region has that don't grow where its course is (<see cref="TreeShape.LackingAt"/>), so it's none of them.
/// </param>
public readonly record struct CourseTree(P2 At, double Height, double Crown, TreeKind Kind,
    string? Species = null, bool? Conifer = null, double Lean = 0, double Facing = 0, bool Wet = false, bool Understory = false, TreeForms Lacks = TreeForms.None);

/// <summary>
/// Trees measured from lidar, read from the gzipped CSV made by <c>tools/fetch-canopy.ps1</c>: <c>#</c> comment lines,
/// a header, then one row per tree, <c>lat,lon,height_m,crown_m,cluster,kind</c>.
/// <para>
/// A survey can have a seventh column, <c>conifer</c>: <c>1</c> a conifer, <c>0</c> a broadleaf, empty for a tree left to
/// <see cref="TreeShape.IsConifer"/>'s guess from its shape. It's filled in when the course is made, from the land cover
/// around it (<see cref="MarkConifers"/>), so how the course plays comes from its own tree file and never from the
/// scenery's <c>horizon.cover</c>. Versions of the app from before it read the first six columns and ignore the rest.
/// </para>
/// </summary>
public static class TreeSurvey
{
    /// <summary>A tree as surveyed, before it's placed in a course's frame.</summary>
    /// <param name="Conifer">A conifer or not, as the survey's <c>conifer</c> column says; null where it says nothing.</param>
    public readonly record struct Tree(double Lat, double Lon, double Height, double Crown, TreeKind Kind, bool? Conifer = null);

    private const string HeaderStart = "lat,lon,height_m,crown_m";
    private const string ConiferColumn = "conifer";

    public static IReadOnlyList<Tree> Load(Stream stream)
    {
        using var gz = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gz);
        var trees = new List<Tree>();
        bool header = false;
        int conifer = -1;   // the conifer column, if the survey has one
        int lineNo = 0;
        while (reader.ReadLine() is { } line)
        {
            lineNo++;
            if (line.Length == 0 || line[0] == '#') continue;
            if (!header)
            {
                if (!line.StartsWith(HeaderStart, StringComparison.Ordinal)) throw new InvalidDataException("Not a trees CSV.");
                header = true;
                conifer = Array.IndexOf(line.Split(','), ConiferColumn);
                continue;
            }
            var f = line.Split(',');
            if (f.Length < 6) throw new InvalidDataException($"Trees CSV line {lineNo} has {f.Length} fields.");
            var kind = f[5] switch
            {
                "single" => TreeKind.Single,
                "group" => TreeKind.Group,
                "dense" => TreeKind.Dense,
                _ => throw new InvalidDataException($"Trees CSV line {lineNo}: unknown kind '{f[5]}'."),
            };
            // (Anything but 1 or 0 is no answer: the tree's shape decides, as it does without the column.)
            bool? isConifer = conifer >= 0 && conifer < f.Length ? f[conifer] switch { "1" => true, "0" => false, _ => null } : null;
            trees.Add(new Tree(Num(f[0]), Num(f[1]), Num(f[2]), Num(f[3]), kind, isConifer));
        }
        if (!header) throw new InvalidDataException("Not a trees CSV.");
        return trees;
    }

    /// <summary>
    /// The credit a survey's source asks to be shown, from its comment lines ("Credit: …" on a line of data under a
    /// CC BY license, as ESA WorldCover's tree cover is where the trees were estimated from it); null where it needs
    /// none shown (3DEP's and NOAA's are public domain: their courtesy credit stays in the file).
    /// </summary>
    public static string? CreditOf(Stream stream)
    {
        using var gz = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gz);
        while (reader.ReadLine() is { } line && line.StartsWith('#'))
        {
            int at = line.IndexOf("Credit: ", StringComparison.Ordinal);
            if (at < 0 || !line.Contains("CC BY", StringComparison.Ordinal)) continue;
            string credit = line[(at + "Credit: ".Length)..].Trim();
            return credit.EndsWith('.') ? credit[..^1] : credit;
        }
        return null;
    }

    /// <summary>How many trees <see cref="MarkConifers"/> made conifers and broadleaves, and left to their shape.</summary>
    public readonly record struct ConiferCount(int Conifers, int Broadleaves, int Undecided)
    {
        public int Total => Conifers + Broadleaves + Undecided;
    }

    /// <summary>
    /// Copies a survey (gzipped, as <see cref="Load"/> reads), filling in its <c>conifer</c> column from the land cover
    /// around the course (<see cref="ChooseConifer"/>); a column it had already is replaced. Every other line is copied
    /// as it was. Run when the course is made (the course tool's <c>trees-kind</c>), never as it loads.
    /// </summary>
    public static ConiferCount MarkConifers(Stream input, Stream output, LandCoverGrid cover)
    {
        using var gz = new GZipStream(input, CompressionMode.Decompress);
        using var reader = new StreamReader(gz);
        using var outGz = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true);
        using var writer = new StreamWriter(outGz, new System.Text.UTF8Encoding(false)) { NewLine = "\n" };
        bool header = false;
        int lineNo = 0, conifers = 0, broadleaves = 0, undecided = 0;
        const string note = "# conifer = 1 a conifer, 0 a broadleaf, empty to go by its shape: from the land cover (NLCD forest type) and the crown, by the course tool's trees-kind.";
        while (reader.ReadLine() is { } line)
        {
            lineNo++;
            if (line.Length == 0 || line[0] == '#')
            {
                if (line != note) writer.WriteLine(line);
                continue;
            }
            var f = line.Split(',');
            if (!header)
            {
                if (!line.StartsWith(HeaderStart, StringComparison.Ordinal)) throw new InvalidDataException("Not a trees CSV.");
                header = true;
                writer.WriteLine(note);
                writer.WriteLine(string.Join(',', f.Take(6)) + "," + ConiferColumn);
                continue;
            }
            if (f.Length < 6) throw new InvalidDataException($"Trees CSV line {lineNo} has {f.Length} fields.");
            bool? conifer = ChooseConifer(Num(f[0]), Num(f[1]), Num(f[2]), Num(f[3]), cover);
            if (conifer == true) conifers++; else if (conifer == false) broadleaves++; else undecided++;
            writer.WriteLine(string.Join(',', f.Take(6)) + "," + conifer switch { true => "1", false => "0", null => "" });
        }
        if (!header) throw new InvalidDataException("Not a trees CSV.");
        return new ConiferCount(conifers, broadleaves, undecided);
    }

    /// <summary>
    /// Why a course's land cover can't say which of its trees are conifers, or null when it can. In the tropics and
    /// Hawaii evergreen forest is broadleaf; ESA WorldCover (abroad, and filling gaps in the national data, when the
    /// cover carries its credit) has one class for all trees, which the cover file stores as deciduous.
    /// </summary>
    public static string? WhyNotFromCover(LandCoverGrid cover, Region region) =>
        region is Region.Tropical or Region.Hawaii ? "evergreen forest is broadleaf here"
        : cover.Credit?.Contains("WorldCover", StringComparison.Ordinal) == true ? "the land cover is (partly) ESA WorldCover, which doesn't tell evergreen from deciduous"
        : null;

    /// <summary>
    /// How far the land cover moves the odds of a conifer (in log-odds) in pure evergreen forest (and back, in pure
    /// deciduous): an even guess from the crown becomes nine in ten, and the most conifer-like crown a broadleaf only
    /// one time in two even there.
    /// </summary>
    public const double CoverPull = 2.2;

    /// <summary>
    /// Whether a surveyed tree is a conifer, from the forest type the land cover gives around it (NLCD 41 deciduous, 42
    /// evergreen, 43 mixed, over the 30 m cell it stands in, counted twice, and the eight around it) and how slender its
    /// crown is (the guess <see cref="TreeShape.IsConifer"/> makes without it, pulled toward the forest's kind by up to
    /// <see cref="CoverPull"/>). Null where the cover has no say: little forest around, or as much evergreen as
    /// deciduous (mixed forest), so the tree goes by its shape as before. The same answer on every run and machine.
    /// </summary>
    public static bool? ChooseConifer(double lat, double lon, double height, double crown, LandCoverGrid cover)
    {
        double dLat = (cover.North - cover.South) / cover.Height, dLon = (cover.East - cover.West) / cover.Width;
        int deciduous = 0, evergreen = 0, forest = 0;
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                int weight = i == 0 && j == 0 ? 2 : 1;
                switch (cover.CodeAt(lat + i * dLat, lon + j * dLon))
                {
                    case 41: deciduous += weight; forest += weight; break;
                    case 42: evergreen += weight; forest += weight; break;
                    case 43: forest += weight; break;
                }
            }
        if (forest < 3 || evergreen == deciduous) return null;
        double slender = crown / Math.Max(height, 0.1);
        double chance = Math.Clamp((0.42 - slender) / 0.22, 0.1, 0.9);   // as TreeShape.IsConifer
        double odds = Math.Log(chance / (1 - chance)) + CoverPull * (evergreen - deciduous) / forest;
        return Unit(lat, lon) < 1 / (1 + Math.Exp(-odds));
    }

    /// <summary>A number in [0, 1) from a surveyed place (to the 1e-7 degree the survey writes), the same on every machine.</summary>
    private static double Unit(double lat, double lon)
    {
        ulong h = (ulong)(long)Math.Round(lat * 1e7) * 0x9E3779B97F4A7C15UL ^ (ulong)(long)Math.Round(lon * 1e7) * 0xC2B2AE3D27D4EB4FUL;
        h ^= 0x2545F4914F6CDD1DUL;
        h ^= h >> 33;
        h *= 0xFF51AFD7ED558CCDUL;
        h ^= h >> 33;
        h *= 0xC4CEB9FE1A85EC53UL;
        h ^= h >> 33;
        return (h >> 11) / (double)(1UL << 53);
    }

    private static double Num(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
}
