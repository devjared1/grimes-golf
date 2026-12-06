using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>The soft shade baked into the ground for the scenery: hollows and the ground under trees.</summary>
public sealed class GroundShadeTests
{
    private static readonly P2 Min = new(-100, -60), Max = new(100, 60);

    [Fact]
    public void FlatOpenGroundIsInFullLight()
    {
        var shade = GroundShade.Bake(_ => 12.5, [], Min, Max);
        Assert.Equal((60, 100), (shade.Width, shade.Height));
        Assert.All(shade.Values, v => Assert.Equal(255, v));
        Assert.Equal(1, shade.At(new P2(500, 500)));   // and so is everything outside the grid
    }

    [Fact]
    public void AHollowIsDarkerThanTheGroundAroundItAndAKnollIsNot()
    {
        // A bowl 3 deep and a knoll 3 high, each about 10 across.
        double Height(P2 p) => -3 * Math.Exp(-((p.X + 40) * (p.X + 40) + p.Z * p.Z) / 50) + 3 * Math.Exp(-((p.X - 40) * (p.X - 40) + p.Z * p.Z) / 50);
        var shade = GroundShade.Bake(Height, [], Min, Max);
        double bowl = shade.At(new P2(-40, 0)), knoll = shade.At(new P2(40, 0)), open = shade.At(new P2(0, 40));
        Assert.Equal(1, open, 2);
        Assert.Equal(1, knoll, 2);
        Assert.InRange(bowl, GroundShade.DeepestHollow - 0.01, 0.9);
        // The foot of the knoll is shaded by it; its top isn't.
        Assert.True(shade.At(new P2(40, 9)) < knoll);
    }

    [Fact]
    public void GroundUnderACrownIsShadedMostByTheTrunkAndNotBeyondIt()
    {
        var shade = GroundShade.Bake(null, [(new P2(0, 0), 6.0)], Min, Max);
        double trunk = shade.At(new P2(0.5, 0.5)), half = shade.At(new P2(4, 0)), outside = shade.At(new P2(9, 0));
        Assert.InRange(trunk, GroundShade.DeepestCanopy - 0.01, 0.75);
        Assert.True(trunk < half && half < 1);
        Assert.Equal(1, outside);
    }

    [Fact]
    public void WoodsAreNoDarkerThanTheFloor()
    {
        var crowns = Enumerable.Range(0, 40).Select(i => (new P2(i % 5 - 2, i / 5 - 4), 8.0));
        var shade = GroundShade.Bake(null, crowns, Min, Max);
        Assert.Equal(GroundShade.DeepestCanopy, shade.At(new P2(0, 0)), 2);
    }

    [Fact]
    public void TreesOffTheGridAreIgnored()
    {
        var shade = GroundShade.Bake(null, [(new P2(5000, 5000), 6.0), (new P2(-101, 0), 0.0)], Min, Max);
        Assert.All(shade.Values, v => Assert.Equal(255, v));
    }
}
