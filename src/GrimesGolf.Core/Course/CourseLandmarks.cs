using System.Text.Json;

namespace GrimesGolf.Core.Course;

/// <summary>
/// Scenery particular to one course that the map doesn't tell: which of its bridges are stone arch bridges, and
/// where its beds of azaleas are. Hand-made (<c>tools/landmarks/&lt;course id&gt;.json</c>) and carried in the
/// course's <c>course.json</c> as <c>landmarks</c>, in latitude and longitude, so it stays put if the course is made
/// again. Scenery only: the hole plays the same with or without it, and it's no part of the course's fingerprint.
/// </summary>
/// <param name="StoneBridges">A mapped bridge within <see cref="BridgeReach"/> of one of these points is a stone arch bridge.</param>
/// <param name="AzaleaBeds">The outlines the azaleas are planted in (only on the rough inside them).</param>
public sealed record CourseLandmarks(IReadOnlyList<P2> StoneBridges, IReadOnlyList<Polygon> AzaleaBeds)
{
    public static readonly CourseLandmarks None = new(Array.Empty<P2>(), Array.Empty<Polygon>());

    /// <summary>How near a bridge one of <see cref="StoneBridges"/> must be to mean it (wu).</summary>
    public const double BridgeReach = 6;

    public bool IsStoneBridge(Shape bridge) => StoneBridges.Any(p => bridge.DistanceTo(p) <= BridgeReach);

    // L2 (props): the objects from the prop library, as written (see LandmarkProps.cs, which reads and places them).
    /// <summary>Grandstands, tents, towers and the rest of the prop library, in latitude and longitude (<see cref="LandmarkProps.Place"/>).</summary>
    public IReadOnlyList<LandmarkProp> Props { get; init; } = Array.Empty<LandmarkProp>();

    /// <summary>
    /// Reads <c>{ "stoneBridges": [[lat, lon], …], "azaleas": [[[lat, lon], …], …] }</c>. Anything that can't be read
    /// is left out (a course never fails to load over scenery).
    /// </summary>
    public static CourseLandmarks Parse(string? json, GeoFrame frame)
    {
        if (string.IsNullOrWhiteSpace(json)) return None;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return None;
            P2? Point(JsonElement e) =>
                e.ValueKind == JsonValueKind.Array && e.GetArrayLength() == 2
                && e[0].ValueKind == JsonValueKind.Number && e[1].ValueKind == JsonValueKind.Number
                && e[0].TryGetDouble(out double lat) && e[1].TryGetDouble(out double lon) && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180 ? frame.Point(lat, lon) : null;
            IEnumerable<JsonElement> List(string key) =>
                root.TryGetProperty(key, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : [];
            var bridges = List("stoneBridges").Select(Point).OfType<P2>().ToList();
            var beds = List("azaleas")
                .Where(bed => bed.ValueKind == JsonValueKind.Array)
                .Select(bed => bed.EnumerateArray().Select(Point).OfType<P2>().ToList())
                .Where(points => points.Count >= 3)
                .Select(points => new Polygon(points)).ToList();
            var props = LandmarkProps.Parse(root);   // L2 (props)
            return bridges.Count == 0 && beds.Count == 0 && props.Count == 0 ? None : new CourseLandmarks(bridges, beds) { Props = props };
        }
        catch (JsonException)
        {
            return None;
        }
    }
}
