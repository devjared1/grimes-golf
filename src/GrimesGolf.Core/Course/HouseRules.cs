using System.Text.Json.Serialization;

namespace GrimesGolf.Core.Course;

/// <summary>
/// Friendly rules for a round. The defaults are strict (no mulligans, 2 ft tap-ins, hole out every hole).
/// </summary>
/// <param name="Mulligans">Shots per round that can be taken again without counting.</param>
/// <param name="GimmeUnits">
/// (Saved as "GimmeMetres", the name in settings files and rounds already written; the value is in world units.)
/// Radius of the gimme circle around the hole: putts finishing inside it are tapped in for one more stroke (0 = hole
/// everything out). The settings screen offers <see cref="GimmeFeetChoices"/>.
/// </param>
/// <param name="PickUpAtDoublePar">Stop a hole once the strokes reach twice its par, and score it as double par.</param>
/// <param name="AutoAlignPutts">On the green, aim along the putt's read (allowing for the break) rather than straight at the hole.</param>
/// <param name="AutoPutt">
/// Nobody putts: a ball that comes to rest on the green is putted out by the game (<see cref="AutoPutter"/>), and the
/// gimme circle isn't used. A player whose launch monitor can't read putts auto-putts whatever this says
/// (<see cref="HoleRound.AutoPutt"/>).
/// </param>
public sealed record HouseRules(int Mulligans = 0, [property: JsonPropertyName("GimmeMetres")] double GimmeUnits = HouseRules.DefaultGimmeUnits, bool PickUpAtDoublePar = false,
                                bool AutoAlignPutts = false, bool AutoPutt = false)
{
    /// <summary>About 2 ft.</summary>
    public const double DefaultGimmeUnits = 0.6;

    /// <summary>The gimme circles the settings offer (ft), and the one a new player starts with.</summary>
    public static readonly int[] GimmeFeetChoices = { 4, 6, 8, 10, 12 };
    public const int DefaultGimmeFeet = 6;

    public static readonly HouseRules Strict = new();

    /// <summary>The gimme circle's radius in feet.</summary>
    [JsonIgnore] public double GimmeFeet => GimmeUnits / Units.FeetToWorld;

    /// <summary>Most strokes a hole can count under these rules (null = no limit).</summary>
    public int? MaxScore(int par) => PickUpAtDoublePar ? 2 * par : null;

    /// <summary>
    /// "2 mulligans each, 6 ft gimmes, pick up at double par"; with auto-putting, that in place of the gimmes.
    /// <paramref name="monitorCantPutt"/>: the launch monitor can't read putts, so auto-putting is on whatever the rule says.
    /// </summary>
    public string Summary(bool monitorCantPutt = false)
    {
        if (monitorCantPutt)
            return (this with { AutoPutt = true }).Summary().Replace("auto-putting", "auto-putting (the launch monitor can't read putts)");
        var parts = new List<string>
        {
            Mulligans > 0 ? $"{Mulligans} mulligan{(Mulligans == 1 ? "" : "s")} each" : "no mulligans",
            AutoPutt ? "auto-putting" : GimmeUnits > 0 ? $"{GimmeFeet:0.#} ft gimmes" : "hole everything out",
        };
        if (!AutoPutt && AutoAlignPutts) parts.Add("putts auto-aligned");
        if (PickUpAtDoublePar) parts.Add("pick up at double par");
        return string.Join(", ", parts);
    }
}
