# Asset credits

All assets here are CC0 (public domain): no attribution is required, but it's recorded for reference.

| File | Source | License |
|---|---|---|
| `sky/kloofendal_48d_partly_cloudy_puresky_4k.hdr` | [Poly Haven: Kloofendal 48d Partly Cloudy (Pure Sky)](https://polyhaven.com/a/kloofendal_48d_partly_cloudy_puresky), by Greg Zaal | CC0 |
| `ground/grass_color.jpg`, `ground/grass_normal.jpg` | [ambientCG: Grass 005](https://ambientcg.com/view?id=Grass005) (2K, Color and NormalGL) | CC0 |
| `ground/sand_color.jpg`, `ground/sand_normal.jpg` | [Poly Haven: Aerial Sand](https://polyhaven.com/a/aerial_sand) (2K, diffuse and normal GL) | CC0 |

Each course's `horizon.dem` and `horizon.cover` (the land around it) come from the USGS 3D Elevation Program and the
USGS Annual National Land Cover Database, both public domain, fetched by `tools/fetch-horizon.ps1`.

Trees are generated in code (`TreeFactory.cs`), not from model files. Sounds are too (`SoundSynth.cs`), not from recordings.
