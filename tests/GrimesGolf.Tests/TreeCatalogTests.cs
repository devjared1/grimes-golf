using System.Text.Json;
using GrimesGolf.Core.Course;
using Xunit;

namespace GrimesGolf.Tests;

/// <summary>The list of tree models (scenery), and that the models' maker and the game agree on the shape a ball meets.</summary>
public sealed class TreeCatalogTests
{
    private const string Json = """
        { "format": 1, "impostor": { "frames": 8, "span": 1.36, "center": [0, 0.5, 0] }, "species": [
          { "id": "oak", "name": "Oak", "kind": "broadleaf", "stands": false, "share": 1, "leafColor": [0.1, 0.2, 0.05], "leafMean": [0.5, 0.6, 0.4],
            "barkColor": [0.3, 0.3, 0.3], "bark": "furrowed", "barkTile": 1.5,
            "variants": [ { "id": "oak-1", "aspect": 0.6 }, { "id": "oak-2", "aspect": 0.9 }, { "id": "oak-3", "aspect": 1.1 } ] },
          { "id": "gum", "name": "Gum", "kind": "broadleaf", "stands": false, "share": 1, "leafColor": [0.1, 0.2, 0.05], "leafMean": [0.5, 0.6, 0.4],
            "barkColor": [0.3, 0.3, 0.3], "bark": "furrowed", "barkTile": 1.5, "variants": [ { "id": "gum-1", "aspect": 0.7 } ] },
          { "id": "pine", "name": "Pine", "kind": "conifer", "stands": true, "share": 2, "leafColor": [0.1, 0.2, 0.05], "leafMean": [0.5, 0.6, 0.4],
            "barkColor": [0.3, 0.3, 0.3], "bark": "plated", "barkTile": 1.5, "variants": [ { "id": "pine-1", "aspect": 0.5 } ] }
        ] }
        """;

    [Fact]
    public void ReadsTheListTheToolWrites()
    {
        var c = TreeCatalog.Parse(Json)!;
        Assert.Equal(3, c.Species.Count);
        Assert.Equal((8, 1.36), (c.Frames, c.Span));
        Assert.Equal((0, 0.5, 0), c.Center);
        Assert.True(c.Species[2].Conifer);
        Assert.Equal("oak-2", c.Species[0].Variants[1].Id);
        Assert.Equal(0.2f, c.Species[0].LeafColor[1]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("""{ "format": 2, "impostor": { "frames": 8, "span": 1, "center": [0, 0, 0] }, "species": [] }""")]
    [InlineData("""{ "format": 1, "impostor": { "frames": 8, "span": 1, "center": [0, 0, 0] }, "species": [] }""")]
    public void AListItCannotUseIsNoList(string json) => Assert.Null(TreeCatalog.Parse(json));

    [Fact]
    public void ATreeGetsAModelOfItsOwnKindBuiltMostLikeIt()
    {
        var c = TreeCatalog.Parse(Json)!;
        for (int i = 0; i < 500; i++)
        {
            double x = i * 13.7 - 900, z = i * 7.3 - 400;
            var pine = c.Choose(x, z, conifer: true, 0.5)!.Value;
            Assert.True(c.Species[pine.Species].Conifer);
            var leafy = c.Choose(x, z, conifer: false, 1.3)!.Value;
            Assert.False(c.Species[leafy.Species].Conifer);
            if (leafy.Species == 0) Assert.Equal(2, leafy.Variant);   // the widest oak for a wide tree
            Assert.Equal(leafy, c.Choose(x, z, conifer: false, 1.3));   // the same every time
        }
        Assert.Equal(0, c.Choose(3, 4, false, 0.5) is { Species: 0 } o ? o.Variant : 0);
    }

    [Fact]
    public void EverySpeciesTurnsUpAndNeighborsMostlyMatch()
    {
        var c = TreeCatalog.Parse(Json)!;
        var seen = new int[c.Species.Count];
        int pairs = 0, same = 0;
        for (int i = 0; i < 4000; i++)
        {
            double x = i % 80 * 31.0, z = i / 80 * 29.0;
            int a = c.Choose(x, z, false, 0.8)!.Value.Species, b = c.Choose(x + 3, z + 2, false, 0.8)!.Value.Species;
            seen[a]++;
            pairs++;
            if (a == b) same++;
        }
        Assert.True(seen[0] > 800 && seen[1] > 800, $"oak {seen[0]}, gum {seen[1]}");
        Assert.True(same > pairs * 0.65, $"{same} of {pairs} neighbors match");
    }

    /// <summary>The list above with how tall each species grows and a species of wet ground, as a pack built now has them.</summary>
    private static readonly string Grown = Json
        .Replace("\"id\": \"oak\",", "\"id\": \"oak\", \"maxHeight\": 30,")
        .Replace("\"id\": \"gum\",", "\"id\": \"gum\", \"maxHeight\": 18, \"wet\": true,");

    [Fact]
    public void AListFromBeforeHeightsGrowsAnythingAnywhere()
    {
        var old = TreeCatalog.Parse(Json)!;
        Assert.All(old.Species, s => Assert.Equal(double.PositiveInfinity, s.MaxHeight));
        Assert.All(old.Species, s => Assert.False(s.Wet));
        // So a tree's height and wet ground change nothing about which model it gets.
        for (int i = 0; i < 300; i++)
        {
            double x = i * 17.3 - 900, z = i * 11.1 - 400;
            Assert.Equal(old.Choose(x, z, false, 0.8), old.Choose(x, z, false, 0.8, height: 40, wet: true));
        }
        var grown = TreeCatalog.Parse(Grown)!;
        Assert.Equal((30.0, false), (grown.Species[0].MaxHeight, grown.Species[0].Wet));
        Assert.Equal((18.0, true), (grown.Species[1].MaxHeight, grown.Species[1].Wet));
    }

    [Fact]
    public void NoSpeciesIsDrawnTallerThanItGrows()
    {
        var c = TreeCatalog.Parse(Grown)!;
        int gums = 0;
        for (int i = 0; i < 2000; i++)
        {
            double x = i % 50 * 31.0, z = i / 50 * 29.0;
            Assert.Equal(0, c.Choose(x, z, false, 0.8, height: 22)!.Value.Species);
            // Where nothing of its kind grows so tall, the tallest-growing species stands in.
            Assert.Equal(0, c.Choose(x, z, false, 0.8, height: 45)!.Value.Species);
            if (c.Choose(x, z, false, 0.8, height: 12)!.Value.Species == 1) gums++;
        }
        Assert.True(gums > 400, $"{gums} short trees were gums");
    }

    [Fact]
    public void MostTreesOnWetGroundAreItsSpecies()
    {
        var c = TreeCatalog.Parse(Grown)!;
        int wet = 0, dry = 0, conifers = 0;
        for (int i = 0; i < 2000; i++)
        {
            double x = i % 50 * 31.0, z = i / 50 * 29.0;
            if (c.Choose(x, z, false, 0.8, height: 12, wet: true)!.Value.Species == 1) wet++;
            if (c.Choose(x, z, false, 0.8, height: 12)!.Value.Species == 1) dry++;
            // A conifer has no species of wet ground here: it's whatever it would be.
            if (c.Choose(x, z, true, 0.5, height: 12, wet: true) == c.Choose(x, z, true, 0.5, height: 12)) conifers++;
            // Nor does a wet tree too tall for the wet ground's species get it.
            Assert.Equal(0, c.Choose(x, z, false, 0.8, height: 22, wet: true)!.Value.Species);
        }
        Assert.True(wet > 1600 && wet > dry + 400, $"{wet} wet and {dry} dry trees were gums");
        Assert.Equal(2000, conifers);
    }

    [Fact]
    public void ASpeciesIsDrawnOnlyWhereItGrows()
    {
        var c = TreeCatalog.Parse(Json.Replace("\"id\": \"gum\",", "\"id\": \"gum\", \"ranges\": [[30, -90, 35, -80], [10, -70, 12, -60]],")
            .Replace("\"id\": \"pine\",", "\"id\": \"pine\", \"ranges\": [[30, -90, 35, -80]],"))!;
        int inside = 0, second = 0, unknown = 0;
        for (int i = 0; i < 1000; i++)
        {
            double x = i % 50 * 31.0, z = i / 50 * 29.0;
            if (c.Choose(x, z, TreeForm.Broadleaf, 0.8, place: (32, -85))!.Value.Species == 1) inside++;
            if (c.Choose(x, z, TreeForm.Broadleaf, 0.8, place: (11, -65))!.Value.Species == 1) second++;
            if (c.Choose(x, z, TreeForm.Broadleaf, 0.8)!.Value.Species == 1) unknown++;
            Assert.Equal(0, c.Choose(x, z, TreeForm.Broadleaf, 0.8, place: (40, -85))!.Value.Species);
            // Where nothing of its form grows, the tree is still drawn.
            Assert.Equal(2, c.Choose(x, z, TreeForm.Conifer, 0.5, place: (40, -85))!.Value.Species);
        }
        Assert.True(inside > 200 && inside == second && inside == unknown, $"{inside}, {second}, {unknown}");
    }

    /// <summary>The desert's columns: where the pack draws each is where the game lets there be any.</summary>
    [Theory]
    [InlineData("trees-desert", "saguaro")]
    [InlineData("trees-desert", "joshua-tree")]
    public void TheDesertPacksRangesAreTheGames(string pack, string species)
    {
        string folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "GrimesGolf.sln"))) folder = Path.GetDirectoryName(folder)!;
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "tools", "trees", "species", pack, species + ".json")));
        var box = Assert.Single(doc.RootElement.GetProperty("ranges").EnumerateArray().ToList()).EnumerateArray().Select(v => v.GetDouble()).ToArray();
        Assert.Equal(species == "saguaro" ? TreeShape.Saguaros : TreeShape.JoshuaTrees, new GeoBox(box[0], box[1], box[2], box[3]));
    }

    [Fact]
    public void NoModelOfAKindMeansNoChoice()
    {
        var c = TreeCatalog.Parse(Json.Replace("\"conifer\"", "\"broadleaf\""))!;
        Assert.Null(c.Choose(1, 2, conifer: true, 0.5));
    }

    /// <summary>
    /// tools/trees/envelope.json is the model maker's copy of <see cref="TreeShape"/>: every model is grown to fill,
    /// and checked to stay inside, the shape it describes. If the two differ, balls would hit air or pass through leaves.
    /// </summary>
    [Fact]
    public void TheModelMakersShapeIsTheOneBallsMeet()
    {
        string folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "GrimesGolf.sln"))) folder = Path.GetDirectoryName(folder)!;
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "tools", "trees", "envelope.json")));
        var conifer = doc.RootElement.GetProperty("conifer");
        var broadleaf = doc.RootElement.GetProperty("broadleaf");
        var palm = doc.RootElement.GetProperty("palm");
        var column = doc.RootElement.GetProperty("column");
        double D(JsonElement e, string name) => e.GetProperty(name).GetDouble();

        Assert.Equal(TreeShape.ConiferReach, D(conifer, "reach"));
        Assert.Equal(TreeShape.BroadleafReach, D(broadleaf, "reach"));
        Assert.Equal(TreeShape.Sunk, D(doc.RootElement, "sunk"));

        // The same curve as treegen.py's crown_reach, level by level, for a tree 20 tall whose mesh is 10 wide.
        var tree = new CourseTree(new P2(0, 0), 20, 4, default);
        const double width = 10;
        for (int i = 0; i <= 200; i++)
        {
            double y = i / 200.0;
            double k = Math.Clamp((y - D(conifer, "bottom")) / D(conifer, "tierSpan"), 0, 1);
            double rim = 0.33 * Math.Pow(1 - k * 0.92, 0.9) + 0.02;
            if (y > D(conifer, "tierTop")) rim *= (1 - y) / (1 - D(conifer, "tierTop"));
            if (y < D(conifer, "bottom")) rim = 0;
            Assert.Equal(TreeShape.CrownRadiusAt(tree, true, width, y * 20), rim * width, 9);

            double v = (y - D(broadleaf, "middle")) / D(broadleaf, "halfHeight");
            double egg = Math.Abs(v) >= 1 ? 0 : D(broadleaf, "reach") * Math.Sqrt(1 - v * v);
            Assert.Equal(TreeShape.CrownRadiusAt(tree, false, width, y * 20), egg * width, 9);

            double w = (y - D(palm, "middle")) / D(palm, "halfHeight");
            double ball = Math.Abs(w) >= 1 ? 0 : D(palm, "reach") * Math.Sqrt(1 - w * w);
            Assert.Equal(TreeShape.CrownRadiusAt(tree, TreeForm.Palm, width, y * 20), ball * width, 9);

            double arms = y < D(column, "bottom") ? 0 : D(column, "reach");
            Assert.Equal(TreeShape.CrownRadiusAt(tree, TreeForm.Column, width, y * 20), arms * width, 9);
        }
        Assert.Equal(TreeShape.PalmReach, D(palm, "reach"));
        Assert.Equal(TreeShape.ColumnReach, D(column, "reach"));
        Assert.Equal(TreeShape.ColumnBottom, D(column, "bottom"));
    }

    private const string Palms = """
        { "format": 2, "impostor": { "frames": 8, "span": 1.36, "center": [0, 0.5, 0] }, "species": [
          { "id": "oak", "name": "Oak", "kind": "broadleaf", "stands": false, "share": 1, "leafColor": [0.1, 0.2, 0.05], "leafMean": [0.5, 0.6, 0.4],
            "barkColor": [0.3, 0.3, 0.3], "bark": "furrowed", "barkTile": 1.5, "variants": [ { "id": "oak-1", "aspect": 0.9 } ] },
          { "id": "myrtle", "name": "Myrtle", "kind": "broadleaf", "stands": false, "share": 3, "tallest": 9, "leafColor": [0.1, 0.2, 0.05], "leafMean": [0.5, 0.6, 0.4],
            "barkColor": [0.3, 0.3, 0.3], "bark": "smooth", "barkTile": 1, "variants": [ { "id": "myrtle-1", "aspect": 0.9 } ] },
          { "id": "sabal", "name": "Sabal", "kind": "palm", "stands": true, "share": 1, "tallest": 25, "leafColor": [0.1, 0.2, 0.05], "leafMean": [0.5, 0.6, 0.4],
            "barkColor": [0.3, 0.3, 0.3], "bark": "smooth", "barkTile": 1.2, "variants": [ { "id": "sabal-1", "aspect": 0.42 }, { "id": "sabal-2", "aspect": 0.74 } ] },
          { "id": "saguaro", "name": "Saguaro", "kind": "column", "stands": false, "share": 1, "leafColor": [0.1, 0.2, 0.05], "leafMean": [0.5, 0.6, 0.4],
            "barkColor": [0.3, 0.3, 0.3], "bark": "smooth", "barkTile": 1, "variants": [ { "id": "saguaro-1", "aspect": 0.3 } ] },
          { "id": "bamboo", "name": "Bamboo", "kind": "grove", "stands": false, "share": 1, "leafColor": [0.1, 0.2, 0.05], "leafMean": [0.5, 0.6, 0.4],
            "barkColor": [0.3, 0.3, 0.3], "bark": "smooth", "barkTile": 1, "variants": [ { "id": "bamboo-1", "aspect": 0.3 } ] }
        ] }
        """;

    [Fact]
    public void A_list_says_which_species_play_as_palms()
    {
        var c = TreeCatalog.Parse(Palms)!;
        // (A form this version doesn't know is left out: its models fit no shape a ball meets here.)
        Assert.Equal(new[] { "oak", "myrtle", "sabal", "saguaro" }, c.Species.Select(s => s.Id));
        Assert.Equal(TreeForm.Palm, c.Species[2].Form);
        Assert.Equal(TreeForm.Column, c.Species[3].Form);
        Assert.Equal(25, c.Species[2].MaxHeight);
        Assert.Equal(double.PositiveInfinity, c.Species[0].MaxHeight);
        Assert.True(c.Has(TreeForm.Palm));
        Assert.False(c.Has(TreeForm.Conifer));
        Assert.False(TreeCatalog.Parse(Json)!.Has(TreeForm.Palm));
    }

    [Fact]
    public void A_palm_gets_a_palm_and_nothing_else_does()
    {
        var c = TreeCatalog.Parse(Palms)!;
        for (int i = 0; i < 500; i++)
        {
            double x = i * 13.7 - 900, z = i * 7.3 - 400;
            var palm = c.Choose(x, z, TreeForm.Palm, 0.7, 12)!.Value;
            Assert.Equal("sabal", c.Species[palm.Species].Id);
            Assert.Equal(1, palm.Variant);   // the wider build for a wide palm
            Assert.NotEqual(TreeForm.Palm, c.Species[c.Choose(x, z, TreeForm.Broadleaf, 0.9, 12)!.Value.Species].Form);
        }
        // A pack without palms has nothing for one: TreeFactory draws it (as a palm).
        Assert.Null(TreeCatalog.Parse(Json)!.Choose(1, 2, TreeForm.Palm, 0.5, 12));
    }

    [Fact]
    public void No_species_is_drawn_taller_than_it_grows()
    {
        var c = TreeCatalog.Parse(Palms)!;
        int myrtles = 0;
        for (int i = 0; i < 2000; i++)
        {
            double x = i % 50 * 31.0, z = i / 50 * 29.0;
            Assert.Equal("oak", c.Species[c.Choose(x, z, TreeForm.Broadleaf, 0.9, 20)!.Value.Species].Id);
            if (c.Species[c.Choose(x, z, TreeForm.Broadleaf, 0.9, 7)!.Value.Species].Id == "myrtle") myrtles++;
        }
        Assert.True(myrtles > 1000, $"{myrtles} of 2000 small trees are myrtles");
        // Where every species of the form is too small, the tree still gets one.
        var onlySmall = TreeCatalog.Parse(Palms.Replace("\"tallest\": 25", "\"tallest\": 10"))!;
        Assert.NotNull(onlySmall.Choose(5, 5, TreeForm.Palm, 0.5, 20));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void A_newer_list_than_this_version_reads_is_no_list(int format, bool reads) =>
        Assert.Equal(reads, TreeCatalog.Parse(Json.Replace("\"format\": 1", $"\"format\": {format}")) != null);
}
