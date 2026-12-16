# Tree models

The game's nearby trees are modeled here, with Blender, and read by `ModelTrees.cs`. Nothing is drawn by hand: a
species is a JSON file of numbers, and `build.ps1` turns every species of a pack into the files the game loads.

A **pack** is the trees of one part of the world: `TreePacks.cs` (Core) says which region is drawn with which pack,
and a course is drawn with the first pack, `trees-southeast`, until its region's own has been made. Each pack's
species are in a folder of their own here and its models in a folder of their own in the game, so packs sit side by
side.

```powershell
./tools/trees/build.ps1 -Blender "C:\path\to\blender.exe"            # everything in trees-southeast (about 3 minutes)
./tools/trees/build.ps1 -Species white-oak -Preview out -NoImpostors  # one species, with pictures to judge it by
./tools/trees/build.ps1 -Pack trees-boreal                            # another pack: the species in species/trees-boreal
```

Needs Blender 4.2 or newer (made with 4.5 LTS; `-Blender`, the `BLENDER` variable or the PATH), Python's numpy (it
comes with Blender) and, to finish, Godot on the PATH to bring the files into the project.

The output goes to `src/GrimesGolf.Godot/scenery/trees/<pack>` (about 200 MB of sources, 150 MB as the game ships
them). It is kept in git with **Git LFS** (see `.gitattributes`; `git lfs pull` fetches it, and the build's working folder `.tmp` is left out). Without it, on the Low preset and on the iPad the game draws the trees
`TreeFactory.cs` builds in code, as it always did.

Trees built before packs had folders are in `scenery/trees` itself. The game still draws them from there, but
`publish-scenery.ps1` builds the pack from `scenery/trees/trees-southeast`: build them again, or move them into that
folder and have Godot bring them in again (`godot --path src/GrimesGolf.Godot --headless --import`).

## What gets made

For each species (`species/<pack>/*.json`), in the pack's folder:

| File | What it is |
| --- | --- |
| `<species>_leaf_c.png`, `_leaf_n.png` | The leaf atlas: three sprays (a twig with its leaves or needles, modeled leaf by leaf and rendered from above) and one bough for the light model. Color with a cut-out; normals and how thick the spray is. |
| `<variant>.glb` | One tree of that species at one build (`aspect` = width over height). Two meshes: `lod0`, every limb and spray (6,000 to 14,000 triangles), and `lod1`, the big limbs and bough cards (about 1,200 to 1,700). Each has a `bark` and a `leaves` surface. Vertex color: red is baked shade (darker inside and low in the crown), green how freely the spot flutters in wind, blue its own timing. |
| `<variant>_imp_c.png`, `_imp_n.png` | The far-off pictures: the tree from 64 directions over the upper hemisphere (an 8 x 8 hemi-octahedral atlas, baked in one render), in color and as normals, for the card the game draws beyond the light model's range. |
| `bark/<kind>.jpg` | Bark photos (CC0, ambientCG; `bark.json` says which), downloaded by `build.ps1`. |
| `trees.json` | The list of all of it, read by `TreeCatalog` in Core. |
| `*.import` | How Godot brings each file in (compressed textures with smaller copies for distance; models without Godot's own simplified copies). |

## The one rule: what you see is what the ball plays

A ball flying past a tree meets the shape in `TreeShape.cs` (Core): a cone for a conifer, an egg for a broadleaf,
a small ball of fronds on a bare trunk for a palm, a solid stem with arms standing round it for a column (a saguaro,
a Joshua tree), sized by the tree's surveyed height and crown. `envelope.json` is
this folder's copy of that shape (a test, `TreeCatalogTests.TheModelMakersShapeIsTheOneBallsMeet`, fails if the two
differ). Every tree is grown to fill it (`treegen.py`: a broadleaf crown by space colonization towards points
scattered through the egg, a conifer as whorls of branches as long as the cone is wide, a palm as a trunk to the
middle of its crown and fronds arching out of it), and `build.py` refuses to write a model whose foliage pokes out of it by more
than a leaf's tip or leaves much of it empty. So a new species can look like anything, but it can't change where a
ball is stopped. Models are one unit tall and one "width" across, like the built-in meshes; the game scales them to
each surveyed tree and picks the variant built most like it, so none is stretched far.

## Files here

- `species/<pack>/*.json`: a species of a pack. `grow` shapes the skeleton, `bark` the trunk and limbs, `foliage` the cards on the
  twigs, `leaf` the leaves in the atlas; `variants` lists the builds and their random seeds; `share` is how common it
  is among its kind and `stands` whether it grows in stands of its own. `maxHeight` (wu; `tallest` is read the same) is as tall as it grows: the
  game never draws it for a taller surveyed tree. `wet` marks the species of wet ground (beside mapped water or in a
  wetland), which most trees of its kind there become. `ranges` is where it grows, for a species that isn't found all
  over the pack's part of the world: boxes of `[south, west, north, east]` (degrees). A course outside them all gets
  the pack's other species of that kind (if it has none, the range is ignored). Saguaro's and Joshua tree's are also
  `TreeShape.Saguaros` and `JoshuaTrees`, as a desert course outside both has no columns at all; a test checks they agree.
- `bark.json`: the bark of each `texture` name: an ambientCG photo, or `made:<kind>` for one `barkgen.py` draws
  (paper birch's white and a saguaro's skin, which no CC0 photo covers). Add new names at the end.
  - `kind` is the shape it plays as: `conifer`, `broadleaf`, `palm` or `column`. Which surveyed trees are palms and columns is decided in
    `TreeShape.FormOf` from the region and the tree's size, never by the pack. A pack with a palm or a column writes `trees.json` as
    format 2, which versions of the game from before palms don't read.
  - A palm's `grow` has the trunk (`heart`, where the fronds spring from; `curve`, `lean`, `flare`, `top`, `bulge`,
    leaf-scar `rings` and `ring_depth`, old leaf bases as `boots`) and the crown (`rise_top`, `rise_low`, `droop_top`,
    `droop_low`, `length`, `dead`); its `foliage` the fronds (`width`, `fold`, `twist`, card counts); its `leaf` the
    frond picture, `spray_kind` `fan` (sabal, Washingtonia) or `frond` (coconut, royal, date). `dead_cells` and
    `dead_color` give it brown fronds.
  - A column's `grow.style` is `saguaro` (`ribs`, `rib_depth`, `arms` as fewest and most, `arm_low`, `arm_high`,
    `arm_radius`) or `joshua` (`fork`, `branch`, `levels`, `angle`, `shorten`, `lift`, `three`); its `foliage` stands on
    the stem's and branches' ends (`per_tip` cards, `down` the share hanging), `leaf.spray_kind` `spines` or `spikes`.
    A saguaro's bark runs one tile of its picture per rib (`areoles`).
  - A broadleaf with `grow.style` `wands` is a clump of canes (ocotillo: `wands`, `spread`, `length`), and
    `foliage.from` keeps the leaves off below that share of its height.
  - A broadleaf can be wind-shaped (`flat`, `pads`, `wind`, `lean`, `sweep` in `grow`; see the Monterey cypress) and
    hung with moss (`moss`, and a `moss` spray in `leaf.extras`; see the live oak).
  - Cells of the atlas that keep their own colors (moss, dead fronds) are marked in the alpha of `_leaf_n.png`; the
    rest of the leaves only vary the species' green.
- `treegen.py`: skeleton, bark tubes, leaf cards, the check against the shape (plain numpy; runs outside Blender too).
- `leaves.py`: models and renders the leaf atlas.
- `impostor.py`: bakes the far-off pictures.
- `build.py`: the Blender entry point; `build.ps1` runs it, fetches the bark and has Godot import the lot.

## Adding a species

Copy a species file, change its `id`, `name`, seeds and numbers, and build it with `-Preview` until the pictures look
right. Then build everything and look at it in the game (see "Graphics" in `docs/development.md` for the views).

## Adding a pack

Put its species in `species/<pack>/` under one of the names in `TreePacks.cs`, build it with `-Pack <pack>`, and look
at it on a course of its region (the game draws a pack as soon as its folder is there). To publish it, add it to
`tools/scenery/packs.json` with `"folders": ["scenery/trees/<pack>"]` (see "Publishing scenery packs" in
`docs/development.md`). Nothing else changes: courses of that region ask for the pack already.
