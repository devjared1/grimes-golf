# Landmarks

`<course id>.json` here holds a course's own scenery: the things a famous hole is known for that the map doesn't
tell (see `CourseLandmarks.cs` and `docs/regional-scenery-plan.md`, Part 2). A development run reads these files
directly; `make-course.ps1` copies the file into the course's `course.json` when the course is made, and
`refresh-courses.ps1` does only that step for courses already made on this PC (raising the version of each one
it changes, so publishing offers players the update).

Everything is placed by latitude and longitude, from the course's own map (`map.osm`: greens, tees and hole lines)
and its tree survey (`trees.csv.gz`), from OpenStreetMap where a landmark is mapped there, and from public
descriptions of where it stands. Nothing is guessed: a landmark that couldn't be placed to within about 10 m is
left out. Props carry no real names, logos, sponsor text or signs. `LandmarkFilesTests` checks that every file
reads, names only props and species the game has, and puts nothing on a tee, fairway, green, bunker or water of
its course (where the course is on the PC).

Landmarks that change which trees stand (named trees, stands, clear rings) change how the course plays and its
fingerprint; they're kept to what the landmark needs.

| Course | Landmarks | Placed from |
|---|---|---|
| `georgia-pines` | Stone bridges and azaleas at the 12th, dogwoods behind it; three grandstands, a rope line, a TV tower and a leaderboard round the 18th green | Earlier work (L1, L2). The 1000-seat stand, the rope line and the leaderboard were nudged off the mown ground (the 18th's fairway) |
| `harbour-town-golf-links` | The red-and-white striped lighthouse, 27.4 m, at the harbour mouth behind the 18th green (the survey had taken it for a 28 m tree, so a clear ring takes that out); the Liberty Oak in the harbour square, as a live oak | OSM way 427711566 (Harbour Town Lighthouse) and node 4806793519 (Liberty Oak Tree), each on the survey's tree there |
| `chambers-bay-golf-course` | The Lone Fir, the course's one tree, behind the 15th green and right of the 16th's back tee, as a 21 m Douglas fir | OSM node 3605861053 ("Lone Fir"), 3 m from the survey's 21 m tree, which it stands on; USGA and Golf Digest describe where it is |
| `cypress-point-golf-course` | The Monterey cypresses of the headlands: the surveyed trees round the 15th green, along the 16th and in the 17th's grove become cypresses where they stand | The survey's trees, in two rings drawn round the coastal holes from the course map (the inland forest is left as it was) |
| `tpc-scottsdale-stadium-course` | The 16th's stadium: four 1000-seat and two 400-seat grandstands round the par 3, on both sides and behind the green, with crowds; trees under them cleared | The course map's 16th (tee and green), stands set back from the tee boxes, fairway and green |
| `tpc-sawgrass` | At the island-green 17th, an 800-seat grandstand behind the tee (with a crowd) and two hospitality tents between its tee and the 16th green; trees under them cleared | The course map's 17th; the stand behind the tee and the chalets between the 17th tee and 16th green are as Golf.com and the PGA Tour describe them |
| `national-golf-links-of-america` | The windmill between the 2nd and 16th greens | OSM way 473202062, the eight-sided building there (11 m across); Wikipedia and the USGA say where it is |
| `ocean-course-at-hokuala` | Ninini Point Lighthouse, white, 26.2 m, on the point south-east of the 13th and 14th | OSM way 288995436 |
| `warwick-country-club` | Warwick Lighthouse, white, 15.5 m, at the tip of Warwick Neck beside the course | OSM way 604043228 |
| `golden-horseshoe-golf-club-gold-course` | Robertson's Windmill at Colonial Williamsburg, north of the 9th green | OSM node 7497601296 |
| `st-andrews-old-course` | The Swilcan Bridge over the burn on the 18th, as a stone arch bridge | OSM way 133791340 ("Swilken Bridge"), the middle of it |

## Heights of the lighthouses

A lighthouse takes a `"height"` in meters, ground to the top of its roof (18 without one). A ball can hit the tower,
so the height is in the course's fingerprint.

| Lighthouse | Height | Source |
|---|---|---|
| Harbour Town | 27.4 m (90 ft) | Hilton Head visitor pages, and Wikipedia until lately; Wikipedia now says 93 ft (28 m) |
| Ninini Point (Nawiliwili Harbor) | 26.2 m (86 ft) | us-lighthouses.com and the Garden Island newspaper |
| Warwick | 15.5 m (51 ft) | Wikipedia, "Warwick Light" |

## Left out

- **Statues and signs** (Pinehurst's putter boy and the like): no props for them, and signs are kept out on purpose.
- **Merion's wicker baskets, Oakmont's church pews**: no prop for a flagstick basket; the pews are bunkers.
- **Georgia Pines' big oak by the clubhouse** (OSM's "The Tree"): naming it would change Georgia Pines' trees and
  its fingerprint, which is waiting on a decision (as the loblollies behind the 12th are).
- **Rockland Breakwater Lighthouse** (Samoset): 1.3 km offshore at the end of the breakwater, beyond the course's
  ground.
- **Honey Creek's windmill**: a 3 m decoration; the library's windmill is a full-size smock mill.
- **Victoria National's covered bridge and the Hilton Head range light** (beside Long Cove): real and mapped, but
  in the woods or on a neighbouring course, not something the course is known for.
- **Kiawah's dunes and palmettos, Pinehurst No. 2's wiregrass**: Kiawah's dunes aren't in its map, and No. 2's sandy
  waste is mapped as bunkers, where nothing is planted; the region's own native ground and palms (R2, R4) do what
  they can there.
- **Maidstone's Gardiner Windmill** (OSM node 6493345373): real and mapped, but in the village, some 550 m from the
  nearest hole.
- **The Greenbrier's grandstand** (OSM way 1443899815): the resort's tennis stadium, a horseshoe, not a golf stand.
- **Nemacolin's Big Oak** (OSM node 6219865377): on the resort, far from Shepherd's Rock's holes.
- **More tournament grandstands** (Sawgrass's 16th and 18th, Quail Hollow, Muirfield Village): kept to the two holes
  known for theirs, besides Georgia Pines.
