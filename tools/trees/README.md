# Tree models

The game's nearby trees are modeled here, with Blender, and read by `ModelTrees.cs`. Nothing is drawn by hand: a
species is a JSON file of numbers, and `build.ps1` turns every species into the files the game loads.

```powershell
./tools/trees/build.ps1 -Blender "C:\path\to\blender.exe"            # everything (about 3 minutes)
./tools/trees/build.ps1 -Species white-oak -Preview out -NoImpostors  # one species, with pictures to judge it by
```

Needs Blender 4.2 or newer (made with 4.5 LTS; `-Blender`, the `BLENDER` variable or the PATH), Python's numpy (it
comes with Blender) and, to finish, Godot on the PATH to bring the files into the project.

The output goes to `src/GrimesGolf.Godot/scenery/trees` (about 200 MB of sources, 150 MB as the game ships them). It
is **not kept in git**: without it, on the Low preset and on the iPad the game draws the trees `TreeFactory.cs` builds
in code, as it always did.

## What gets made

For each species (`species/*.json`):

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
sized by the tree's surveyed height and crown. `envelope.json` is this folder's copy of that shape (a test,
`TreeCatalogTests.TheModelMakersShapeIsTheOneBallsMeet`, fails if the two differ). Every tree is grown to fill it
(`treegen.py`: a broadleaf crown by space colonization towards points scattered through the egg, a conifer as whorls of
branches as long as the cone is wide), and `build.py` refuses to write a model whose foliage pokes out of it by more
than a leaf's tip or leaves much of it empty. So a new species can look like anything, but it can't change where a
ball is stopped. Models are one unit tall and one "width" across, like the built-in meshes; the game scales them to
each surveyed tree and picks the variant built most like it, so none is stretched far.

## Files here

- `species/*.json`: a species. `grow` shapes the skeleton, `bark` the trunk and limbs, `foliage` the cards on the
  twigs, `leaf` the leaves in the atlas; `variants` lists the builds and their random seeds; `share` is how common it
  is among its kind and `stands` whether it grows in stands of its own.
- `treegen.py`: skeleton, bark tubes, leaf cards, the check against the shape (plain numpy; runs outside Blender too).
- `leaves.py`: models and renders the leaf atlas.
- `impostor.py`: bakes the far-off pictures.
- `build.py`: the Blender entry point; `build.ps1` runs it, fetches the bark and has Godot import the lot.

## Adding a species

Copy a species file, change its `id`, `name`, seeds and numbers, and build it with `-Preview` until the pictures look
right. Then build everything and look at it in the game (see "Graphics" in `docs/development.md` for the views).
