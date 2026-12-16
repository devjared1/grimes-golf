using GrimesGolf.Core.Audio;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>A course sounds like where it is (<see cref="Ambience"/>).</summary>
public class AmbienceTests
{
    private static double Loudness(short[] s) => Math.Sqrt(s.Average(v => (double)v * v)) / short.MaxValue;

    [Fact]
    public void EveryRegionHasASoundAndTheSeaAddsSurf()
    {
        foreach (var region in Enum.GetValues<Region>())
        {
            var inland = Ambience.For(region, sea: false);
            Assert.True(inland.Wind + inland.Birds + inland.Insects > 0);
            Assert.Equal(0, inland.Surf);
            Assert.True(Ambience.For(region, sea: true).Surf > 0);
        }
        Assert.True(Ambience.For(Region.Plains, false).Wind > Ambience.For(Region.Southeast, false).Wind);
        Assert.True(Ambience.For(Region.Southeast, false).Birds > Ambience.For(Region.Desert, false).Birds);
    }

    [Fact]
    public void TheLoopComesRoundWithoutAJump()
    {
        var mix = Ambience.For(Region.Southeast, sea: true);
        var loop = Ambience.Loop(mix);
        Assert.Equal((int)(Ambience.LoopSeconds * Ambience.SampleRate), loop.Length);
        Assert.Equal(loop, Ambience.Loop(mix));   // the same every time
        // From its last sample to its first is no bigger a step than between neighbors anywhere in it.
        int biggest = 0;
        for (int i = 1; i < loop.Length; i++) biggest = Math.Max(biggest, Math.Abs(loop[i] - loop[i - 1]));
        Assert.True(Math.Abs(loop[0] - loop[^1]) <= biggest);
        Assert.InRange(loop.Max(v => Math.Abs((int)v)), 1000, short.MaxValue * 0.51);
    }

    [Fact]
    public void TheDesertIsQuieterThanTheWoodsAndThePlainsWindier()
    {
        double desert = Loudness(Ambience.Loop(Ambience.For(Region.Desert, false)));
        double woods = Loudness(Ambience.Loop(Ambience.For(Region.Southeast, false)));
        double plains = Loudness(Ambience.Loop(Ambience.For(Region.Plains, false)));
        Assert.True(desert > 0 && desert < woods, $"desert {desert}, woods {woods}");
        Assert.True(plains > desert, $"plains {plains}, desert {desert}");
    }
}
