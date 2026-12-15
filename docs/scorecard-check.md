# Scorecard check (OpenGolfAPI)

Made by `CourseTool scorecard --all` on 2026-12-15. Scorecards: © OpenStreetMap contributors (ODbL 1.0) via OpenGolfAPI.
Our lengths are measured the way the game measures a hole (along its line, from the hole's own tee, which is the
back tee); the card's are its longest tee set. A length is off past 30 yd and 10%; a hole is out of order when its
length fits another hole on the card (of the same par) far better than its own.

- Courses: 419
- Matched and checked: 410 (4 given, 384 high, 22 medium)
- Matched only loosely (not fetched; give `--id` to use the guess): 9
- No course on OpenGolfAPI near: 0
- Cards with hole-by-hole data: 410; without (tees and totals only): 0
- Cards that don't look like our course at all (most pars disagree, or lengths a quarter out; left out of what follows): 31
- Cards whose pars can't be right (the same for every hole, or far from the par its own tees are rated at), so only lengths are checked: 17
- Disagree on par on at least one hole: 22 (98 holes)
- With holes probably out of order: 121
- With a different number of holes from the card: 35
- Whose card the game shows (tee yardages, rating and slope): 336; with all three of our tees fitted to the card's: 196
- Hole lengths, ours minus the card's back tees, over 6560 holes: median -3 yd, mean |difference| 17 yd; off by more than the allowance: 660 holes
- API requests this run: 0 (the rest came from the cache)

## Worst offenders

Ranked by a score: 2 a hole for a par that disagrees or a hole out of order, 1 for a length off, 6 for a course
that fits the card numbered from another hole, 3 for a different number of holes.

| Course | Card | Match | Par ours/card | Score | Specifics |
| --- | --- | --- | --- | --- | --- |
| great-river-golf-club | River Club (Milford) | high | 72/92 | 69 | 18 holes vs 23; fits the card numbered 9 holes on (nines swapped); par 1: 4 vs 3, 2: 3 vs 4, 3: 5 vs 4, 4: 4 vs 5, 6: 5 vs 3, 8: 3 vs 5, 10: 3 vs 4, 11: 4 vs 3, 12: 4 vs 5, 13: 5 vs 4, 15: 3 vs 5, 17: 5 vs 3; fits another hole: 1→3, 2→11, 3→12, 4→7, 6→15, 8→17, 10→1, 11→2, 12→3, 13→4, 15→6, 17→8; length (12 off) 15: 152 vs 518, 6: 513 vs 156, 17: 554 vs 224, 8: 223 vs 545 |
| forest-ridge-golf-club | The Club At Forest Ridge (Broken Arrow) | high | 72/72 | 66 | fits the card numbered 9 holes on (nines swapped); par 2: 4 vs 5, 3: 3 vs 4, 4: 4 vs 3, 5: 5 vs 4, 6: 4 vs 3, 7: 3 vs 4, 11: 5 vs 4, 12: 4 vs 3, 13: 3 vs 4, 14: 4 vs 5, 15: 3 vs 4, 16: 4 vs 3; fits another hole: 2→15, 3→12, 4→8, 5→9, 6→15, 7→12, 11→2, 12→13, 13→6, 14→5, 15→6, 16→13; length (12 off) 13: 175 vs 430, 15: 169 vs 412, 3: 197 vs 436, 6: 413 vs 174 |
| cabot-citrus-farms-2 | Cabot Citrus Farms The Roost Course (Brooksville) | high | 72/72 | 44 | par 5: 5 vs 4, 9: 4 vs 5, 10: 5 vs 4, 11: 4 vs 5, 13: 3 vs 4, 14: 4 vs 3, 16: 3 vs 5, 17: 4 vs 3, 18: 5 vs 4; fits another hole: 8→14, 9→5, 10→3, 11→7, 12→10, 13→8, 14→7, 16→8; length (10 off) 16: 234 vs 510, 13: 238 vs 478, 14: 404 vs 165, 10: 604 vs 371 |
| pinehurst-no-2 | Pinehurst Resort Country Club No 2 (Pinehurst) | medium | 72/72 | 40 | par 4: 3 vs 4, 5: 4 vs 5, 6: 4 vs 3, 7: 5 vs 4, 11: 3 vs 4, 16: 4 vs 5, 17: 4 vs 3, 18: 5 vs 4; fits another hole: 3→1, 4→6, 5→2, 6→4, 7→16, 16→1, 18→10; length (10 off) 17: 506 vs 185, 4: 206 vs 474, 6: 470 vs 203, 11: 229 vs 455 |
| sand-valley | Sand Valley Golf Resort (Town of Rome) | high | 72/238 | 31 | 18 holes vs 64; fits another hole: 1→11, 3→5, 8→17, 10→11, 11→12, 16→17, 17→4, 18→2; length (12 off) 17: 607 vs 236, 16: 231 vs 451, 5: 364 vs 171, 10: 405 vs 560 |
| holston-hills-country-club | Holston Hills Country Club (Knoxville) | high | 72/72 | 28 | fits another hole: 1→6, 3→6, 5→7, 9→16, 13→6; length (18 off) 15: 280 vs 426, 18: 402 vs 541, 9: 296 vs 417, 5: 504 vs 614 |
| wilmington-country-club | South At Wilmington Country Club (Wilmington) | high | 71/71 | 28 | par 2: 3 vs 4, 4: 4 vs 3, 12: 5 vs 4, 15: 3 vs 4, 16: 4 vs 5, 17: 4 vs 3; fits another hole: 2→17, 4→15, 12→3, 15→17, 17→12; length (6 off) 16: 363 vs 647, 4: 402 vs 166, 12: 632 vs 417, 2: 216 vs 428 |
| souris-valley-golf-course | Souris Valley Golf Course (Minot) | high | 65/104 | 27 | 18 holes vs 26; par 1: 3 vs 4, 2: 3 vs 5, 3: 3 vs 4, 11: 4 vs 5, 15: 4 vs 5, 16: 3 vs 4; fits another hole: 11→18, 15→18; length (8 off) 2: 108 vs 519, 1: 103 vs 394, 3: 106 vs 325, 15: 405 vs 507 |
| sand-creek-station | Sand Creek Station Golf Club (Newton) | high | 72/72 | 26 | fits another hole: 1→15, 4→16, 6→15, 8→9, 10→16, 14→9; length (14 off) 5: 303 vs 420, 9: 295 vs 411, 10: 538 vs 640, 4: 530 vs 626 |
| the-golf-club-at-devils-tower | The Golf Club At Devils Tower (Hulett) | high | 72/72 | 26 | fits another hole: 2→9, 3→9, 6→9, 15→4, 16→12, 17→9; length (14 off) 3: 300 vs 455, 10: 267 vs 405, 11: 264 vs 400, 17: 325 vs 457 |
| medinah-country-club | Medinah Country Club (Medinah) | high | 72/72 | 25 | par 8: 3 vs 4, 11: 4 vs 3, 14: 5 vs 4, 18: 4 vs 5; fits another hole: 11→3, 13→2, 14→7, 15→8, 16→4; length (7 off) 11: 431 vs 209, 8: 195 vs 373, 14: 609 vs 455, 15: 369 vs 514 |
| tpc-deere-run | Tpc Deere Run (Silvis) | high | 71/71 | 23 | fits another hole: 1→14, 3→16, 7→3, 9→14, 15→6; length (13 off) 9: 351 vs 503, 18: 325 vs 476, 17: 428 vs 569, 10: 465 vs 596 |
| the-olde-farm | The Olde Farm Golf Club (Bristol) | high | 71/71 | 22 | fits another hole: 6→4, 9→3, 12→4, 13→2, 18→1; length (12 off) 17: 470 vs 364, 2: 498 vs 406, 16: 435 vs 359, 10: 448 vs 375 |
| the-patriot-golf-club | Patriot Golf Club (Owasso) | high | 72/72 | 22 | fits another hole: 2→3, 11→9, 12→3, 16→15, 18→3; length (12 off) 8: 481 vs 381, 16: 507 vs 443, 14: 471 vs 408, 10: 580 vs 521 |
| trail-creek-golf-course | Trail Creek Course At Sun Valley Resort (Sun Valley) | high | 72/72 | 21 | fits another hole: 7→12, 10→4, 11→12, 17→4; length (13 off) 17: 159 vs 244, 7: 374 vs 457, 11: 370 vs 448, 16: 485 vs 556 |
| colonial-country-club | Colonial Country Club (Fort Worth) | high | 70/58 | 20 | par 1: 5 vs 3, 2: 4 vs 3, 3: 4 vs 3, 5: 4 vs 3, 6: 4 vs 3, 11: 5 vs 3, 12: 4 vs 3, 14: 4 vs 3, 15: 4 vs 3, 17: 4 vs 3 |
| dacotah-ridge-golf-club | Dacotah Ridge Golf Club (Morton) | high | 72/72 | 20 | fits another hole: 2→1, 9→17, 14→10, 15→1, 16→11; length (10 off) 9: 340 vs 433, 7: 100 vs 177, 2: 377 vs 446, 14: 413 vs 476 |
| rutland-country-club | Rutland Country Club (Rutland) | high | 70/70 | 20 | fits another hole: 5→3, 8→10, 18→10; length (14 off) 2: 258 vs 381, 13: 393 vs 513, 14: 238 vs 347, 9: 208 vs 300 |
| shooting-star | Shooting Star Of Jackson Hole (Teton Village) | high | 72/72 | 18 | fits another hole: 8→1, 14→8, 16→4; length (12 off) 16: 378 vs 470, 14: 441 vs 523, 9: 467 vs 545, 3: 519 vs 594 |
| blackwolf-run | Blackwolf Run (Kohler) | given | 72/72 | 17 | par 1: 5 vs 4, 3: 4 vs 3, 4: 3 vs 5, 7: 4 vs 5, 8: 5 vs 3, 10: 3 vs 4, 13: 3 vs 4, 15: 4 vs 3; length (1 off) 3: 420 vs 468 |
| the-alotian-club | Alotian Golf Club (Roland) | high | 72/72 | 17 | fits another hole: 2→10, 3→7, 9→18, 11→16; length (9 off) 9: 474 vs 395, 2: 405 vs 344, 5: 415 vs 366, 3: 381 vs 339 |
| buffalo-dunes | Buffalo Dunes Golf Course (Garden City) | high | 72/72 | 15 | par 12: 4 vs 3, 13: 3 vs 4; fits another hole: 3→12, 11→1, 12→2; length (5 off) 12: 391 vs 218, 13: 199 vs 265, 11: 376 vs 430, 8: 166 vs 125 |
| quail-hollow-club | Quail Hollow Golf Club (Charlotte) | medium | 71/98 | 15 | 18 holes vs 25; par 2: 4 vs 3, 6: 3 vs 4, 10: 5 vs 4, 13: 3 vs 4, 15: 5 vs 3, 16: 4 vs 5 |
| settler-s-bay-golf-course | Settlers Bay (Wasilla) | high | 71/71 | 14 | fits another hole: 5→16, 7→6, 12→4, 13→9; length (6 off) 7: 547 vs 630, 13: 389 vs 443, 14: 276 vs 329, 12: 291 vs 338 |
| chicago-golf-club | Chicago Golf Club (Wheaton) | high | 70/70 | 13 | fits another hole: 5→14, 9→1, 12→1, 17→1; length (5 off) 17: 467 vs 382, 2: 496 vs 440, 12: 467 vs 414, 9: 451 vs 403 |
| nemacolin-resort-shepherd-s-rock | Nemacolin Woodlands Resort Shepherds Rock Golf Course (Farmington) | high | 72/72 | 13 | fits another hole: 2→3, 10→7, 12→5; length (7 off) 2: 446 vs 352, 11: 469 vs 408, 3: 475 vs 430, 18: 449 vs 406 |
| caves-valley-golf-club | Caves Valley Golf Club (Towson) | high | 72/72 | 12 | fits another hole: 1→5, 3→17, 6→17; length (6 off) 1: 362 vs 460, 2: 590 vs 525, 18: 473 vs 423, 8: 476 vs 429 |
| columbia-country-club | Columbia Country Club (Chevy Chase) | high | 70/70 | 12 | fits another hole: 2→15, 4→13, 13→16; length (6 off) 2: 358 vs 453, 6: 409 vs 460, 3: 372 vs 421, 16: 120 vs 167 |
| sage-valley-golf-club | Sage Valley Golf Club (Graniteville) | high | 72/72 | 12 | fits another hole: 12→7, 18→17; length (8 off) 18: 447 vs 381, 17: 494 vs 432, 4: 513 vs 460, 14: 446 vs 399 |
| shoreacres | Shoreacres (Lake Bluff) | high | 71/71 | 12 | fits another hole: 8→14, 15→1, 16→10; length (6 off) 7: 487 vs 415, 15: 530 vs 463, 16: 460 vs 409, 5: 490 vs 441 |

## Every course whose pars disagree

| Course | Card | Match | Par ours/card | Score | Specifics |
| --- | --- | --- | --- | --- | --- |
| forest-ridge-golf-club | The Club At Forest Ridge (Broken Arrow) | high | 72/72 | 66 | fits the card numbered 9 holes on (nines swapped); par 2: 4 vs 5, 3: 3 vs 4, 4: 4 vs 3, 5: 5 vs 4, 6: 4 vs 3, 7: 3 vs 4, 11: 5 vs 4, 12: 4 vs 3, 13: 3 vs 4, 14: 4 vs 5, 15: 3 vs 4, 16: 4 vs 3; fits another hole: 2→15, 3→12, 4→8, 5→9, 6→15, 7→12, 11→2, 12→13, 13→6, 14→5, 15→6, 16→13; length (12 off) 13: 175 vs 430, 15: 169 vs 412, 3: 197 vs 436, 6: 413 vs 174 |
| great-river-golf-club | River Club (Milford) | high | 72/92 | 69 | 18 holes vs 23; fits the card numbered 9 holes on (nines swapped); par 1: 4 vs 3, 2: 3 vs 4, 3: 5 vs 4, 4: 4 vs 5, 6: 5 vs 3, 8: 3 vs 5, 10: 3 vs 4, 11: 4 vs 3, 12: 4 vs 5, 13: 5 vs 4, 15: 3 vs 5, 17: 5 vs 3; fits another hole: 1→3, 2→11, 3→12, 4→7, 6→15, 8→17, 10→1, 11→2, 12→3, 13→4, 15→6, 17→8; length (12 off) 15: 152 vs 518, 6: 513 vs 156, 17: 554 vs 224, 8: 223 vs 545 |
| colonial-country-club | Colonial Country Club (Fort Worth) | high | 70/58 | 20 | par 1: 5 vs 3, 2: 4 vs 3, 3: 4 vs 3, 5: 4 vs 3, 6: 4 vs 3, 11: 5 vs 3, 12: 4 vs 3, 14: 4 vs 3, 15: 4 vs 3, 17: 4 vs 3 |
| cabot-citrus-farms-2 | Cabot Citrus Farms The Roost Course (Brooksville) | high | 72/72 | 44 | par 5: 5 vs 4, 9: 4 vs 5, 10: 5 vs 4, 11: 4 vs 5, 13: 3 vs 4, 14: 4 vs 3, 16: 3 vs 5, 17: 4 vs 3, 18: 5 vs 4; fits another hole: 8→14, 9→5, 10→3, 11→7, 12→10, 13→8, 14→7, 16→8; length (10 off) 16: 234 vs 510, 13: 238 vs 478, 14: 404 vs 165, 10: 604 vs 371 |
| blackwolf-run | Blackwolf Run (Kohler) | given | 72/72 | 17 | par 1: 5 vs 4, 3: 4 vs 3, 4: 3 vs 5, 7: 4 vs 5, 8: 5 vs 3, 10: 3 vs 4, 13: 3 vs 4, 15: 4 vs 3; length (1 off) 3: 420 vs 468 |
| pinehurst-no-2 | Pinehurst Resort Country Club No 2 (Pinehurst) | medium | 72/72 | 40 | par 4: 3 vs 4, 5: 4 vs 5, 6: 4 vs 3, 7: 5 vs 4, 11: 3 vs 4, 16: 4 vs 5, 17: 4 vs 3, 18: 5 vs 4; fits another hole: 3→1, 4→6, 5→2, 6→4, 7→16, 16→1, 18→10; length (10 off) 17: 506 vs 185, 4: 206 vs 474, 6: 470 vs 203, 11: 229 vs 455 |
| quail-hollow-club | Quail Hollow Golf Club (Charlotte) | medium | 71/98 | 15 | 18 holes vs 25; par 2: 4 vs 3, 6: 3 vs 4, 10: 5 vs 4, 13: 3 vs 4, 15: 5 vs 3, 16: 4 vs 5 |
| souris-valley-golf-course | Souris Valley Golf Course (Minot) | high | 65/104 | 27 | 18 holes vs 26; par 1: 3 vs 4, 2: 3 vs 5, 3: 3 vs 4, 11: 4 vs 5, 15: 4 vs 5, 16: 3 vs 4; fits another hole: 11→18, 15→18; length (8 off) 2: 108 vs 519, 1: 103 vs 394, 3: 106 vs 325, 15: 405 vs 507 |
| wilmington-country-club | South At Wilmington Country Club (Wilmington) | high | 71/71 | 28 | par 2: 3 vs 4, 4: 4 vs 3, 12: 5 vs 4, 15: 3 vs 4, 16: 4 vs 5, 17: 4 vs 3; fits another hole: 2→17, 4→15, 12→3, 15→17, 17→12; length (6 off) 16: 363 vs 647, 4: 402 vs 166, 12: 632 vs 417, 2: 216 vs 428 |
| medinah-country-club | Medinah Country Club (Medinah) | high | 72/72 | 25 | par 8: 3 vs 4, 11: 4 vs 3, 14: 5 vs 4, 18: 4 vs 5; fits another hole: 11→3, 13→2, 14→7, 15→8, 16→4; length (7 off) 11: 431 vs 209, 8: 195 vs 373, 14: 609 vs 455, 15: 369 vs 514 |
| buffalo-dunes | Buffalo Dunes Golf Course (Garden City) | high | 72/72 | 15 | par 12: 4 vs 3, 13: 3 vs 4; fits another hole: 3→12, 11→1, 12→2; length (5 off) 12: 391 vs 218, 13: 199 vs 265, 11: 376 vs 430, 8: 166 vs 125 |
| bully-pulpit-golf-course | Bully Pulpit Golf Course (Medora) | high | 72/72 | 5 | par 5: 3 vs 5, 6: 5 vs 3; length (1 off) 3: 403 vs 453 |
| cabot-citrus-farms | Cabot Citrus Farms Karoo Course (Brooksville) | medium | 70/72 | 10 | par 4: 4 vs 5, 17: 4 vs 5; fits another hole: 17→15; length (4 off) 3: 172 vs 292, 17: 399 vs 500, 1: 425 vs 475, 15: 345 vs 388 |
| coral-canyon-golf-course | Coral Canyon Golf Course (Washington) | high | 72/72 | 7 | par 10: 5 vs 4, 16: 4 vs 5; fits another hole: 15→2; length (1 off) 15: 157 vs 114 |
| the-ridgewood-country-club | West East At Ridgewood Country Club The (Paramus) | medium | 71/71 | 11 | par 11: 3 vs 4, 12: 4 vs 3; length (7 off) 8: 567 vs 400, 10: 535 vs 369, 9: 510 vs 377, 11: 261 vs 381 |
| east-lake-golf-club | East Lake Golf Club (Atlanta) | high | 71/72 | 5 | par 1: 4 vs 5; fits another hole: 16→7; length (1 off) 16: 454 vs 404 |
| manchester-country-club | Manchester Country Club (Bedford) | high | 70/71 | 11 | par 2: 4 vs 5; fits another hole: 2→12, 3→16, 4→6; length (3 off) 2: 440 vs 501, 4: 365 vs 419, 3: 218 vs 250 |
| oak-hill-country-club-east-course | East At Oak Hill Country Club (Rochester) | high | 70/71 | 4 | par 17: 4 vs 5; fits another hole: 15→5 |
| samoset-golf-course | Samoset Resort (Rockport) | high | 70/71 | 2 | par 18: 4 vs 5 |
| the-cascades | The Omni Homestead Resort Spa Cascades Course (Hot Springs) | given | 70/71 | 3 | par 12: 4 vs 5; length (1 off) 12: 437 vs 496 |
| tumble-creek-golf-course | Tumble Creek At Suncadia (Roslyn) | high | 71/72 | 5 | par 18: 4 vs 5; fits another hole: 10→3; length (1 off) 10: 369 vs 432 |
| winged-foot-golf-club | West At Winged Foot Golf Club (Mamaroneck) | high | 71/72 | 2 | par 16: 4 vs 5 |

## Cards that don't look like our course

Probably the wrong card (another course of the club, or one mixed up on OpenGolfAPI's side) rather than a wrong
import; worth a look, and `--id` if another card is the right one.

| Course | Card | Match | Par ours/card | Score | Specifics |
| --- | --- | --- | --- | --- | --- |
| atkinson-resort-country-club | Atkinson Resort Country Club Championship Course (Atkinson) | high | 63/72 | 24 | par 1: 3 vs 4, 2: 3 vs 5, 4: 3 vs 4, 5: 3 vs 4, 6: 3 vs 5, 7: 3 vs 4, 9: 3 vs 4; length (10 off) 6: 76 vs 500, 2: 102 vs 515, 4: 56 vs 400, 7: 95 vs 410 |
| augusta-country-club | Augusta Country Club (Augusta) | high | 72/72 | 21 | fits another hole: 2→13, 4→6, 14→6; length (15 off) 16: 487 vs 305, 9: 478 vs 315, 8: 592 vs 440, 10: 413 vs 265 |
| baltimore-country-club-2 | Baltimore Country Club (Mays Chapel) | high | 72/70 | 57 | par 1: 5 vs 4, 2: 3 vs 4, 4: 5 vs 3, 6: 4 vs 5, 8: 3 vs 4, 9: 4 vs 3, 12: 5 vs 4, 14: 4 vs 5, 16: 3 vs 4, 17: 4 vs 3, 18: 5 vs 4; fits another hole: 2→13, 4→6, 5→11, 6→12, 8→13, 9→3, 11→8, 14→7, 17→3, 18→14; length (15 off) 4: 560 vs 157, 16: 142 vs 451, 2: 192 vs 496, 14: 376 vs 607 |
| bandon-dunes-golf-resort | Bandon Dunes Golf Resort (Randolph) | high | 71/72 | 52 | par 2: 4 vs 3, 5: 3 vs 4, 6: 4 vs 3, 9: 4 vs 5, 10: 3 vs 4, 11: 3 vs 4, 12: 5 vs 3, 13: 4 vs 5, 14: 3 vs 4, 15: 5 vs 3, 17: 3 vs 4; fits another hole: 2→16, 5→12, 7→5, 9→17, 10→12, 12→3, 15→3, 17→12; length (14 off) 15: 545 vs 163, 12: 524 vs 199, 11: 149 vs 384, 5: 198 vs 428 |
| bandon-dunes-golf-resort-3 | Bandon Dunes Golf Resort (Randolph) | high | 71/72 | 48 | par 3: 4 vs 5, 5: 3 vs 4, 6: 5 vs 3, 8: 3 vs 4, 9: 4 vs 5, 13: 4 vs 5, 15: 5 vs 3, 17: 5 vs 4, 18: 4 vs 5; fits another hole: 3→11, 5→6, 6→9, 8→12, 9→4, 13→4, 15→3, 17→3; length (14 off) 6: 556 vs 161, 15: 548 vs 163, 5: 160 vs 428, 8: 201 vs 359 |
| bayonne-golf-club | Bayonne Golf Club (Bayonne) | high | 71/87 | 33 | 18 holes vs 22; fits another hole: 7→15, 10→15, 12→6, 16→6, 17→15, 18→15; length (18 off) 7: 320 vs 504, 17: 329 vs 491, 1: 232 vs 392, 4: 412 vs 560 |
| country-club-of-birmingham | Country Club of Birmingham (Mountain Brook) | high | 71/70 | 39 | par 3: 4 vs 3, 4: 5 vs 4, 5: 3 vs 4, 6: 4 vs 5, 7: 4 vs 3, 8: 3 vs 4, 10: 5 vs 4, 11: 3 vs 5, 15: 5 vs 3; fits another hole: 3→5, 10→11, 12→10; length (15 off) 15: 579 vs 162, 11: 176 vs 502, 7: 485 vs 164, 3: 430 vs 160 |
| country-club-of-sioux-falls | Country Club of Sioux Falls (Sioux Falls) | high | 72/135 | 35 | 18 holes vs 36; par 1: 4 vs 3, 2: 4 vs 3, 3: 4 vs 3, 4: 5 vs 3, 5: 4 vs 3, 7: 4 vs 3, 8: 4 vs 3, 9: 4 vs 3, 11: 5 vs 4, 12: 3 vs 4, 15: 5 vs 4, 17: 3 vs 4; length (8 off) 4: 528 vs 123, 1: 424 vs 98, 8: 390 vs 112, 3: 419 vs 156 |
| dismal-river-club | Dismal River Club (Mullen) | high | 71/72 | 46 | par 1: 5 vs 4, 4: 4 vs 5, 8: 5 vs 4, 9: 4 vs 5, 10: 5 vs 3, 11: 3 vs 4, 12: 4 vs 5, 15: 4 vs 3, 16: 3 vs 4, 18: 4 vs 5; fits another hole: 2→16, 9→6, 12→1, 13→2, 14→11, 15→8; length (14 off) 10: 540 vs 190, 9: 344 vs 618, 11: 169 vs 443, 16: 168 vs 430 |
| forest-dunes-golf-resort | Forest Dunes Golf Resort (South Branch Township) | high | 70/72 | 68 | par 2: 3 vs 4, 3: 4 vs 3, 5: 3 vs 5, 6: 5 vs 4, 7: 4 vs 5, 8: 3 vs 4, 9: 4 vs 3, 10: 5 vs 4, 11: 4 vs 3, 13: 3 vs 4, 15: 3 vs 5, 16: 4 vs 3, 17: 5 vs 4, 18: 4 vs 5; fits another hole: 1→14, 2→11, 3→1, 5→11, 6→18, 10→5, 11→12, 13→16, 15→16, 16→2, 17→7, 18→13; length (16 off) 5: 187 vs 605, 15: 224 vs 563, 8: 142 vs 443, 9: 495 vs 203 |
| forest-dunes-the-loop-course | Forest Dunes Golf Resort (South Branch Township) | high | 70/72 | 68 | par 2: 3 vs 4, 3: 4 vs 3, 5: 3 vs 5, 6: 5 vs 4, 7: 4 vs 5, 8: 3 vs 4, 9: 4 vs 3, 10: 5 vs 4, 11: 4 vs 3, 13: 3 vs 4, 15: 3 vs 5, 16: 4 vs 3, 17: 5 vs 4, 18: 4 vs 5; fits another hole: 1→14, 2→11, 3→1, 5→11, 6→18, 10→5, 11→12, 13→16, 15→16, 16→2, 17→7, 18→13; length (16 off) 5: 187 vs 605, 15: 224 vs 563, 8: 142 vs 443, 9: 495 vs 203 |
| golf-courses-of-lawsonia-2 | Golf Courses of Lawsonia (Town of Brooklyn) | high | 72/72 | 57 | par 1: 5 vs 4, 3: 3 vs 4, 4: 4 vs 3, 5: 4 vs 5, 6: 3 vs 4, 7: 5 vs 3, 9: 4 vs 5, 10: 4 vs 3, 12: 4 vs 3, 13: 3 vs 5, 14: 4 vs 3, 16: 3 vs 4; fits another hole: 2→8, 3→7, 4→17, 6→7, 7→5, 9→15, 12→8, 13→12, 14→2; length (15 off) 13: 189 vs 585, 7: 499 vs 159, 6: 156 vs 446, 16: 169 vs 456 |
| hurstbourne-country-club | Hurstbourne Country Club (Hurstbourne) | high | 72/110 | 29 | 18 holes vs 29; par 1: 5 vs 4, 2: 4 vs 3, 6: 4 vs 3, 7: 4 vs 3, 9: 5 vs 3, 10: 5 vs 4, 15: 3 vs 4, 16: 5 vs 4, 18: 3 vs 4; length (8 off) 9: 479 vs 115, 2: 485 vs 130, 7: 453 vs 123, 1: 520 vs 235 |
| mammoth-dunes | Sand Valley Golf Resort (Town of Rome) | high | 73/238 | 38 | 18 holes vs 64; fits another hole: 1→15, 3→18, 5→16, 8→3, 9→6, 10→1, 11→18, 14→1, 15→10, 17→16; length (15 off) 4: 200 vs 590, 3: 529 vs 212, 5: 461 vs 171, 13: 161 vs 421 |
| mammoth-dunes-3 | Sand Valley Golf Resort (Town of Rome) | high | 68/238 | 40 | 18 holes vs 64; fits another hole: 3→12, 4→16, 6→9, 8→17, 9→1, 10→13, 11→18, 13→5, 14→1, 17→11, 18→1; length (15 off) 7: 157 vs 561, 13: 167 vs 421, 3: 465 vs 212, 15: 198 vs 424 |
| medinah-country-club-2 | Medinah Country Club (Medinah) | high | 71/72 | 60 | par 1: 5 vs 4, 2: 4 vs 3, 5: 3 vs 5, 7: 3 vs 5, 9: 5 vs 4, 10: 4 vs 5, 11: 4 vs 3, 13: 4 vs 3, 15: 3 vs 4, 17: 5 vs 3, 18: 3 vs 5; fits another hole: 1→5, 2→16, 7→11, 8→14, 9→7, 10→8, 11→16, 12→1, 14→8, 17→7, 18→11; length (16 off) 7: 206 vs 582, 15: 145 vs 514, 17: 560 vs 217, 5: 165 vs 505 |
| medinah-country-club-3 | Medinah Country Club (Medinah) | high | 71/72 | 54 | par 2: 4 vs 3, 4: 5 vs 4, 5: 4 vs 5, 6: 3 vs 4, 7: 4 vs 5, 8: 3 vs 4, 10: 4 vs 5, 11: 4 vs 3, 12: 3 vs 4, 13: 4 vs 3, 15: 3 vs 4, 16: 5 vs 4, 17: 4 vs 3; fits another hole: 7→16, 10→16, 11→16, 15→13, 16→7, 17→1; length (16 off) 12: 137 vs 510, 15: 147 vs 514, 6: 184 vs 476, 10: 399 vs 646 |
| newport-country-club | Newport Country Club (Newport) | high | 71/88 | 27 | 18 holes vs 23; par 2: 4 vs 3, 4: 3 vs 4, 6: 4 vs 3, 7: 5 vs 4, 9: 4 vs 3, 10: 5 vs 4, 12: 5 vs 4, 13: 3 vs 4, 14: 3 vs 4; length (6 off) 7: 587 vs 205, 6: 421 vs 95, 9: 465 vs 180, 2: 412 vs 150 |
| ohoopee-match-club | Ohoopee Match Club (Cobbtown) | high | 72/69 | 47 | par 2: 5 vs 4, 4: 4 vs 3, 5: 3 vs 4, 8: 3 vs 4, 9: 4 vs 3, 10: 4 vs 3, 11: 5 vs 4, 13: 3 vs 4, 14: 4 vs 3; fits another hole: 4→8, 5→10, 9→8, 14→11, 16→4, 17→2; length (17 off) 10: 454 vs 175, 11: 548 vs 298, 4: 342 vs 141, 2: 554 vs 375 |
| old-warson-country-club | Old Warson Country Club (Ladue) | high | 71/71 | 60 | par 1: 4 vs 5, 3: 3 vs 4, 4: 4 vs 3, 5: 4 vs 5, 6: 5 vs 3, 7: 3 vs 4, 12: 5 vs 3, 13: 3 vs 4, 16: 5 vs 3, 17: 3 vs 5; fits another hole: 1→8, 4→8, 5→11, 6→17, 8→3, 9→8, 10→11, 13→12, 15→3, 16→5, 17→6, 18→3; length (16 off) 16: 555 vs 130, 12: 594 vs 177, 17: 223 vs 538, 6: 528 vs 222 |
| olympia-fields-country-club-2 | Olympia Fields Country Club (Olympia Fields) | high | 72/70 | 58 | par 1: 4 vs 5, 5: 3 vs 4, 6: 5 vs 3, 7: 3 vs 4, 8: 4 vs 3, 9: 5 vs 4, 10: 5 vs 4, 12: 3 vs 4, 13: 4 vs 3, 14: 3 vs 4, 15: 4 vs 5, 16: 4 vs 3, 18: 5 vs 4; fits another hole: 1→5, 4→9, 5→6, 8→12, 9→15, 12→16, 13→11, 14→13, 15→10; length (14 off) 6: 544 vs 187, 14: 160 vs 450, 5: 183 vs 417, 13: 396 vs 168 |
| pete-dye-course | Pete Dye Course (West Baden Springs) | high | 72/72 | 37 | par 2: 4 vs 5, 3: 5 vs 4, 4: 3 vs 4, 6: 4 vs 3, 9: 4 vs 5, 14: 5 vs 4, 15: 4 vs 5, 18: 5 vs 4; fits another hole: 2→10, 13→16, 14→7, 15→14; length (13 off) 6: 505 vs 191, 3: 636 vs 358, 18: 648 vs 380, 14: 573 vs 377 |
| pinehurst-no-4 | Pinehurst Resort Country Club No 4 (Pinehurst) | high | 72/72 | 57 | par 2: 4 vs 5, 4: 4 vs 3, 5: 3 vs 4, 6: 4 vs 3, 7: 5 vs 4, 9: 4 vs 5, 10: 3 vs 4, 11: 5 vs 3, 12: 3 vs 4, 13: 4 vs 5, 15: 5 vs 4, 17: 4 vs 5, 18: 5 vs 4; fits another hole: 5→4, 7→2, 8→16, 9→15, 10→6, 13→7, 14→4, 15→13, 16→7; length (13 off) 5: 157 vs 489, 12: 203 vs 453, 11: 422 vs 174, 10: 218 vs 432 |
| shangri-la-golf-club | Shangri La Country Club Champions Course (Monkey Island) | medium | 72/108 | 46 | 18 holes vs 27; par 1: 4 vs 5, 2: 4 vs 3, 4: 5 vs 4, 5: 3 vs 4, 6: 4 vs 3, 7: 4 vs 5, 8: 3 vs 4, 9: 5 vs 4, 10: 5 vs 4, 11: 3 vs 4, 13: 3 vs 4, 16: 5 vs 4, 17: 3 vs 4, 18: 5 vs 4; fits another hole: 1→8, 3→5, 6→4, 8→2; length (7 off) 6: 494 vs 150, 8: 193 vs 429, 5: 210 vs 395, 2: 344 vs 191 |
| silvies-ranch | Silvies Ranch (Silvies) | high | 71/72 | 51 | par 2: 4 vs 3, 3: 4 vs 5, 4: 3 vs 4, 10: 3 vs 4, 12: 3 vs 4, 13: 5 vs 3, 15: 4 vs 3, 18: 4 vs 5; fits another hole: 2→1, 3→10, 11→10, 12→7, 13→5, 14→3, 15→17, 16→17, 17→16, 18→4; length (15 off) 13: 543 vs 140, 2: 415 vs 150, 12: 196 vs 445, 4: 128 vs 370 |
| the-ledges | The Ledges (Huntsville) | high | 71/71 | 19 | fits another hole: 15→8; length (17 off) 7: 440 vs 285, 4: 596 vs 448, 16: 401 vs 278, 18: 457 vs 339 |
| the-prairie-club-2 | The Prairie Club (Valentine) | high | 73/47 | 44 | 18 holes vs 23; par 1: 4 vs 3, 2: 5 vs 3, 4: 4 vs 3, 5: 4 vs 3, 7: 5 vs 3, 8: 4 vs 3, 9: 4 vs 3, 10: 3 vs 0, 11: 5 vs 0, 12: 4 vs 0, 13: 4 vs 0, 14: 4 vs 0, 15: 5 vs 0, 16: 4 vs 0, 17: 3 vs 0, 18: 5 vs 0; length (9 off) 7: 609 vs 102, 2: 563 vs 114, 8: 476 vs 81, 1: 437 vs 57 |
| the-quarry | The Quarry (Aurora) | high | 72/80 | 54 | 18 holes vs 20; par 2: 5 vs 3, 4: 3 vs 4, 5: 5 vs 3, 7: 3 vs 5, 9: 4 vs 5, 10: 4 vs 5, 13: 4 vs 5, 14: 5 vs 3; fits another hole: 2→16, 5→13, 6→15, 7→5, 8→6, 9→12, 10→15, 12→6, 13→8, 14→13, 15→1; length (13 off) 7: 193 vs 613, 2: 570 vs 178, 5: 523 vs 199, 14: 517 vs 214 |
| tournament-club-of-iowa | Tournament Club of Iowa (Polk City) | high | 71/71 | 57 | par 3: 4 vs 3, 5: 4 vs 3, 6: 3 vs 4, 7: 3 vs 5, 8: 5 vs 4, 9: 4 vs 3, 12: 3 vs 4, 14: 3 vs 4, 15: 5 vs 3, 16: 4 vs 3, 17: 3 vs 5; fits another hole: 3→11, 7→9, 8→7, 9→11, 10→6, 11→14, 16→11, 17→9, 18→11; length (17 off) 17: 156 vs 637, 7: 155 vs 556, 6: 172 vs 480, 12: 141 vs 442 |
| whistling-straits | Whistling Straits (Sheboygan) | high | 72/72 | 48 | par 2: 5 vs 4, 6: 4 vs 3, 7: 3 vs 4, 8: 4 vs 5, 11: 5 vs 3, 12: 3 vs 4, 13: 4 vs 3, 14: 4 vs 5, 16: 5 vs 4, 17: 3 vs 4, 18: 4 vs 5; fits another hole: 2→5, 3→13, 6→10, 13→10, 14→10, 16→8, 18→4; length (12 off) 11: 632 vs 208, 12: 134 vs 413, 6: 399 vs 160, 2: 590 vs 372 |
| wynn-golf-course | Wynn Golf Club (Las Vegas) | high | 70/70 | 23 | fits another hole: 9→4, 12→2, 16→17, 17→1; length (15 off) 11: 590 vs 201, 7: 162 vs 535, 10: 228 vs 595, 12: 206 vs 529 |

## Not matched surely

The guesses aren't named here (a course published under another name is among them); `scorecard <folder>` prints each.

- fargo-country-club: nearest likely 3.6 km away, names unlike
- georgia-pines: nearest likely 0.6 km away, names unlike
- oakland-hills-country-club: nearest likely 18.3 km away, names partly alike
- oxbow-country-club: nearest likely 15.9 km away, names unlike
- prairie-view-golf-club: nearest likely 10.0 km away, names partly alike
- spring-hill-golf-club: nearest likely 2.1 km away, names unlike
- sycamore-hills-golf-club: nearest likely 1.4 km away, names partly alike
- the-golf-club-of-tennessee: nearest likely 12.9 km away, names unlike
- tx0: nearest likely 21.5 km away, names unlike
