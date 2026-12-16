using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace GrimesGolf.Core.Course;

/// <summary>
/// A short hash of what a course plays like (each hole's number, par, tee, pin and aim point, the outline of everything
/// a ball can land on, the ground heights, the trees and the buildings), so two PCs can check they built the same course from their
/// copies of its files before playing online. Anything that changes where a ball goes changes it, the sea in the land
/// around included (<see cref="SeaSheet"/>: the one part of a course's horizon files that plays).
/// </summary>
public static class CourseFingerprint
{
    /// <remarks>
    /// The heights hashed are the ones played on, so tees built level (<see cref="Terrain.LevelTees"/>) are in it:
    /// a course with elevation data has a different fingerprint from the one builds before leveled tees gave it
    /// (online play already needs the same build on every PC, so that only shows between builds). The trees cleared
    /// from round the tees follow from the trees and tees hashed here, so they need nothing of their own.
    /// Where the course's landmarks change which trees stand (named trees, stands, clear rings), or the trees that stand
    /// differ from the survey otherwise (trees under a building's or a prop's roof taken out, palms added under the
    /// canopy: <see cref="Course.TreesChangedAtLoad"/>), the trees that stand are hashed as well; every other course
    /// keeps the fingerprint it had.
    /// The buildings that stand (<see cref="Course.SolidBuildings"/>) are hashed since a ball comes off them: their
    /// footprints and their heights, which with the ground hashed here make their walls and roofs
    /// (<see cref="BuildingShape"/>). A course with none keeps the fingerprint it had; one with buildings has a new one
    /// (players online on an older build, where buildings were scenery, have a different fingerprint, as between any
    /// two builds that play differently).
    /// In the desert, the trees that play as another form than their crowns alone would make them (palms, columns, short
    /// trees that aren't conifers: <see cref="TreeShape.FormOf"/>) are hashed too: until its tree pack was made they
    /// played as conifers and broadleaves, so an older build plays those courses differently.
    /// </remarks>
    public static string Of(Course course) => Of(course, course.Holes);

    /// <summary>The same for a round on only some of the course's holes (what online play checks).</summary>
    public static string Of(Course course, IReadOnlyList<Hole> holes) => Of(holes, course.Terrain, course.Trees,
        course.Landmarks.ChangesTrees || course.TreesChangedAtLoad ? course.StandingTrees ?? course.NamedTrees : null, course.SolidBuildings, course.Region, LandmarkProps.Of(course));

    /// <param name="landmarked">The trees that stand once the landmarks are in, where the landmarks change them (else null).</param>
    /// <param name="buildings">The buildings that stand (<see cref="Course.SolidBuildings"/>), or none.</param>
    /// <param name="region">Where the course is: in the desert, the forms of its trees are hashed.</param>
    /// <param name="props">The course's props: only those with a height of their own are hashed (a lighthouse its real
    /// height, which a ball meets), so every course without one keeps the fingerprint it had.</param>
    public static string Of(IReadOnlyList<Hole> holes, Terrain? terrain, IReadOnlyList<CourseTree>? trees = null, IReadOnlyList<CourseTree>? landmarked = null,
        IReadOnlyList<CourseBuilding>? buildings = null, Region region = default, IReadOnlyList<PlacedProp>? props = null)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var sb = new StringBuilder();
        string F(double v) => Math.Round(v, 2).ToString("0.00", CultureInfo.InvariantCulture);
        string P(P2 p) => $"{F(p.X)},{F(p.Z)}";
        void Shapes(string kind, IReadOnlyList<Shape> shapes)
        {
            sb.Append(kind).Append(shapes.Count).Append(':');
            foreach (var shape in shapes)
                switch (shape)
                {
                    case Polygon s:
                        foreach (var p in s.Points) sb.Append(P(p)).Append(' ');
                        // (Only where there are any, so a course without islands keeps the fingerprint it had.)
                        foreach (var hole in s.Holes) { sb.Append('-'); foreach (var p in hole.Points) sb.Append(P(p)).Append(' '); }
                        sb.Append(';');
                        break;
                    case Strip s: foreach (var p in s.Points) sb.Append(P(p)).Append(' '); sb.Append(F(s.Width)).Append(';'); break;
                    case Ellipse s: sb.Append($"{P(s.Center)} {F(s.RadiusX)} {F(s.RadiusZ)} {F(s.RotationDeg)};"); break;
                }
            sb.Append('\n');
        }
        void Flush()
        {
            hash.AppendData(Encoding.UTF8.GetBytes(sb.ToString()));
            sb.Clear();
        }

        foreach (var h in holes)
        {
            sb.Append($"{h.Number}|{h.Par}|{P(h.Tee)}|{P(h.Pin)}|{P(h.TeeAim)}\n");
            Shapes("F", h.Fairways);
            Shapes("G", h.Greens);
            Shapes("B", h.Bunkers);
            Shapes("W", h.Water);
            Shapes("C", h.CartPaths);
            Shapes("R", h.Bridges);
            // (Only where the ground beyond the turf is a lie of its own, so every other course keeps the fingerprint it had.)
            if (h.Native != NativeGround.Grass) { sb.Append($"N|{h.Native}\n"); Shapes("T", h.Turf); }
            foreach (var kind in h.NativeAreas.Select(a => a.Kind).Distinct())
                Shapes($"N{kind}", h.NativeAreas.Where(a => a.Kind == kind).Select(a => a.Shape).ToList());
            Flush();
        }
        if (terrain != null)
        {
            sb.Append($"T|{terrain.CountX}|{terrain.CountZ}|{F(terrain.Cell)}|{F(terrain.Datum)}|{P(terrain.Origin)}\n");
            Flush();
            // Every height, to the hundredth of a world unit (as whole numbers: this is the bulk of it, and a big course has millions).
            var row = new int[terrain.CountZ];
            for (int i = 0; i < terrain.CountX; i++)
            {
                for (int j = 0; j < terrain.CountZ; j++) row[j] = (int)Math.Round(terrain.HeightAt(i, j) * 100);
                hash.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes<int>(row));
            }
        }
        if (trees != null)
        {
            // A tree its survey says is a conifer or not is marked so (it's the shape a ball meets); the rest, and so every
            // course whose survey says nothing of it, hash as they always did.
            foreach (var t in trees)
                sb.Append($"{P(t.At)} {F(t.Height)} {F(t.Crown)}{t.Conifer switch { true => " c", false => " b", null => "" }}\n");
            Flush();
        }
        // (Only in the desert, whose trees changed form when its pack was made; every other course keeps the fingerprint it had.)
        if (trees != null && region == Region.Desert)
        {
            foreach (var t in trees)
                if (TreeShape.FormOf(t, region) is var form && form != TreeShape.Form(TreeShape.IsConifer(t)))
                    sb.Append($"DF|{P(t.At)} {form switch { TreeForm.Palm => 'p', TreeForm.Column => 'k', _ => 'b' }}\n");
            Flush();
        }
        // The sea drawn over the course's ground is water to the ball (SeaSheet). Only where a course has one, so every
        // other course keeps the fingerprint it had.
        if (holes.Count > 0 && holes[0].Sea is { } sea)
        {
            var s = sea.Sea;
            string D(double v) => v.ToString("R", CultureInfo.InvariantCulture);
            sb.Append($"S|{F(sea.Top)}|{s.Width}|{s.Height}|{D(s.West)}|{D(s.South)}|{D(s.East)}|{D(s.North)}|");
            foreach (bool wet in sea.Cells()) sb.Append(wet ? '1' : '0');
            sb.Append('\n');
            Flush();
            // Its shore where a surveyed line gives it (Shoreline): only for a course with one, so the rest keep theirs.
            if (s.Line is { } line)
            {
                sb.Append($"SL|{P(line.Origin)}|{line.CountX}|{line.CountZ}\n");
                Flush();
                var values = line.Values().ToArray();
                hash.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes<int>(values));
            }
        }
        if (landmarked != null)
        {
            sb.Append("L|\n");
            foreach (var t in landmarked) sb.Append($"{P(t.At)} {F(t.Height)} {F(t.Crown)} {(TreeShape.IsConifer(t) ? 'c' : 'b')}{(t.Understory ? " u" : "")}\n");
            Flush();
        }
        // The buildings a ball comes off (only where there are any, so every other course keeps the fingerprint it had).
        if (buildings is { Count: > 0 })
        {
            sb.Append("BL|").Append(buildings.Count).Append('\n');
            foreach (var b in buildings)
            {
                foreach (var p in b.Footprint.Points) sb.Append(P(p)).Append(' ');
                sb.Append(b.Eave is { } eave ? F(eave) : "-").Append(' ').Append(b.Top is { } top ? F(top) : "-").Append('\n');
                if (sb.Length > 1 << 16) Flush();
            }
            Flush();
        }
        foreach (var p in props ?? [])
            if (p.Height is { } tall) sb.Append($"PH|{p.Kind}|{P(p.At)}|{F(tall)}\n");
        Flush();
        return Convert.ToHexString(hash.GetHashAndReset(), 0, 8).ToLowerInvariant();
    }
}
