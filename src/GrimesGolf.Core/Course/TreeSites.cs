namespace GrimesGolf.Core.Course;

/// <summary>
/// Whether each surveyed tree stands on wet ground: mapped water close by, or what the land cover map
/// (<c>horizon.cover</c>, NLCD at 30 m) calls wetland. The survey says how tall and wide a tree is but never what it is;
/// this is a clue to its species. Scenery only, like the land cover itself: it picks which species is drawn
/// (<see cref="TreeCatalog.Choose"/>) and nothing about the shape a ball meets.
/// </summary>
public static class TreeSites
{
    /// <summary>A tree this close to mapped water (wu) stands on wet ground.</summary>
    public const double WetReach = 15;

    /// <summary>Whether an NLCD class code is wetland (90 woody, 95 herbaceous).</summary>
    public static bool IsWetland(int nlcd) => nlcd is 90 or 95;

    /// <summary>
    /// The trees with <see cref="CourseTree.Wet"/> set from the mapped water and, where there is any and the course
    /// knows where it is on the earth, the land cover.
    /// </summary>
    public static IReadOnlyList<CourseTree> Mark(IReadOnlyList<CourseTree> trees, LandCoverGrid? cover, GeoFrame? frame, IReadOnlyList<Shape> water)
    {
        bool mapped = cover != null && frame != null;
        if (!mapped && water.Count == 0) return trees;
        var marked = new List<CourseTree>(trees.Count);
        foreach (var t in trees)
        {
            bool wetland = false;
            if (mapped)
            {
                double lat = frame!.Value.Lat(t.At), lon = frame.Value.Lon(t.At);
                wetland = cover!.Covers(lat, lon) && IsWetland(cover.CodeAt(lat, lon));
            }
            marked.Add(t with { Wet = wetland || water.Any(w => w.IsNear(t.At, WetReach)) });
        }
        return marked;
    }
}
