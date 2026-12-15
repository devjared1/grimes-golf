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
- Cards that don't look like our course at all (most pars disagree, or lengths a quarter out; left out of what follows): 30
- Cards whose pars can't be right (the same for every hole, or far from the par its own tees are rated at), so only lengths are checked: 17
- Disagree on par on at least one hole: 21 (90 holes)
- With holes probably out of order: 122
- With a different number of holes from the card: 35
- Whose card the game shows (tee yardages, rating and slope): 338; with all three of our tees fitted to the card's: 198
- Hole lengths, ours minus the card's back tees, over 6578 holes: median -3 yd, mean |difference| 16 yd; off by more than the allowance: 657 holes
- API requests this run: 0 (the rest came from the cache)

## Worst offenders

Ranked by a score: 2 a hole for a par that disagrees or a hole out of order, 1 for a length off, 6 for a course
that fits the card numbered from another hole, 3 for a different number of holes.

| Course | Card | Match | Par ours/card | Score | Specifics |
| --- | --- | --- | --- | --- | --- |
| great-river-golf-club | River Club (Milford) | high | 72/92 | 69 | 18 holes vs 23; fits the card numbered 9 holes on (nines swapped); par 1: 4 vs 3, 2: 3 vs 4, 3: 5 vs 4, 4: 4 vs 5, 6: 5 vs 3, 8: 3 vs 5, 10: 3 vs 4, 11: 4 vs 3, 12: 4 vs 5, 13: 5 vs 4, 15: 3 vs 5, 17: 5 vs 3; fits another hole: 1→3, 2→11, 3→12, 4→7, 6→15, 8→17, 10→1, 11→2, 12→3, 13→4, 15→6, 17→8; length (12 off) 15: 152 vs 518, 6: 513 vs 156, 17: 554 vs 224, 8: 223 vs 545 |
| forest-ridge-golf-club | The Club At Forest Ridge (Broken Arrow) | high | 72/72 | 66 | fits the card numbered 9 holes on (nines swapped); par 2: 4 vs 5, 3: 3 vs 4, 4: 4 vs 3, 5: 5 vs 4, 6: 4 vs 3, 7: 3 vs 4, 11: 5 vs 4, 12: 4 vs 3, 13: 3 vs 4, 14: 4 vs 5, 15: 3 vs 4, 16: 4 vs 3; fits another hole: 2→15, 3→12, 4→8, 5→9, 6→15, 7→12, 11→2, 12→13, 13→6, 14→5, 15→6, 16→13; length (12 off) 13: 175 vs 430, 15: 169 vs 412, 3: 197 vs 436, 6: 413 vs 174 |
| cabot-citrus-farms-2 | Cabot Citrus Farms The Roost Course (Brooksville) | high | 72/72 | 44 | par 5: 5 vs 4, 9: 4 vs 5, 10: 5 vs 4, 11: 4 vs 5, 13: 3 vs 4, 14: 4 vs 3, 16: 3 vs 5, 17: 4 vs 3, 18: 5 vs 4; fits another hole: 8→14, 9→5, 10→3, 11→7, 12→10, 13→8, 14→7, 16→8; length (10 off) 16: 234 vs 510, 13: 238 vs 478, 14: 404 vs 165, 10: 604 vs 371 |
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
| southern-hills-country-club | Front Nine Back Nine At Southern Hills Country Club (Tulsa) | high | 71/71 | 12 | fits another hole: 6→8, 10→2, 11→6; length (6 off) 10: 442 vs 374, 18: 486 vs 423, 7: 483 vs 424, 2: 489 vs 440 |

## Every course whose pars disagree

| Course | Card | Match | Par ours/card | Score | Specifics |
| --- | --- | --- | --- | --- | --- |
| forest-ridge-golf-club | The Club At Forest Ridge (Broken Arrow) | high | 72/72 | 66 | fits the card numbered 9 holes on (nines swapped); par 2: 4 vs 5, 3: 3 vs 4, 4: 4 vs 3, 5: 5 vs 4, 6: 4 vs 3, 7: 3 vs 4, 11: 5 vs 4, 12: 4 vs 3, 13: 3 vs 4, 14: 4 vs 5, 15: 3 vs 4, 16: 4 vs 3; fits another hole: 2→15, 3→12, 4→8, 5→9, 6→15, 7→12, 11→2, 12→13, 13→6, 14→5, 15→6, 16→13; length (12 off) 13: 175 vs 430, 15: 169 vs 412, 3: 197 vs 436, 6: 413 vs 174 |
| great-river-golf-club | River Club (Milford) | high | 72/92 | 69 | 18 holes vs 23; fits the card numbered 9 holes on (nines swapped); par 1: 4 vs 3, 2: 3 vs 4, 3: 5 vs 4, 4: 4 vs 5, 6: 5 vs 3, 8: 3 vs 5, 10: 3 vs 4, 11: 4 vs 3, 12: 4 vs 5, 13: 5 vs 4, 15: 3 vs 5, 17: 5 vs 3; fits another hole: 1→3, 2→11, 3→12, 4→7, 6→15, 8→17, 10→1, 11→2, 12→3, 13→4, 15→6, 17→8; length (12 off) 15: 152 vs 518, 6: 513 vs 156, 17: 554 vs 224, 8: 223 vs 545 |
| colonial-country-club | Colonial Country Club (Fort Worth) | high | 70/58 | 20 | par 1: 5 vs 3, 2: 4 vs 3, 3: 4 vs 3, 5: 4 vs 3, 6: 4 vs 3, 11: 5 vs 3, 12: 4 vs 3, 14: 4 vs 3, 15: 4 vs 3, 17: 4 vs 3 |
| cabot-citrus-farms-2 | Cabot Citrus Farms The Roost Course (Brooksville) | high | 72/72 | 44 | par 5: 5 vs 4, 9: 4 vs 5, 10: 5 vs 4, 11: 4 vs 5, 13: 3 vs 4, 14: 4 vs 3, 16: 3 vs 5, 17: 4 vs 3, 18: 5 vs 4; fits another hole: 8→14, 9→5, 10→3, 11→7, 12→10, 13→8, 14→7, 16→8; length (10 off) 16: 234 vs 510, 13: 238 vs 478, 14: 404 vs 165, 10: 604 vs 371 |
| blackwolf-run | Blackwolf Run (Kohler) | given | 72/72 | 17 | par 1: 5 vs 4, 3: 4 vs 3, 4: 3 vs 5, 7: 4 vs 5, 8: 5 vs 3, 10: 3 vs 4, 13: 3 vs 4, 15: 4 vs 3; length (1 off) 3: 420 vs 468 |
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

<!-- Written by hand from here on: kept when the report is made again. -->

## What was done about it (December 2026)

Three stages, over the same 419 courses: as first checked; the same courses with the check no longer taken in by cards
whose pars can't be right; and after the fixes.

| | First check | Check corrected | After the fixes |
| --- | --- | --- | --- |
| Courses that disagree on a par (holes) | 84 (258) | 75 (187) | 21 (90) |
| With holes flagged out of order | 122 | 123 | 122 (reasons below) |
| Cards that don't look like our course | 39 | 32 | 30 |
| Cards shown in the game | 331 | 331 | 338 |

### Order

The walk from each green to the next tee settles which is right, the map or the card, everywhere but where whole nines
are swapped (the walk is the same either way), which took other sources.

| Course | Wrong | Decided by |
| --- | --- | --- |
| dupont-championship-course | Map: nines swapped, fixed | A hole-by-hole account of a round in October 2020 and GolfPass's card are numbered as the card is; one listing (GolfLink) as the map is |
| caves-valley-golf-club | Map: nines swapped, fixed | The BMW Championship's 16th (par 5) and 17th (par 3) are the map's 7 and 8 |
| buffalo-dunes | Map: nines swapped, fixed | The Fried Egg's account of the rebuilt course (a short par-3 8th, a very short par-4 13th, a par-5 14th); one listing (GolfLink) as the map is |
| great-river-golf-club | Card | GolfPass's card and the signature par-3 15th are numbered as the map is |
| forest-ridge-golf-club | Card | A player's account of 13, 14 and 15, and two other cards, are numbered as the map is |
| grand-bear | Map: holes 3 and 4 swapped, fixed | Pars and lengths fit swapped, and the walk drops from 2,118 to 1,554 yd |
| pinehurst-no-2, pinehurst-no-4 | Our import, fixed | The map numbers them "16 - #2", which was read as no number, so the order was guessed; every par of No. 2 now matches |

The courses still flagged, and why each was left. A flag means only that a hole's length is near another hole's on the
card; with 18 holes that often happens by chance, mostly where our back tee isn't the card's.

| Course | Flagged (ours→card's) | Why it's left |
| --- | --- | --- |
| bandon-dunes-golf-resort-2 | 15→12 | The map's order is right: 79 yd from green to next tee on average; trading any of these holes adds 723 yd or more. |
| bandon-sheep-ranch | 3→5 | The map's order is right: 64 yd from green to next tee on average; trading any of these holes adds 1,443 yd or more. |
| bay-hill-golf-club | 4→16 | The map's order is right: 84 yd from green to next tee on average; trading any of these holes adds 6,484 yd or more. |
| baywood-greens-golf-course | 14→2 | The map's order is right: 89 yd from green to next tee on average; trading any of these holes adds 4,294 yd or more. |
| bidermann-golf-course | 6→2 | The map's order is right: 80 yd from green to next tee on average; trading any of these holes adds 2,207 yd or more. |
| big-creek | 18→3 | The map's order is right: 116 yd from green to next tee on average; trading any of these holes adds 2,663 yd or more. |
| blessings-golf-club | 3→8, 17→3 | The map's order is right: 93 yd from green to next tee on average; trading any of these holes adds 1,262 yd or more. |
| boothbay-harbor-country-club | 7→17 | The map's order is right: 95 yd from green to next tee on average; trading any of these holes adds 1,125 yd or more. |
| boston-golf-club | 8→11 | The map's order is right: 66 yd from green to next tee on average; trading any of these holes adds 2,443 yd or more. |
| brickyard-crossing-golf-course | 10→14 | The map's order is right: 97 yd from green to next tee on average; trading any of these holes adds 3,134 yd or more. |
| brookside-country-club | 8→13, 14→12 | The map's order is right: 53 yd from green to next tee on average; trading any of these holes adds 725 yd or more. |
| buffalo-dunes | 3→12, 11→1, 12→2 | Nines swapped back (see above). What's left is from the course's rebuilding: the map has the old 12th and 13th. |
| cabot-citrus-farms | 17→15 | The map's order is right: 98 yd from green to next tee on average; trading any of these holes adds 1,863 yd or more. |
| cabot-citrus-farms-2 | 8→14, 9→5, 10→3, 11→7, 12→10, 13→8, 14→7, 16→8 | The map's order is right: 86 yd from green to next tee on average; trading any of these holes adds 759 yd or more. |
| calusa-pines-golf-club | 16→3 | The map's order is right: 81 yd from green to next tee on average; trading any of these holes adds 2,043 yd or more. |
| canebrake-country-club | 16→7 | The map's order is right: 152 yd from green to next tee on average; trading any of these holes adds 6,930 yd or more. |
| canterbury-golf-club | 7→3 | The map's order is right: 68 yd from green to next tee on average; trading any of these holes adds 1,593 yd or more. |
| cape-arundel-golf-club | 17→2 | The map's order is right: 44 yd from green to next tee on average; trading any of these holes adds 3,436 yd or more. |
| caves-valley-golf-club | 1→5, 3→17, 6→17 | The map's order is right: 110 yd from green to next tee on average; trading any of these holes adds 2,677 yd or more. |
| cedar-rapids-country-club | 2→1 | The map's order is right: 69 yd from green to next tee on average; trading any of these holes adds 733 yd or more. |
| chambers-bay-golf-course | 3→9 | The map's order is right: 86 yd from green to next tee on average; trading any of these holes adds 2,894 yd or more. |
| cherokee-hills-golf-club | 13→11 | The map's order is right: 94 yd from green to next tee on average; trading any of these holes adds 1,820 yd or more. |
| chicago-golf-club | 5→14, 9→1, 12→1, 17→1 | The map's order is right: 49 yd from green to next tee on average; trading any of these holes adds 585 yd or more. |
| columbia-country-club | 2→15, 4→13, 13→16 | The map's order is right: 62 yd from green to next tee on average; trading any of these holes adds 1,018 yd or more. |
| coral-canyon-golf-course | 15→2 | The map's order is right: 112 yd from green to next tee on average; trading any of these holes adds 3,192 yd or more. |
| country-club-of-birmingham-2 | 4→5, 6→11 | The map's order is right: 59 yd from green to next tee on average; trading any of these holes adds 683 yd or more. |
| dacotah-ridge-golf-club | 2→1, 9→17, 14→10, 15→1, 16→11 | The map's order is right: 88 yd from green to next tee on average; trading any of these holes adds 742 yd or more. |
| davenport-country-club | 1→6 | The map's order is right: 68 yd from green to next tee on average; trading any of these holes adds 2,297 yd or more. |
| deacon-s-lodge | 4→12, 7→12 | The map's order is right: 139 yd from green to next tee on average; trading any of these holes adds 2,381 yd or more. |
| deerfield | 6→3, 9→15 | The map's order is right: 85 yd from green to next tee on average; trading any of these holes adds 1,331 yd or more. |
| dismal-river-club-2 | 18→9 | The map's order is right: 72 yd from green to next tee on average; trading any of these holes adds 3,264 yd or more. |
| east-lake-golf-club | 16→7 | The map's order is right: 65 yd from green to next tee on average; trading any of these holes adds 2,630 yd or more. |
| eastward-ho-country-club | 6→16 | The map's order is right: 54 yd from green to next tee on average; trading any of these holes adds 5,463 yd or more. |
| edgewood-tahoe-golf-course | 15→11 | The map's order is right: 89 yd from green to next tee on average; trading any of these holes adds 1,871 yd or more. |
| fields-ranch-east-course | 16→9 | The map's order is right: 82 yd from green to next tee on average; trading any of these holes adds 2,377 yd or more. |
| flint-hills-national-golf-club | 4→17 | The map's order is right: 77 yd from green to next tee on average; trading any of these holes adds 1,392 yd or more. |
| forest-ridge-golf-club | 2→15, 3→12, 4→8, 5→9, 6→15, 7→12, 11→2, 12→13, 13→6, 14→5, 15→6, 16→13 | The card is wrong: it has the nines swapped. A player's account (par 3s at 13 and 15, a short par-4 14th) and two other published cards are numbered as the map is. |
| galloway-national-golf-club | 2→5 | The map's order is right: 126 yd from green to next tee on average; trading any of these holes adds 682 yd or more. |
| gamble-sands-golf-course | 1→5, 6→16, 14→2 | The map's order is right: 75 yd from green to next tee on average; trading any of these holes adds 893 yd or more. |
| gold-mountain-golf-course-2 | 6→11, 15→18 | The map's order is right: 84 yd from green to next tee on average; trading any of these holes adds 1,543 yd or more. |
| golden-horseshoe-golf-club-gold-course | 10→9, 11→5 | The map's order is right: 72 yd from green to next tee on average; trading any of these holes adds 539 yd or more. |
| great-river-golf-club | 1→3, 2→11, 3→12, 4→7, 6→15, 8→17, 10→1, 11→2, 12→3, 13→4, 15→6, 17→8 | The card is wrong: it has the nines swapped. GolfPass's card and the club's signature hole, the par-3 15th by the river, are numbered as the map is. |
| green-mountain-national-golf-course | 5→7 | The map's order is right: 81 yd from green to next tee on average; trading any of these holes adds 2,209 yd or more. |
| hart-ranch-golf-club | 8→5 | The map's order is right: 111 yd from green to next tee on average; trading any of these holes adds 1,711 yd or more. |
| hawktree-golf-club | 9→2, 15→13, 17→13 | The map's order is right: 87 yd from green to next tee on average; trading any of these holes adds 852 yd or more. |
| holston-hills-country-club | 1→6, 3→6, 5→7, 9→16, 13→6 | The map's order is right: 85 yd from green to next tee on average; trading any of these holes adds 1,103 yd or more. |
| idle-hour-country-club | 2→13 | The map's order is right: 80 yd from green to next tee on average; trading any of these holes adds 2,542 yd or more. |
| jacoby-golf-course | 3→12, 8→18 | The map's order is right: 76 yd from green to next tee on average; trading any of these holes adds 1,861 yd or more. |
| kiawah-island-golf-resort-the-ocean-course | 13→12 | The map's order is right: 103 yd from green to next tee on average; trading any of these holes adds 1,302 yd or more. |
| kosati-pines | 3→12, 12→3 | The map's order is right: 101 yd from green to next tee on average; trading any of these holes adds 4,678 yd or more. |
| long-cove-club | 2→13 | The map's order is right: 89 yd from green to next tee on average; trading any of these holes adds 4,462 yd or more. |
| manchester-country-club | 2→12, 3→16, 4→6 | The map's order is right: 53 yd from green to next tee on average; trading any of these holes adds 583 yd or more. |
| meadow-brook | 17→6 | The map's order is right: 90 yd from green to next tee on average; trading any of these holes adds 2,454 yd or more. |
| medinah-country-club | 11→3, 13→2, 14→7, 15→8, 16→4 | The map's order is right: 80 yd from green to next tee on average; trading any of these holes adds 828 yd or more. |
| metairie-country-club | 13→16, 17→12 | The map's order is right: 65 yd from green to next tee on average; trading any of these holes adds 1,271 yd or more. |
| minnehaha-country-club | 13→1 | The map's order is right: 82 yd from green to next tee on average; trading any of these holes adds 2,807 yd or more. |
| moraine-country-club | 11→18, 18→6 | The map's order is right: 63 yd from green to next tee on average; trading any of these holes adds 1,087 yd or more. |
| national-golf-links-of-america | 14→16 | The map's order is right: 52 yd from green to next tee on average; trading any of these holes adds 2,294 yd or more. |
| nemacolin-resort-shepherd-s-rock | 2→3, 10→7, 12→5 | The map's order is right: 131 yd from green to next tee on average; trading any of these holes adds 1,616 yd or more. |
| oak-hill-country-club-east-course | 15→5 | The map's order is right: 72 yd from green to next tee on average; trading any of these holes adds 4,759 yd or more. |
| oakmont-country-club | 7→15, 13→6 | The map's order is right: 83 yd from green to next tee on average; trading any of these holes adds 1,272 yd or more. |
| oklahoma-city-golf-country-club | 7→10, 8→12 | The map's order is right: 59 yd from green to next tee on average; trading any of these holes adds 2,658 yd or more. |
| old-elm-club | 12→9 | The map's order is right: 46 yd from green to next tee on average; trading any of these holes adds 3,116 yd or more. |
| omaha-country-club | 11→7, 12→1 | The map's order is right: 67 yd from green to next tee on average; trading any of these holes adds 619 yd or more. |
| peachtree-golf-club | 13→1 | The map's order is right: 81 yd from green to next tee on average; trading any of these holes adds 2,003 yd or more. |
| pine-needles | 5→16 | The map's order is right: 61 yd from green to next tee on average; trading any of these holes adds 4,241 yd or more. |
| pinehurst-no-2 | 5→10, 11→13 | The map's order is right: 54 yd from green to next tee on average; trading any of these holes adds 804 yd or more. |
| pinehurst-no-4 | 5→3, 7→16 | The map's order is right: 75 yd from green to next tee on average; trading any of these holes adds 725 yd or more. |
| point-judith-country-club | 11→16 | The map's order is right: 66 yd from green to next tee on average; trading any of these holes adds 2,150 yd or more. |
| portsmouth-country-club | 5→16 | The map's order is right: 75 yd from green to next tee on average; trading any of these holes adds 1,268 yd or more. |
| prairie-dunes | 11→13 | The map's order is right: 66 yd from green to next tee on average; trading any of these holes adds 1,831 yd or more. |
| prouts-neck-country-club | 4→9 | The map's order is right: 61 yd from green to next tee on average; trading any of these holes adds 1,654 yd or more. |
| rutland-country-club | 5→3, 8→10, 18→10 | The map's order is right: 77 yd from green to next tee on average; trading any of these holes adds 665 yd or more. |
| sage-valley-golf-club | 12→7, 18→17 | The map's order is right: 77 yd from green to next tee on average; trading any of these holes adds 611 yd or more. |
| salish-cliffs-golf-club | 7→5 | The map's order is right: 127 yd from green to next tee on average; trading any of these holes adds 1,819 yd or more. |
| sand-creek-station | 1→15, 4→16, 6→15, 8→9, 10→16, 14→9 | The map's order is right: 124 yd from green to next tee on average; trading any of these holes adds 1,068 yd or more. |
| sand-valley | 1→11, 3→5, 8→17, 10→11, 11→12, 16→17, 17→4, 18→2 | The map's order is right: 62 yd from green to next tee on average; trading any of these holes adds 904 yd or more. |
| seaside-course | 3→12 | The map's order is right: 72 yd from green to next tee on average; trading any of these holes adds 2,762 yd or more. |
| seminole-golf-club | 2→6 | The map's order is right: 46 yd from green to next tee on average; trading any of these holes adds 1,611 yd or more. |
| sentryworld-golf-course | 7→16, 8→11 | The map's order is right: 80 yd from green to next tee on average; trading any of these holes adds 856 yd or more. |
| settler-s-bay-golf-course | 5→16, 7→6, 12→4, 13→9 | The map's order is right: 81 yd from green to next tee on average; trading any of these holes adds 854 yd or more. |
| shinnecock-hills-golf-club | 4→3, 8→6, 18→3 | The map's order is right: 80 yd from green to next tee on average; trading any of these holes adds 1,006 yd or more. |
| shoal-creek | 12→14, 13→8 | The map's order is right: 95 yd from green to next tee on average; trading any of these holes adds 2,085 yd or more. |
| shooting-star | 8→1, 14→8, 16→4 | The map's order is right: 109 yd from green to next tee on average; trading any of these holes adds 2,193 yd or more. |
| shoreacres | 8→14, 15→1, 16→10 | The map's order is right: 57 yd from green to next tee on average; trading any of these holes adds 1,431 yd or more. |
| skokie-country-club | 14→6 | The map's order is right: 68 yd from green to next tee on average; trading any of these holes adds 2,459 yd or more. |
| snake-river-sporting-club | 13→5 | The map's order is right: 93 yd from green to next tee on average; trading any of these holes adds 7,786 yd or more. |
| souris-valley-golf-course | 11→18, 15→18 | The map's order is right: 98 yd from green to next tee on average; trading any of these holes adds 1,081 yd or more. |
| southern-highlands-golf-club | 11→1 | The map's order is right: 96 yd from green to next tee on average; trading any of these holes adds 1,631 yd or more. |
| southern-hills-country-club | 6→8, 10→2, 11→6 | The map's order is right: 55 yd from green to next tee on average; trading any of these holes adds 1,910 yd or more. |
| southern-hills-golf-course | 9→1 | The map's order is right: 126 yd from green to next tee on average; trading any of these holes adds 595 yd or more. |
| spirit-hollow-golf-course | 15→7 | The map's order is right: 114 yd from green to next tee on average; trading any of these holes adds 2,400 yd or more. |
| squire-creek-country-club | 12→3, 14→15 | The map's order is right: 94 yd from green to next tee on average; trading any of these holes adds 1,036 yd or more. |
| streamsong-resort-red-and-blue-courses-2 | 3→6, 12→13, 17→9 | The map's order is right: 82 yd from green to next tee on average; trading any of these holes adds 1,304 yd or more. |
| sutton-bay-golf-course | 1→6, 4→11, 14→18 | The map's order is right: 79 yd from green to next tee on average; trading any of these holes adds 2,322 yd or more. |
| sweetens-cove-golf-club | 4→9 | The map's order is right: 81 yd from green to next tee on average; trading any of these holes adds 1,414 yd or more. |
| teton-pines-country-club | 13→4 | The map's order is right: 73 yd from green to next tee on average; trading any of these holes adds 1,412 yd or more. |
| the-alotian-club | 2→10, 3→7, 9→18, 11→16 | The map's order is right: 96 yd from green to next tee on average; trading any of these holes adds 1,647 yd or more. |
| the-club-at-3-creek | 15→3, 17→3 | The map's order is right: 120 yd from green to next tee on average; trading any of these holes adds 6,078 yd or more. |
| the-club-at-las-campanas-2 | 3→5 | The map's order is right: 100 yd from green to next tee on average; trading any of these holes adds 1,928 yd or more. |
| the-country-club-ma | 15→3 | The map's order is right: 71 yd from green to next tee on average; trading any of these holes adds 2,592 yd or more. |
| the-country-club-of-scranton | 2→13, 18→12 | The map's order is right: 72 yd from green to next tee on average; trading any of these holes adds 975 yd or more. |
| the-golf-club-at-black-rock | 11→6, 14→7 | The map's order is right: 93 yd from green to next tee on average; trading any of these holes adds 4,209 yd or more. |
| the-golf-club-at-devils-tower | 2→9, 3→9, 6→9, 15→4, 16→12, 17→9 | The map's order is right: 109 yd from green to next tee on average; trading any of these holes adds 368 yd or more. |
| the-harvester-golf-club | 2→5, 11→7 | The map's order is right: 85 yd from green to next tee on average; trading any of these holes adds 1,544 yd or more. |
| the-idaho-club | 17→13 | The map's order is right: 113 yd from green to next tee on average; trading any of these holes adds 1,521 yd or more. |
| the-kingsley-club | 4→6 | The map's order is right: 71 yd from green to next tee on average; trading any of these holes adds 1,337 yd or more. |
| the-links-at-lighthouse-sound | 1→10, 5→13 | The map's order is right: 178 yd from green to next tee on average; trading any of these holes adds 2,135 yd or more. |
| the-olde-farm | 6→4, 9→3, 12→4, 13→2, 18→1 | The map's order is right: 62 yd from green to next tee on average; trading any of these holes adds 938 yd or more. |
| the-patriot-golf-club | 2→3, 11→9, 12→3, 16→15, 18→3 | The map's order is right: 94 yd from green to next tee on average; trading any of these holes adds 957 yd or more. |
| the-plantation-course | 8→11, 12→16 | The map's order is right: 128 yd from green to next tee on average; trading any of these holes adds 4,612 yd or more. |
| the-prairie-club | 11→13 | The map's order is right: 65 yd from green to next tee on average; trading any of these holes adds 3,068 yd or more. |
| the-resort-at-glade-springs-cobb-course | 3→17, 13→7 | The map's order is right: 77 yd from green to next tee on average; trading any of these holes adds 3,942 yd or more. |
| tournament-players-club-of-louisiana | 16→5 | The map's order is right: 85 yd from green to next tee on average; trading any of these holes adds 2,745 yd or more. |
| tpc-deere-run | 1→14, 3→16, 7→3, 9→14, 15→6 | The map's order is right: 128 yd from green to next tee on average; trading any of these holes adds 1,299 yd or more. |
| trail-creek-golf-course | 7→12, 10→4, 11→12, 17→4 | The map's order is right: 165 yd from green to next tee on average; trading any of these holes adds 548 yd or more. |
| tumble-creek-golf-course | 10→3 | The map's order is right: 94 yd from green to next tee on average; trading any of these holes adds 3,629 yd or more. |
| university-of-louisville-golf-club | 1→15 | The map's order is right: 99 yd from green to next tee on average; trading any of these holes adds 1,484 yd or more. |
| valhalla-golf-club | 5→12 | The map's order is right: 95 yd from green to next tee on average; trading any of these holes adds 3,263 yd or more. |
| williams-college-taconic-golf-course | 2→4, 16→12 | The map's order is right: 62 yd from green to next tee on average; trading any of these holes adds 722 yd or more. |
| wilmington-country-club | 2→17, 4→15, 12→3, 15→17, 17→12 | The map's order is right: 87 yd from green to next tee on average; trading any of these holes adds 609 yd or more. |
| wolf-creek-golf-club | 6→4, 9→18 | The walk can't tell 9 from 18 (both end at the clubhouse), but the 18th is described as a short uphill par 4 of 295 yd, which is ours; hole 9 is mapped from a forward tee. |

### Pars

Ours was changed (`tools/hole-fixes`) where the lengths agree (or ours can't be the tagged par at that length) and the
change brings the course to the par its tees are rated at, or keeps it there: 72 holes on 54 courses. The map's tags
were wrong, not our guesses from length. Among them were plain slips (Inverness's 12th tagged par 18, Baywood Greens'
10th par 1) and a 591-yd par 4 at Pinehurst No. 4. These were left:

| Course | Holes | Why |
| --- | --- | --- |
| great-river-golf-club, forest-ridge-golf-club | 12 each | The card's nines are swapped (above) |
| colonial-country-club, blackwolf-run, quail-hollow-club | 10, 8, 6 | The card's pars are wrong: par 3s of over 400 yd or par 5s of under 250. Where it has lengths they fit ours |
| bully-pulpit-golf-course | 5, 6 | The card has them the wrong way round (a 210-yd par 5) |
| cabot-citrus-farms-2 | 9 | The card's lengths are another course's of the resort, or an earlier routing; ours are named "Oaks 1" to "Oaks 18" on the map |
| souris-valley-golf-course | 1, 2, 3, 11, 15, 16 | Our import is at fault: holes 1 to 4 (84 to 108 yd) are a par-3 course's. Needs the map cut down and the course made again |
| medinah-country-club, wilmington-country-club, buffalo-dunes | 4, 6, 2 | Rebuilt or re-routed since one of the two was made; the lengths don't fit either, so the pars can't be judged |
| the-ridgewood-country-club | 11, 12 | A card for two of the club's nines against a map of three; the lengths don't fit |
| coral-canyon-golf-course | 10, 16 | One is a par 5 and the other a par 4; both are about 520 yd on the card, so the lengths can't say which |
| cabot-citrus-farms, manchester-country-club, the-cascades | 4 and 17; 2; 12 | The card's hole is 50 yd or more longer than ours: a different tee, or a different hole |
| samoset-golf-course, tumble-creek-golf-course | 18 | The card's own hole pars don't add up to the par it rates its tees at |
| east-lake-golf-club, oak-hill-country-club-east-course, winged-foot-golf-club | 1; 17; 16 | Par 5 for members, par 4 in championships; the map has the championship's |

### Cards that don't look like our course, and loose matches

`scorecard <folder> --nearby` was run for all of them.

- **A better card found** (`--id`): blackwolf-run (its own card; it had Riverdale's). Also streamsong-resort-red-and-blue-courses,
  the-cascades and monterey-peninsula-country-club-shore-course, whose cards had other courses' holes mixed in.
- **The right card after all**, with pars that can't be right or don't fit: colonial-country-club,
  jackson-hole-golf-tennis-club, the-country-club-of-virginia-james-river, victoria-national-golf-club, mammoth-dunes-2 and
  others. Their lengths fit hole by hole, so the check now takes them.
- **The club has several courses and OpenGolfAPI has a card for one** (another of the club's, not ours): baltimore-country-club-2,
  bandon-dunes-golf-resort and -3, country-club-of-birmingham, dismal-river-club, forest-dunes-golf-resort and
  forest-dunes-the-loop-course, golf-courses-of-lawsonia-2, mammoth-dunes and -3, medinah-country-club-2 and -3,
  olympia-fields-country-club-2, the-prairie-club-2, whistling-straits, shangri-la-golf-club.
- **The right club, but the card's holes are mixed up or not ours**: bayonne-golf-club, country-club-of-sioux-falls,
  hurstbourne-country-club, newport-country-club, ohoopee-match-club, old-warson-country-club, pete-dye-course, silvies-ranch,
  the-quarry, tournament-club-of-iowa. Nothing nearer on OpenGolfAPI.
- **Pars all agree but the lengths are far off**: augusta-country-club, the-ledges, wynn-golf-course. The card's yardages
  are wrong or from other tees.
- **Our import is at fault**: atkinson-resort-country-club's holes 1 to 9 (56 to 130 yd) are the resort's par-3 course's.
- **The 9 loose matches** stay without a card. OpenGolfAPI doesn't have these courses within reach; every guess was
  another course, except for one published under another name, which is left alone on purpose.

### Found on the way: holes played backwards (fixed)

The same walks showed holes loaded with the tee and green the wrong way round. The import reversed a hole line it thought
was drawn green to tee, going by the nearest mapped green and tee; where a hole's own wasn't mapped, that was a
neighbor's. Of 8,661 hole lines it reversed 380, and at least 337 of those ended on a green or started on a tee as drawn.
A line is now played as drawn unless its own ends say it's backwards (`OsmCourse.DrawnBackwards`). That turned 222 holes
round on 53 courses, and changed which holes Souris Valley plays as its 1st to 3rd. The walk from green to tee got
shorter on all 54 (Friar's Head: 5,362 yd to 1,050) and no hole is left that would shorten its course's by 250 yd turned
round. Not checked against aerial photos. The 54 courses' fingerprints changed; their files and versions didn't.
