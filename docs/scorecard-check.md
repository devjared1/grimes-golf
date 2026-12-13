# Scorecard check (OpenGolfAPI)

Made by `CourseTool scorecard --all` on 2026-12-13. Scorecards: © OpenStreetMap contributors (ODbL 1.0) via OpenGolfAPI.
Our lengths are measured the way the game measures a hole (along its line, from the hole's own tee, which is the
back tee); the card's are its longest tee set. A length is off past 30 yd and 10%; a hole is out of order when its
length fits another hole on the card (of the same par) far better than its own.

- Courses: 418
- Matched and checked: 409 (385 high, 24 medium)
- Matched only loosely (not fetched; give `--id` to use the guess): 9
- No course on OpenGolfAPI near: 0
- Cards with hole-by-hole data: 409; without (tees and totals only): 0
- Cards that don't look like our course at all (most pars disagree, or lengths a quarter out; left out of what follows): 39
- Disagree on par on at least one hole: 84 (258 holes)
- With holes probably out of order: 122
- With a different number of holes from the card: 35
- Hole lengths, ours minus the card's back tees, over 6456 holes: median -3 yd, mean |difference| 17 yd; off by more than the allowance: 681 holes
- API requests this run: 0 (the rest came from the cache)

## Worst offenders

Ranked by a score: 2 a hole for a par that disagrees or a hole out of order, 1 for a length off, 6 for a course
that fits the card numbered from another hole, 3 for a different number of holes.

| Course | Card | Match | Par ours/card | Score | Specifics |
| --- | --- | --- | --- | --- | --- |
| dupont-championship-course | Dupont Country Club Championship Course (Wilmington) | high | 71/71 | 76 | fits the card numbered 9 holes on (nines swapped); par 2: 4 vs 5, 4: 4 vs 3, 5: 3 vs 4, 7: 4 vs 5, 9: 5 vs 4, 11: 5 vs 4, 13: 3 vs 4, 14: 4 vs 3, 16: 5 vs 4, 18: 4 vs 5; fits another hole: 1→9, 2→12, 4→1, 5→14, 6→3, 7→5, 8→17, 9→18, 10→1, 11→2, 12→1, 13→4, 14→5, 15→12, 16→7, 17→14, 18→5; length (16 off) 14: 409 vs 181, 5: 183 vs 410, 2: 432 vs 610, 7: 401 vs 574 |
| caves-valley-golf-club | Caves Valley Golf Club (Towson) | high | 71/72 | 70 | fits the card numbered 9 holes on (nines swapped); par 2: 4 vs 5, 3: 5 vs 3, 4: 3 vs 5, 6: 4 vs 3, 7: 5 vs 4, 8: 3 vs 4, 12: 3 vs 5, 13: 5 vs 3, 15: 3 vs 4, 16: 4 vs 5, 17: 4 vs 3; fits another hole: 2→11, 3→16, 4→17, 5→15, 8→17, 9→15, 10→5, 12→17, 13→16, 14→5, 15→17, 16→8, 17→15; length (16 off) 13: 586 vs 198, 3: 566 vs 187, 4: 220 vs 540, 12: 222 vs 521 |
| great-river-golf-club | River Club (Milford) | high | 72/92 | 69 | 18 holes vs 23; fits the card numbered 9 holes on (nines swapped); par 1: 4 vs 3, 2: 3 vs 4, 3: 5 vs 4, 4: 4 vs 5, 6: 5 vs 3, 8: 3 vs 5, 10: 3 vs 4, 11: 4 vs 3, 12: 4 vs 5, 13: 5 vs 4, 15: 3 vs 5, 17: 5 vs 3; fits another hole: 1→3, 2→11, 3→12, 4→7, 6→15, 8→17, 10→1, 11→2, 12→3, 13→4, 15→6, 17→8; length (12 off) 15: 152 vs 518, 6: 513 vs 156, 17: 554 vs 224, 8: 223 vs 545 |
| forest-ridge-golf-club | The Club At Forest Ridge (Broken Arrow) | high | 72/72 | 66 | fits the card numbered 9 holes on (nines swapped); par 2: 4 vs 5, 3: 3 vs 4, 4: 4 vs 3, 5: 5 vs 4, 6: 4 vs 3, 7: 3 vs 4, 11: 5 vs 4, 12: 4 vs 3, 13: 3 vs 4, 14: 4 vs 5, 15: 3 vs 4, 16: 4 vs 3; fits another hole: 2→15, 3→12, 4→8, 5→9, 6→15, 7→12, 11→2, 12→13, 13→6, 14→5, 15→6, 16→13; length (12 off) 13: 175 vs 430, 15: 169 vs 412, 3: 197 vs 436, 6: 413 vs 174 |
| buffalo-dunes | Buffalo Dunes Golf Course (Garden City) | high | 72/72 | 61 | fits the card numbered 9 holes on (nines swapped); par 1: 5 vs 4, 3: 4 vs 3, 4: 3 vs 5, 5: 5 vs 4, 7: 4 vs 5, 10: 4 vs 5, 13: 5 vs 4, 14: 4 vs 5, 16: 5 vs 4; fits another hole: 1→7, 3→2, 5→7, 7→5, 8→17, 9→2, 10→18, 11→1, 13→14, 14→1, 15→1, 16→7; length (13 off) 4: 199 vs 534, 13: 520 vs 265, 16: 563 vs 313, 3: 391 vs 184 |
| cabot-citrus-farms-2 | Cabot Citrus Farms The Roost Course (Brooksville) | high | 72/72 | 44 | par 5: 5 vs 4, 9: 4 vs 5, 10: 5 vs 4, 11: 4 vs 5, 13: 3 vs 4, 14: 4 vs 3, 16: 3 vs 5, 17: 4 vs 3, 18: 5 vs 4; fits another hole: 8→14, 9→5, 10→3, 11→7, 12→10, 13→8, 14→7, 16→8; length (10 off) 16: 234 vs 510, 13: 238 vs 478, 14: 404 vs 165, 10: 604 vs 371 |
| pinehurst-no-2 | Pinehurst Resort Country Club No 2 (Pinehurst) | medium | 72/72 | 40 | par 4: 3 vs 4, 5: 4 vs 5, 6: 4 vs 3, 7: 5 vs 4, 11: 3 vs 4, 16: 4 vs 5, 17: 4 vs 3, 18: 5 vs 4; fits another hole: 3→1, 4→6, 5→2, 6→4, 7→16, 16→1, 18→10; length (10 off) 17: 506 vs 185, 4: 206 vs 474, 6: 470 vs 203, 11: 229 vs 455 |
| holston-hills-country-club | Holston Hills Country Club (Knoxville) | high | 72/72 | 28 | fits another hole: 1→6, 3→6, 5→7, 9→16, 13→6; length (18 off) 15: 280 vs 426, 18: 402 vs 541, 9: 296 vs 417, 5: 504 vs 614 |
| wilmington-country-club | South At Wilmington Country Club (Wilmington) | high | 71/71 | 28 | par 2: 3 vs 4, 4: 4 vs 3, 12: 5 vs 4, 15: 3 vs 4, 16: 4 vs 5, 17: 4 vs 3; fits another hole: 2→17, 4→15, 12→3, 15→17, 17→12; length (6 off) 16: 363 vs 647, 4: 402 vs 166, 12: 632 vs 417, 2: 216 vs 428 |
| souris-valley-golf-course | Souris Valley Golf Course (Minot) | high | 65/104 | 27 | 18 holes vs 26; par 1: 3 vs 4, 2: 3 vs 5, 3: 3 vs 4, 11: 4 vs 5, 15: 4 vs 5, 16: 3 vs 4; fits another hole: 11→18, 15→18; length (8 off) 2: 108 vs 519, 1: 103 vs 394, 3: 106 vs 325, 15: 405 vs 507 |
| sand-creek-station | Sand Creek Station Golf Club (Newton) | high | 72/72 | 26 | fits another hole: 1→15, 4→16, 6→15, 8→9, 10→16, 14→9; length (14 off) 5: 303 vs 420, 9: 295 vs 411, 10: 538 vs 640, 4: 530 vs 626 |
| the-golf-club-at-devils-tower | The Golf Club At Devils Tower (Hulett) | high | 72/72 | 26 | fits another hole: 2→9, 3→9, 6→9, 15→4, 16→12, 17→9; length (14 off) 3: 300 vs 455, 10: 267 vs 405, 11: 264 vs 400, 17: 325 vs 457 |
| medinah-country-club | Medinah Country Club (Medinah) | high | 72/72 | 25 | par 8: 3 vs 4, 11: 4 vs 3, 14: 5 vs 4, 18: 4 vs 5; fits another hole: 11→3, 13→2, 14→7, 15→8, 16→4; length (7 off) 11: 431 vs 209, 8: 195 vs 373, 14: 609 vs 455, 15: 369 vs 514 |
| tpc-deere-run | Tpc Deere Run (Silvis) | high | 71/71 | 23 | fits another hole: 1→14, 3→16, 7→3, 9→14, 15→6; length (13 off) 9: 351 vs 503, 18: 325 vs 476, 17: 428 vs 569, 10: 465 vs 596 |
| shooting-star | Shooting Star Of Jackson Hole (Teton Village) | high | 72/72 | 22 | par 11: 4 vs 5, 12: 5 vs 4; fits another hole: 8→1, 14→8, 16→4; length (12 off) 16: 378 vs 470, 14: 441 vs 523, 9: 467 vs 545, 3: 519 vs 594 |
| the-idaho-club | The Idaho Club (Sandpoint) | high | 71/81 | 22 | par 1: 4 vs 5, 2: 3 vs 5, 3: 4 vs 5, 4: 3 vs 5, 6: 4 vs 5, 7: 3 vs 5, 8: 4 vs 5; fits another hole: 17→13; length (6 off) 18: 466 vs 352, 11: 479 vs 380, 17: 415 vs 356, 15: 446 vs 392 |
| the-olde-farm | The Olde Farm Golf Club (Bristol) | high | 71/71 | 22 | fits another hole: 6→4, 9→3, 12→4, 13→2, 18→1; length (12 off) 17: 470 vs 364, 2: 498 vs 406, 16: 435 vs 359, 10: 448 vs 375 |
| the-patriot-golf-club | Patriot Golf Club (Owasso) | high | 72/72 | 22 | fits another hole: 2→3, 11→9, 12→3, 16→15, 18→3; length (12 off) 8: 481 vs 381, 16: 507 vs 443, 14: 471 vs 408, 10: 580 vs 521 |
| brook-hollow-golf-club | Brook Hollow Golf Club (Dallas) | high | 73/76 | 21 | 18 holes vs 19; par 1: 5 vs 4, 4: 3 vs 4, 5: 5 vs 4, 7: 5 vs 4, 8: 3 vs 4, 10: 3 vs 4, 12: 5 vs 4, 15: 5 vs 4, 16: 3 vs 4 |
| scottsdale-national-golf-club | Scottsdale National Golf Club The Other Course (Scottsdale) | medium | 73/172 | 21 | 18 holes vs 43; par 1: 5 vs 4, 2: 3 vs 4, 5: 5 vs 4, 6: 3 vs 4, 10: 5 vs 4, 12: 3 vs 4, 15: 5 vs 4, 16: 3 vs 4, 18: 5 vs 4 |
| trail-creek-golf-course | Trail Creek Course At Sun Valley Resort (Sun Valley) | high | 72/72 | 21 | fits another hole: 7→12, 10→4, 11→12, 17→4; length (13 off) 17: 159 vs 244, 7: 374 vs 457, 11: 370 vs 448, 16: 485 vs 556 |
| dacotah-ridge-golf-club | Dacotah Ridge Golf Club (Morton) | high | 72/72 | 20 | fits another hole: 2→1, 9→17, 14→10, 15→1, 16→11; length (10 off) 9: 340 vs 433, 7: 100 vs 177, 2: 377 vs 446, 14: 413 vs 476 |
| rutland-country-club | Rutland Country Club (Rutland) | high | 70/70 | 20 | fits another hole: 5→3, 8→10, 18→10; length (14 off) 2: 258 vs 381, 13: 393 vs 513, 14: 238 vs 347, 9: 208 vs 300 |
| windance-country-club | Windance Country Club (Gulfport) | high | 73/84 | 20 | par 1: 4 vs 5, 2: 4 vs 5, 4: 3 vs 5, 5: 4 vs 5, 6: 4 vs 5, 8: 3 vs 5, 9: 4 vs 5, 10: 4 vs 5, 11: 4 vs 5; length (2 off) 18: 379 vs 423, 13: 418 vs 379 |
| bayville-golf-club | Bayville Golf Club (Virginia Beach) | high | 72/104 | 19 | 18 holes vs 26; par 2: 3 vs 4, 4: 5 vs 4, 5: 3 vs 4, 6: 5 vs 4, 13: 3 vs 4, 15: 5 vs 4, 16: 3 vs 4, 18: 5 vs 4 |
| rtj-grand-national-golf | RTJ Grand National Golf (Opelika) | high | 72/132 | 19 | 18 holes vs 33; par 3: 3 vs 4, 4: 5 vs 4, 7: 5 vs 4, 8: 3 vs 4, 12: 5 vs 4, 14: 5 vs 4, 15: 3 vs 4, 17: 3 vs 4 |
| rtj-grand-national-golf-2 | RTJ Grand National Golf (Opelika) | high | 72/132 | 19 | 18 holes vs 33; par 2: 5 vs 4, 3: 3 vs 4, 6: 5 vs 4, 9: 3 vs 4, 11: 3 vs 4, 12: 5 vs 4, 15: 5 vs 4, 16: 3 vs 4 |
| the-ledgend | The Ledgend (Aurora) | high | 72/84 | 19 | 18 holes vs 21; par 2: 3 vs 4, 3: 5 vs 4, 6: 3 vs 4, 9: 5 vs 4, 11: 3 vs 4, 14: 5 vs 4, 16: 5 vs 4, 17: 3 vs 4 |
| northern-pines-golf-club | Northern Pines Golf Club (Kalispell) | high | 72/83 | 18 | par 1: 4 vs 5, 2: 4 vs 5, 3: 4 vs 5, 4: 3 vs 5, 6: 3 vs 5, 7: 4 vs 5, 9: 4 vs 5, 11: 4 vs 5, 12: 4 vs 5 |
| gamble-sands-golf-course | Gamble Sands Golf Course (Rocky Butte) | medium | 72/72 | 17 | par 5: 5 vs 4, 11: 5 vs 4, 13: 4 vs 5, 14: 3 vs 4; fits another hole: 1→5, 6→16; length (5 off) 14: 337 vs 457, 1: 509 vs 421, 18: 628 vs 561, 12: 269 vs 322 |

## Every course whose pars disagree

| Course | Card | Match | Par ours/card | Score | Specifics |
| --- | --- | --- | --- | --- | --- |
| forest-ridge-golf-club | The Club At Forest Ridge (Broken Arrow) | high | 72/72 | 66 | fits the card numbered 9 holes on (nines swapped); par 2: 4 vs 5, 3: 3 vs 4, 4: 4 vs 3, 5: 5 vs 4, 6: 4 vs 3, 7: 3 vs 4, 11: 5 vs 4, 12: 4 vs 3, 13: 3 vs 4, 14: 4 vs 5, 15: 3 vs 4, 16: 4 vs 3; fits another hole: 2→15, 3→12, 4→8, 5→9, 6→15, 7→12, 11→2, 12→13, 13→6, 14→5, 15→6, 16→13; length (12 off) 13: 175 vs 430, 15: 169 vs 412, 3: 197 vs 436, 6: 413 vs 174 |
| great-river-golf-club | River Club (Milford) | high | 72/92 | 69 | 18 holes vs 23; fits the card numbered 9 holes on (nines swapped); par 1: 4 vs 3, 2: 3 vs 4, 3: 5 vs 4, 4: 4 vs 5, 6: 5 vs 3, 8: 3 vs 5, 10: 3 vs 4, 11: 4 vs 3, 12: 4 vs 5, 13: 5 vs 4, 15: 3 vs 5, 17: 5 vs 3; fits another hole: 1→3, 2→11, 3→12, 4→7, 6→15, 8→17, 10→1, 11→2, 12→3, 13→4, 15→6, 17→8; length (12 off) 15: 152 vs 518, 6: 513 vs 156, 17: 554 vs 224, 8: 223 vs 545 |
| caves-valley-golf-club | Caves Valley Golf Club (Towson) | high | 71/72 | 70 | fits the card numbered 9 holes on (nines swapped); par 2: 4 vs 5, 3: 5 vs 3, 4: 3 vs 5, 6: 4 vs 3, 7: 5 vs 4, 8: 3 vs 4, 12: 3 vs 5, 13: 5 vs 3, 15: 3 vs 4, 16: 4 vs 5, 17: 4 vs 3; fits another hole: 2→11, 3→16, 4→17, 5→15, 8→17, 9→15, 10→5, 12→17, 13→16, 14→5, 15→17, 16→8, 17→15; length (16 off) 13: 586 vs 198, 3: 566 vs 187, 4: 220 vs 540, 12: 222 vs 521 |
| dupont-championship-course | Dupont Country Club Championship Course (Wilmington) | high | 71/71 | 76 | fits the card numbered 9 holes on (nines swapped); par 2: 4 vs 5, 4: 4 vs 3, 5: 3 vs 4, 7: 4 vs 5, 9: 5 vs 4, 11: 5 vs 4, 13: 3 vs 4, 14: 4 vs 3, 16: 5 vs 4, 18: 4 vs 5; fits another hole: 1→9, 2→12, 4→1, 5→14, 6→3, 7→5, 8→17, 9→18, 10→1, 11→2, 12→1, 13→4, 14→5, 15→12, 16→7, 17→14, 18→5; length (16 off) 14: 409 vs 181, 5: 183 vs 410, 2: 432 vs 610, 7: 401 vs 574 |
| brook-hollow-golf-club | Brook Hollow Golf Club (Dallas) | high | 73/76 | 21 | 18 holes vs 19; par 1: 5 vs 4, 4: 3 vs 4, 5: 5 vs 4, 7: 5 vs 4, 8: 3 vs 4, 10: 3 vs 4, 12: 5 vs 4, 15: 5 vs 4, 16: 3 vs 4 |
| buffalo-dunes | Buffalo Dunes Golf Course (Garden City) | high | 72/72 | 61 | fits the card numbered 9 holes on (nines swapped); par 1: 5 vs 4, 3: 4 vs 3, 4: 3 vs 5, 5: 5 vs 4, 7: 4 vs 5, 10: 4 vs 5, 13: 5 vs 4, 14: 4 vs 5, 16: 5 vs 4; fits another hole: 1→7, 3→2, 5→7, 7→5, 8→17, 9→2, 10→18, 11→1, 13→14, 14→1, 15→1, 16→7; length (13 off) 4: 199 vs 534, 13: 520 vs 265, 16: 563 vs 313, 3: 391 vs 184 |
| cabot-citrus-farms-2 | Cabot Citrus Farms The Roost Course (Brooksville) | high | 72/72 | 44 | par 5: 5 vs 4, 9: 4 vs 5, 10: 5 vs 4, 11: 4 vs 5, 13: 3 vs 4, 14: 4 vs 3, 16: 3 vs 5, 17: 4 vs 3, 18: 5 vs 4; fits another hole: 8→14, 9→5, 10→3, 11→7, 12→10, 13→8, 14→7, 16→8; length (10 off) 16: 234 vs 510, 13: 238 vs 478, 14: 404 vs 165, 10: 604 vs 371 |
| northern-pines-golf-club | Northern Pines Golf Club (Kalispell) | high | 72/83 | 18 | par 1: 4 vs 5, 2: 4 vs 5, 3: 4 vs 5, 4: 3 vs 5, 6: 3 vs 5, 7: 4 vs 5, 9: 4 vs 5, 11: 4 vs 5, 12: 4 vs 5 |
| scottsdale-national-golf-club | Scottsdale National Golf Club The Other Course (Scottsdale) | medium | 73/172 | 21 | 18 holes vs 43; par 1: 5 vs 4, 2: 3 vs 4, 5: 5 vs 4, 6: 3 vs 4, 10: 5 vs 4, 12: 3 vs 4, 15: 5 vs 4, 16: 3 vs 4, 18: 5 vs 4 |
| windance-country-club | Windance Country Club (Gulfport) | high | 73/84 | 20 | par 1: 4 vs 5, 2: 4 vs 5, 4: 3 vs 5, 5: 4 vs 5, 6: 4 vs 5, 8: 3 vs 5, 9: 4 vs 5, 10: 4 vs 5, 11: 4 vs 5; length (2 off) 18: 379 vs 423, 13: 418 vs 379 |
| bayville-golf-club | Bayville Golf Club (Virginia Beach) | high | 72/104 | 19 | 18 holes vs 26; par 2: 3 vs 4, 4: 5 vs 4, 5: 3 vs 4, 6: 5 vs 4, 13: 3 vs 4, 15: 5 vs 4, 16: 3 vs 4, 18: 5 vs 4 |
| pinehurst-no-2 | Pinehurst Resort Country Club No 2 (Pinehurst) | medium | 72/72 | 40 | par 4: 3 vs 4, 5: 4 vs 5, 6: 4 vs 3, 7: 5 vs 4, 11: 3 vs 4, 16: 4 vs 5, 17: 4 vs 3, 18: 5 vs 4; fits another hole: 3→1, 4→6, 5→2, 6→4, 7→16, 16→1, 18→10; length (10 off) 17: 506 vs 185, 4: 206 vs 474, 6: 470 vs 203, 11: 229 vs 455 |
| rtj-grand-national-golf | RTJ Grand National Golf (Opelika) | high | 72/132 | 19 | 18 holes vs 33; par 3: 3 vs 4, 4: 5 vs 4, 7: 5 vs 4, 8: 3 vs 4, 12: 5 vs 4, 14: 5 vs 4, 15: 3 vs 4, 17: 3 vs 4 |
| rtj-grand-national-golf-2 | RTJ Grand National Golf (Opelika) | high | 72/132 | 19 | 18 holes vs 33; par 2: 5 vs 4, 3: 3 vs 4, 6: 5 vs 4, 9: 3 vs 4, 11: 3 vs 4, 12: 5 vs 4, 15: 5 vs 4, 16: 3 vs 4 |
| the-ledgend | The Ledgend (Aurora) | high | 72/84 | 19 | 18 holes vs 21; par 2: 3 vs 4, 3: 5 vs 4, 6: 3 vs 4, 9: 5 vs 4, 11: 3 vs 4, 14: 5 vs 4, 16: 5 vs 4, 17: 3 vs 4 |
| the-idaho-club | The Idaho Club (Sandpoint) | high | 71/81 | 22 | par 1: 4 vs 5, 2: 3 vs 5, 3: 4 vs 5, 4: 3 vs 5, 6: 4 vs 5, 7: 3 vs 5, 8: 4 vs 5; fits another hole: 17→13; length (6 off) 18: 466 vs 352, 11: 479 vs 380, 17: 415 vs 356, 15: 446 vs 392 |
| ocean-course-at-hokuala | The Ocean Course At Hokuala (Lihue) | high | 72/80 | 12 | par 1: 4 vs 5, 3: 4 vs 5, 5: 3 vs 5, 7: 4 vs 5, 8: 3 vs 5, 9: 4 vs 5 |
| quail-hollow-club | Quail Hollow Golf Club (Charlotte) | medium | 71/98 | 15 | 18 holes vs 25; par 2: 4 vs 3, 6: 3 vs 4, 10: 5 vs 4, 13: 3 vs 4, 15: 5 vs 3, 16: 4 vs 5 |
| souris-valley-golf-course | Souris Valley Golf Course (Minot) | high | 65/104 | 27 | 18 holes vs 26; par 1: 3 vs 4, 2: 3 vs 5, 3: 3 vs 4, 11: 4 vs 5, 15: 4 vs 5, 16: 3 vs 4; fits another hole: 11→18, 15→18; length (8 off) 2: 108 vs 519, 1: 103 vs 394, 3: 106 vs 325, 15: 405 vs 507 |
| wilmington-country-club | South At Wilmington Country Club (Wilmington) | high | 71/71 | 28 | par 2: 3 vs 4, 4: 4 vs 3, 12: 5 vs 4, 15: 3 vs 4, 16: 4 vs 5, 17: 4 vs 3; fits another hole: 2→17, 4→15, 12→3, 15→17, 17→12; length (6 off) 16: 363 vs 647, 4: 402 vs 166, 12: 632 vs 417, 2: 216 vs 428 |
| gamble-sands-golf-course | Gamble Sands Golf Course (Rocky Butte) | medium | 72/72 | 17 | par 5: 5 vs 4, 11: 5 vs 4, 13: 4 vs 5, 14: 3 vs 4; fits another hole: 1→5, 6→16; length (5 off) 14: 337 vs 457, 1: 509 vs 421, 18: 628 vs 561, 12: 269 vs 322 |
| medinah-country-club | Medinah Country Club (Medinah) | high | 72/72 | 25 | par 8: 3 vs 4, 11: 4 vs 3, 14: 5 vs 4, 18: 4 vs 5; fits another hole: 11→3, 13→2, 14→7, 15→8, 16→4; length (7 off) 11: 431 vs 209, 8: 195 vs 373, 14: 609 vs 455, 15: 369 vs 514 |
| snake-river-sporting-club | Snake River Golf Course (Jackson) | high | 75/72 | 11 | par 3: 5 vs 4, 10: 5 vs 4, 14: 5 vs 4; fits another hole: 13→5; length (3 off) 7: 518 vs 592, 13: 384 vs 455, 11: 564 vs 635 |
| speidel-palmer-golf-course | Speidel Palmer Golf Course (Wheeling) | high | 70/71 | 7 | par 5: 4 vs 3, 8: 4 vs 5, 11: 4 vs 5; length (1 off) 15: 241 vs 273 |
| bully-pulpit-golf-course | Bully Pulpit Golf Course (Medora) | high | 72/72 | 5 | par 5: 3 vs 5, 6: 5 vs 3; length (1 off) 3: 403 vs 453 |
| cabot-citrus-farms | Cabot Citrus Farms Karoo Course (Brooksville) | medium | 70/72 | 10 | par 4: 4 vs 5, 17: 4 vs 5; fits another hole: 17→15; length (4 off) 3: 172 vs 292, 17: 399 vs 500, 1: 425 vs 475, 15: 345 vs 388 |
| coral-canyon-golf-course | Coral Canyon Golf Course (Washington) | high | 72/72 | 7 | par 10: 5 vs 4, 16: 4 vs 5; fits another hole: 15→2; length (1 off) 15: 157 vs 114 |
| crooked-stick-golf-club | Crooked Stick Golf Club (Carmel) | high | 74/72 | 6 | par 14: 5 vs 4, 16: 5 vs 4; length (2 off) 2: 382 vs 434, 8: 395 vs 446 |
| east-lake-golf-club | East Lake Golf Club (Atlanta) | high | 70/72 | 7 | par 1: 4 vs 5, 14: 4 vs 5; fits another hole: 16→7; length (1 off) 16: 454 vs 404 |
| fields-ranch-east-course | Fields Ranch - East Course (Frisco) | high | 72/72 | 12 | par 6: 5 vs 4, 18: 4 vs 5; fits another hole: 16→9; length (6 off) 16: 472 vs 544, 14: 531 vs 600, 7: 282 vs 345, 11: 364 vs 413 |
| grand-bear | The Grand Bear Golf Course (Saucier) | high | 72/72 | 11 | par 3: 4 vs 3, 4: 3 vs 4; fits another hole: 3→13, 4→14; length (3 off) 4: 200 vs 371, 3: 350 vs 211, 12: 410 vs 458 |
| monterey-peninsula-country-club-shore-course | Monterey Peninsula Country Club - Shore Course (Del Monte Forest) | medium | 72/80 | 7 | 18 holes vs 20; par 1: 4 vs 5, 2: 5 vs 4 |
| oklahoma-city-golf-country-club | Oklahoma City Golf Country Club (Oklahoma City) | high | 69/71 | 8 | par 8: 3 vs 4, 16: 4 vs 5; fits another hole: 7→10; length (2 off) 7: 404 vs 460, 8: 286 vs 330 |
| old-elm-club | Old Elm Club (Highland Park) | high | 73/77 | 11 | 18 holes vs 19; par 4: 4 vs 5, 5: 5 vs 4; fits another hole: 12→9; length (2 off) 12: 279 vs 329, 8: 432 vs 387 |
| shooting-star | Shooting Star Of Jackson Hole (Teton Village) | high | 72/72 | 22 | par 11: 4 vs 5, 12: 5 vs 4; fits another hole: 8→1, 14→8, 16→4; length (12 off) 16: 378 vs 470, 14: 441 vs 523, 9: 467 vs 545, 3: 519 vs 594 |
| the-plantation-course | Kapalua Resort The Plantation Course (Kapalua) | high | 73/73 | 10 | par 7: 5 vs 4, 12: 3 vs 4; fits another hole: 8→11; length (4 off) 18: 593 vs 677, 17: 492 vs 550, 12: 366 vs 424, 8: 168 vs 199 |
| the-reserve-at-moonlight-basin | The Reserve At Moonlight Basin Golf Club (Big Sky) | high | 74/72 | 4 | par 1: 5 vs 4, 4: 5 vs 4 |
| the-ridgewood-country-club | West East At Ridgewood Country Club The (Paramus) | medium | 71/71 | 11 | par 11: 3 vs 4, 12: 4 vs 3; length (7 off) 8: 567 vs 400, 10: 535 vs 369, 9: 510 vs 377, 11: 261 vs 381 |
| atlanta-athletic-club | Atlanta Athletic Club Highlands Course (Johns Creek) | high | 73/72 | 3 | par 3: 5 vs 4; length (1 off) 15: 230 vs 260 |
| baywood-greens-golf-course | Baywood Greens (Millsboro) | high | 69/72 | 5 | par 10: 1 vs 4; fits another hole: 14→2; length (1 off) 14: 357 vs 425 |
| bidermann-golf-course | Bidermann Golf Club (Wilmington) | high | 71/72 | 6 | par 2: 4 vs 5; fits another hole: 6→2; length (2 off) 6: 465 vs 538, 8: 153 vs 208 |
| breakfast-hill-golf-club | Breakfast Hill Golf Club (Greenland) | high | 72/71 | 3 | par 11: 5 vs 4; length (1 off) 14: 128 vs 174 |
| brookside-country-club | Brookside Country Club (Canton) | high | 72/71 | 8 | par 1: 5 vs 4; fits another hole: 8→13, 14→12; length (2 off) 14: 214 vs 150, 8: 393 vs 451 |
| bulle-rock-golf-club | Bulle Rock Golf Club (Havre de Grace) | high | 71/72 | 6 | par 8: 4 vs 5; length (4 off) 18: 432 vs 485, 13: 527 vs 476, 16: 378 vs 425, 4: 375 vs 417 |
| canterbury-golf-club | Canterbury Golf Club (Beachwood) | high | 73/72 | 6 | par 18: 5 vs 4; fits another hole: 7→3; length (2 off) 16: 576 vs 666, 4: 440 vs 490 |
| country-club-of-birmingham-2 | Country Club of Birmingham (Mountain Brook) | high | 71/70 | 12 | par 14: 5 vs 4; fits another hole: 4→5, 6→11; length (6 off) 11: 558 vs 502, 4: 427 vs 374, 13: 202 vs 149, 6: 482 vs 429 |
| country-club-of-fairfield | Country Club Of Fairfield (Fairfield) | high | 69/70 | 2 | par 3: 3 vs 4 |
| crystal-downs-country-club | Crystal Downs Country Club (Lake Township) | high | 71/70 | 2 | par 2: 5 vs 4 |
| eastward-ho-country-club | Eastward Ho Club (Chatham) | high | 70/71 | 7 | par 11: 4 vs 5; fits another hole: 6→16; length (3 off) 18: 466 vs 546, 6: 446 vs 510, 15: 145 vs 187 |
| edgewood-tahoe-golf-course | Edgewood Tahoe Golf Course (Stateline) | high | 73/72 | 6 | par 17: 4 vs 3; fits another hole: 15→11; length (2 off) 12: 154 vs 214, 15: 402 vs 462 |
| finkbine-golf-course | Finkbine Golf Course (Iowa City) | high | 71/72 | 2 | par 3: 3 vs 4 |
| fishers-island-club | Fishers Island Golf Country Club (Fishers Island) | high | 71/72 | 2 | par 18: 4 vs 5 |
| gold-mountain-golf-course-2 | The Cascade At Gold Mountain Golf Course (Bremerton) | high | 71/72 | 9 | par 1: 4 vs 5; fits another hole: 6→11, 15→18; length (3 off) 15: 527 vs 617, 6: 395 vs 470, 3: 220 vs 187 |
| inverness-club | Inverness Club (Toledo) | high | 86/71 | 5 | par 12: 18 vs 3; length (3 off) 9: 413 vs 464, 16: 405 vs 451, 18: 349 vs 395 |
| jay-peak-resort-golf-course | Jay Peak Golf Course (North Troy) | high | 71/72 | 2 | par 16: 4 vs 5 |
| kearney-hill-golf-links | Kearney Hill Golf Links (Lexington) | high | 73/72 | 4 | par 9: 5 vs 4; length (2 off) 16: 373 vs 415, 2: 156 vs 195 |
| manchester-country-club | Manchester Country Club (Bedford) | high | 70/71 | 11 | par 2: 4 vs 5; fits another hole: 2→12, 3→16, 4→6; length (3 off) 2: 440 vs 501, 4: 365 vs 419, 3: 218 vs 250 |
| meadow-brook | Meadow Brook Golf Club (Wyoming) | high | 71/72 | 5 | par 2: 4 vs 5; fits another hole: 17→6; length (1 off) 17: 170 vs 205 |
| nashua-country-club | Nashua Country Club (Nashua) | high | 72/71 | 3 | par 14: 4 vs 3; length (1 off) 3: 302 vs 388 |
| newport-national-golf-club | Newport National Golf Club (Middletown) | high | 71/72 | 2 | par 1: 4 vs 5 |
| oak-hill-country-club-east-course | East At Oak Hill Country Club (Rochester) | high | 70/71 | 4 | par 17: 4 vs 5; fits another hole: 15→5 |
| oak-tree-national | Oak Tree National Golf Club (Edmond) | high | 72/71 | 2 | par 18: 5 vs 4 |
| olympic-club-lake-course | The Olympic Club Lake Course (San Francisco) | high | 70/71 | 2 | par 17: 4 vs 5 |
| pi-on-hills-golf-course | Pinon Hills Golf Course (Farmington) | high | 71/72 | 2 | par 2: 3 vs 4 |
| primland-golf-resort | The Highland Course At Primland Resort (Meadows of Dan) | high | 71/72 | 2 | par 3: 4 vs 5 |
| rehoboth-beach-country-club | Rehoboth Beach Country Club (Rehoboth Beach) | high | 73/72 | 2 | par 16: 5 vs 4 |
| samoset-golf-course | Samoset Resort (Rockport) | high | 70/71 | 2 | par 18: 4 vs 5 |
| settler-s-bay-golf-course | Settlers Bay (Wasilla) | high | 70/71 | 16 | par 10: 4 vs 5; fits another hole: 5→16, 7→6, 12→4, 13→9; length (6 off) 7: 547 vs 630, 13: 389 vs 443, 14: 276 vs 329, 12: 291 vs 338 |
| shell-landing | Shell Landing Golf Club (Gautier) | high | 71/72 | 9 | par 7: 4 vs 5; length (7 off) 9: 287 vs 398, 5: 314 vs 418, 3: 467 vs 555, 10: 321 vs 394 |
| shinnecock-hills-golf-club | Shinnecock Hills Golf Course (Southampton) | high | 71/70 | 13 | par 12: 5 vs 4; fits another hole: 4→3, 8→6, 18→3; length (5 off) 4: 487 vs 409, 18: 484 vs 426, 8: 449 vs 394, 9: 483 vs 435 |
| shoreacres | Shoreacres (Lake Bluff) | high | 70/71 | 14 | par 1: 4 vs 5; fits another hole: 8→14, 15→1, 16→10; length (6 off) 7: 487 vs 415, 15: 530 vs 463, 16: 460 vs 409, 5: 490 vs 441 |
| southern-highlands-golf-club | Southern Highlands Golf Course (Las Vegas) | high | 71/72 | 5 | par 13: 4 vs 5; fits another hole: 11→1; length (1 off) 11: 420 vs 500 |
| streamsong-resort-red-and-blue-courses | Streamsong Resort - Red and Blue Courses (Fort Green) | high | 73/148 | 6 | 18 holes vs 37; par 15: 5 vs 4; length (1 off) 8: 101 vs 151 |
| the-cascades | The Cascades (Hot Springs) | high | 70/75 | 6 | 18 holes vs 19; par 12: 4 vs 5; length (1 off) 12: 437 vs 496 |
| the-classic-at-madden-s | The Classic at Madden's (East Gull Lake) | high | 71/72 | 2 | par 10: 4 vs 5 |
| the-country-club-ma | Main At Country Club The (Chestnut Hill) | high | 70/71 | 5 | par 2: 3 vs 4; fits another hole: 15→3; length (1 off) 15: 508 vs 430 |
| the-greenbrier-the-old-white-tpc | The Greenbrier - The Old White TPC (White Sulphur Springs) | medium | 69/70 | 3 | par 17: 4 vs 5; length (1 off) 7: 434 vs 390 |
| the-kittansett-club | The Kittansett Club (Marion) | high | 70/71 | 2 | par 18: 4 vs 5 |
| the-members-club-at-aldarra | The Members Club At Aldarra (Fall City) | high | 70/71 | 2 | par 11: 4 vs 5 |
| the-national-golf-club | National Golf Club Of Kansas City (Parkville) | high | 71/72 | 2 | par 1: 3 vs 4 |
| tumble-creek-golf-course | Tumble Creek At Suncadia (Roslyn) | high | 71/72 | 5 | par 18: 4 vs 5; fits another hole: 10→3; length (1 off) 10: 369 vs 432 |
| valhalla-golf-club | Valhalla Golf Club (Louisville) | high | 73/72 | 7 | par 11: 4 vs 3; fits another hole: 5→12; length (3 off) 7: 587 vs 505, 16: 512 vs 440, 5: 457 vs 405 |
| winged-foot-golf-club | West At Winged Foot Golf Club (Mamaroneck) | high | 71/72 | 2 | par 16: 4 vs 5 |
| wolf-creek-golf-club | Wolf Creek Golf Club (Mesquite) | high | 73/72 | 9 | par 14: 5 vs 4; fits another hole: 6→4, 9→18; length (3 off) 9: 306 vs 390, 12: 643 vs 560, 6: 379 vs 447 |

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
| blackwolf-run | Riverdale Country Club (Sheboygan) | medium | 72/70 | 53 | par 1: 5 vs 4, 2: 4 vs 3, 4: 3 vs 4, 5: 4 vs 3, 7: 4 vs 5, 8: 5 vs 3, 10: 3 vs 4, 11: 5 vs 3, 13: 3 vs 4, 15: 4 vs 5, 16: 5 vs 3, 17: 3 vs 5; fits another hole: 2→6, 5→12, 7→12, 8→17, 9→14, 15→6, 17→2; length (15 off) 11: 601 vs 142, 16: 600 vs 181, 8: 519 vs 134, 17: 167 vs 506 |
| colonial-country-club | Colonial Country Club (Fort Worth) | high | 70/58 | 20 | par 1: 5 vs 3, 2: 4 vs 3, 3: 4 vs 3, 5: 4 vs 3, 6: 4 vs 3, 11: 5 vs 3, 12: 4 vs 3, 14: 4 vs 3, 15: 4 vs 3, 17: 4 vs 3 |
| country-club-of-birmingham | Country Club of Birmingham (Mountain Brook) | high | 71/70 | 39 | par 3: 4 vs 3, 4: 5 vs 4, 5: 3 vs 4, 6: 4 vs 5, 7: 4 vs 3, 8: 3 vs 4, 10: 5 vs 4, 11: 3 vs 5, 15: 5 vs 3; fits another hole: 3→5, 10→11, 12→10; length (15 off) 15: 579 vs 162, 11: 176 vs 502, 7: 485 vs 164, 3: 430 vs 160 |
| country-club-of-sioux-falls | Country Club of Sioux Falls (Sioux Falls) | high | 72/135 | 35 | 18 holes vs 36; par 1: 4 vs 3, 2: 4 vs 3, 3: 4 vs 3, 4: 5 vs 3, 5: 4 vs 3, 7: 4 vs 3, 8: 4 vs 3, 9: 4 vs 3, 11: 5 vs 4, 12: 3 vs 4, 15: 5 vs 4, 17: 3 vs 4; length (8 off) 4: 528 vs 123, 1: 424 vs 98, 8: 390 vs 112, 3: 419 vs 156 |
| dismal-river-club | Dismal River Club (Mullen) | high | 71/72 | 46 | par 1: 5 vs 4, 4: 4 vs 5, 8: 5 vs 4, 9: 4 vs 5, 10: 5 vs 3, 11: 3 vs 4, 12: 4 vs 5, 15: 4 vs 3, 16: 3 vs 4, 18: 4 vs 5; fits another hole: 2→16, 9→6, 12→1, 13→2, 14→11, 15→8; length (14 off) 10: 540 vs 190, 9: 344 vs 618, 11: 169 vs 443, 16: 168 vs 430 |
| forest-dunes-golf-resort | Forest Dunes Golf Resort (South Branch Township) | high | 70/72 | 68 | par 2: 3 vs 4, 3: 4 vs 3, 5: 3 vs 5, 6: 5 vs 4, 7: 4 vs 5, 8: 3 vs 4, 9: 4 vs 3, 10: 5 vs 4, 11: 4 vs 3, 13: 3 vs 4, 15: 3 vs 5, 16: 4 vs 3, 17: 5 vs 4, 18: 4 vs 5; fits another hole: 1→14, 2→11, 3→1, 5→11, 6→18, 10→5, 11→12, 13→16, 15→16, 16→2, 17→7, 18→13; length (16 off) 5: 187 vs 605, 15: 224 vs 563, 8: 142 vs 443, 9: 495 vs 203 |
| forest-dunes-the-loop-course | Forest Dunes Golf Resort (South Branch Township) | high | 70/72 | 68 | par 2: 3 vs 4, 3: 4 vs 3, 5: 3 vs 5, 6: 5 vs 4, 7: 4 vs 5, 8: 3 vs 4, 9: 4 vs 3, 10: 5 vs 4, 11: 4 vs 3, 13: 3 vs 4, 15: 3 vs 5, 16: 4 vs 3, 17: 5 vs 4, 18: 4 vs 5; fits another hole: 1→14, 2→11, 3→1, 5→11, 6→18, 10→5, 11→12, 13→16, 15→16, 16→2, 17→7, 18→13; length (16 off) 5: 187 vs 605, 15: 224 vs 563, 8: 142 vs 443, 9: 495 vs 203 |
| golf-courses-of-lawsonia-2 | Golf Courses of Lawsonia (Town of Brooklyn) | high | 72/72 | 57 | par 1: 5 vs 4, 3: 3 vs 4, 4: 4 vs 3, 5: 4 vs 5, 6: 3 vs 4, 7: 5 vs 3, 9: 4 vs 5, 10: 4 vs 3, 12: 4 vs 3, 13: 3 vs 5, 14: 4 vs 3, 16: 3 vs 4; fits another hole: 2→8, 3→7, 4→17, 6→7, 7→5, 9→15, 12→8, 13→12, 14→2; length (15 off) 13: 189 vs 585, 7: 499 vs 159, 6: 156 vs 446, 16: 169 vs 456 |
| hurstbourne-country-club | Hurstbourne Country Club (Hurstbourne) | high | 72/110 | 29 | 18 holes vs 29; par 1: 5 vs 4, 2: 4 vs 3, 6: 4 vs 3, 7: 4 vs 3, 9: 5 vs 3, 10: 5 vs 4, 15: 3 vs 4, 16: 5 vs 4, 18: 3 vs 4; length (8 off) 9: 479 vs 115, 2: 485 vs 130, 7: 453 vs 123, 1: 520 vs 235 |
| jackson-hole-golf-tennis-club | Jackson Hole Golf Tennis Club (Jackson) | high | 74/82 | 20 | par 1: 4 vs 5, 3: 3 vs 5, 4: 4 vs 5, 5: 4 vs 5, 6: 3 vs 5, 7: 4 vs 5, 9: 4 vs 5, 10: 4 vs 5, 14: 5 vs 4, 15: 5 vs 4 |
| mammoth-dunes | Sand Valley Golf Resort (Town of Rome) | high | 73/238 | 48 | 18 holes vs 64; par 1: 4 vs 3, 2: 4 vs 3, 3: 5 vs 3, 5: 4 vs 3, 6: 4 vs 3, 7: 5 vs 3, 9: 4 vs 3, 10: 4 vs 3, 11: 5 vs 3, 12: 4 vs 3, 14: 4 vs 3, 15: 5 vs 3, 17: 4 vs 3, 18: 5 vs 3; fits another hole: 8→3; length (15 off) 4: 200 vs 590, 3: 529 vs 212, 5: 461 vs 171, 13: 161 vs 421 |
| mammoth-dunes-2 | Sand Valley Golf Resort (Town of Rome) | high | 72/238 | 29 | 18 holes vs 64; par 1: 4 vs 3, 2: 4 vs 3, 4: 5 vs 3, 6: 4 vs 3, 7: 5 vs 3, 9: 4 vs 3, 10: 5 vs 3, 11: 4 vs 3, 12: 5 vs 3, 13: 4 vs 3, 15: 4 vs 3, 16: 4 vs 3, 18: 5 vs 3 |
| mammoth-dunes-3 | Sand Valley Golf Resort (Town of Rome) | high | 68/238 | 48 | 18 holes vs 64; par 1: 4 vs 3, 2: 4 vs 3, 3: 4 vs 3, 4: 4 vs 3, 6: 4 vs 3, 9: 4 vs 3, 10: 4 vs 3, 11: 5 vs 3, 12: 4 vs 3, 14: 4 vs 3, 16: 4 vs 3, 17: 4 vs 3, 18: 4 vs 3; fits another hole: 8→17, 13→5; length (15 off) 7: 157 vs 561, 13: 167 vs 421, 3: 465 vs 212, 15: 198 vs 424 |
| medinah-country-club-2 | Medinah Country Club (Medinah) | high | 71/72 | 60 | par 1: 5 vs 4, 2: 4 vs 3, 5: 3 vs 5, 7: 3 vs 5, 9: 5 vs 4, 10: 4 vs 5, 11: 4 vs 3, 13: 4 vs 3, 15: 3 vs 4, 17: 5 vs 3, 18: 3 vs 5; fits another hole: 1→5, 2→16, 7→11, 8→14, 9→7, 10→8, 11→16, 12→1, 14→8, 17→7, 18→11; length (16 off) 7: 206 vs 582, 15: 145 vs 514, 17: 560 vs 217, 5: 165 vs 505 |
| medinah-country-club-3 | Medinah Country Club (Medinah) | high | 71/72 | 54 | par 2: 4 vs 3, 4: 5 vs 4, 5: 4 vs 5, 6: 3 vs 4, 7: 4 vs 5, 8: 3 vs 4, 10: 4 vs 5, 11: 4 vs 3, 12: 3 vs 4, 13: 4 vs 3, 15: 3 vs 4, 16: 5 vs 4, 17: 4 vs 3; fits another hole: 7→16, 10→16, 11→16, 15→13, 16→7, 17→1; length (16 off) 12: 137 vs 510, 15: 147 vs 514, 6: 184 vs 476, 10: 399 vs 646 |
| newport-country-club | Newport Country Club (Newport) | high | 71/88 | 27 | 18 holes vs 23; par 2: 4 vs 3, 4: 3 vs 4, 6: 4 vs 3, 7: 5 vs 4, 9: 4 vs 3, 10: 5 vs 4, 12: 5 vs 4, 13: 3 vs 4, 14: 3 vs 4; length (6 off) 7: 587 vs 205, 6: 421 vs 95, 9: 465 vs 180, 2: 412 vs 150 |
| ohoopee-match-club | Ohoopee Match Club (Cobbtown) | high | 72/69 | 47 | par 2: 5 vs 4, 4: 4 vs 3, 5: 3 vs 4, 8: 3 vs 4, 9: 4 vs 3, 10: 4 vs 3, 11: 5 vs 4, 13: 3 vs 4, 14: 4 vs 3; fits another hole: 4→8, 5→10, 9→8, 14→11, 16→4, 17→2; length (17 off) 10: 454 vs 175, 11: 548 vs 298, 4: 342 vs 141, 2: 554 vs 375 |
| old-warson-country-club | Old Warson Country Club (Ladue) | high | 71/71 | 60 | par 1: 4 vs 5, 3: 3 vs 4, 4: 4 vs 3, 5: 4 vs 5, 6: 5 vs 3, 7: 3 vs 4, 12: 5 vs 3, 13: 3 vs 4, 16: 5 vs 3, 17: 3 vs 5; fits another hole: 1→8, 4→8, 5→11, 6→17, 8→3, 9→8, 10→11, 13→12, 15→3, 16→5, 17→6, 18→3; length (16 off) 16: 555 vs 130, 12: 594 vs 177, 17: 223 vs 538, 6: 528 vs 222 |
| olympia-fields-country-club-2 | Olympia Fields Country Club (Olympia Fields) | high | 72/70 | 58 | par 1: 4 vs 5, 5: 3 vs 4, 6: 5 vs 3, 7: 3 vs 4, 8: 4 vs 3, 9: 5 vs 4, 10: 5 vs 4, 12: 3 vs 4, 13: 4 vs 3, 14: 3 vs 4, 15: 4 vs 5, 16: 4 vs 3, 18: 5 vs 4; fits another hole: 1→5, 4→9, 5→6, 8→12, 9→15, 12→16, 13→11, 14→13, 15→10; length (14 off) 6: 544 vs 187, 14: 160 vs 450, 5: 183 vs 417, 13: 396 vs 168 |
| pete-dye-course | Pete Dye Course (West Baden Springs) | high | 72/72 | 37 | par 2: 4 vs 5, 3: 5 vs 4, 4: 3 vs 4, 6: 4 vs 3, 9: 4 vs 5, 14: 5 vs 4, 15: 4 vs 5, 18: 5 vs 4; fits another hole: 2→10, 13→16, 14→7, 15→14; length (13 off) 6: 505 vs 191, 3: 636 vs 358, 18: 648 vs 380, 14: 573 vs 377 |
| pinehurst-no-4 | Pinehurst Resort Country Club No 4 (Pinehurst) | high | 72/72 | 57 | par 2: 4 vs 5, 4: 4 vs 3, 5: 3 vs 4, 6: 4 vs 3, 7: 5 vs 4, 9: 4 vs 5, 10: 3 vs 4, 11: 5 vs 3, 12: 3 vs 4, 13: 4 vs 5, 15: 5 vs 4, 17: 4 vs 5, 18: 5 vs 4; fits another hole: 5→4, 7→2, 8→16, 9→15, 10→6, 13→7, 14→4, 15→13, 16→7; length (13 off) 5: 157 vs 489, 12: 203 vs 453, 11: 422 vs 174, 10: 218 vs 432 |
| sand-valley | Sand Valley Golf Resort (Town of Rome) | high | 72/238 | 49 | 18 holes vs 64; par 1: 4 vs 3, 2: 4 vs 3, 4: 5 vs 3, 5: 4 vs 3, 6: 5 vs 3, 7: 5 vs 3, 9: 4 vs 3, 10: 4 vs 3, 11: 4 vs 3, 12: 4 vs 3, 13: 4 vs 3, 15: 4 vs 3, 17: 5 vs 3, 18: 4 vs 3; fits another hole: 3→5, 8→17, 16→17; length (12 off) 17: 607 vs 236, 16: 231 vs 451, 5: 364 vs 171, 10: 405 vs 560 |
| shangri-la-golf-club | Shangri La Country Club Champions Course (Monkey Island) | medium | 72/108 | 46 | 18 holes vs 27; par 1: 4 vs 5, 2: 4 vs 3, 4: 5 vs 4, 5: 3 vs 4, 6: 4 vs 3, 7: 4 vs 5, 8: 3 vs 4, 9: 5 vs 4, 10: 5 vs 4, 11: 3 vs 4, 13: 3 vs 4, 16: 5 vs 4, 17: 3 vs 4, 18: 5 vs 4; fits another hole: 1→8, 3→5, 6→4, 8→2; length (7 off) 6: 494 vs 150, 8: 193 vs 429, 5: 210 vs 395, 2: 344 vs 191 |
| silvies-ranch | Silvies Ranch (Silvies) | high | 71/72 | 51 | par 2: 4 vs 3, 3: 4 vs 5, 4: 3 vs 4, 10: 3 vs 4, 12: 3 vs 4, 13: 5 vs 3, 15: 4 vs 3, 18: 4 vs 5; fits another hole: 2→1, 3→10, 11→10, 12→7, 13→5, 14→3, 15→17, 16→17, 17→16, 18→4; length (15 off) 13: 543 vs 140, 2: 415 vs 150, 12: 196 vs 445, 4: 128 vs 370 |
| the-country-club-of-virginia-james-river | The Country Club Of Virginia James River Course (Richmond) | high | 72/80 | 22 | par 1: 4 vs 5, 2: 4 vs 5, 3: 4 vs 5, 4: 3 vs 5, 5: 4 vs 5, 7: 4 vs 5, 8: 3 vs 5, 10: 4 vs 5, 11: 4 vs 5, 15: 4 vs 3, 16: 5 vs 3 |
| the-ledges | The Ledges (Huntsville) | high | 71/71 | 19 | fits another hole: 15→8; length (17 off) 7: 440 vs 285, 4: 596 vs 448, 16: 401 vs 278, 18: 457 vs 339 |
| the-park-west-palm | The Park West Palm (West Palm Beach) | high | 72/120 | 23 | 18 holes vs 30; par 1: 5 vs 4, 3: 3 vs 4, 5: 3 vs 4, 7: 3 vs 4, 9: 5 vs 4, 11: 3 vs 4, 14: 5 vs 4, 15: 5 vs 4, 17: 3 vs 4, 18: 5 vs 4 |
| the-prairie-club-2 | The Prairie Club (Valentine) | high | 73/47 | 44 | 18 holes vs 23; par 1: 4 vs 3, 2: 5 vs 3, 4: 4 vs 3, 5: 4 vs 3, 7: 5 vs 3, 8: 4 vs 3, 9: 4 vs 3, 10: 3 vs 0, 11: 5 vs 0, 12: 4 vs 0, 13: 4 vs 0, 14: 4 vs 0, 15: 5 vs 0, 16: 4 vs 0, 17: 3 vs 0, 18: 5 vs 0; length (9 off) 7: 609 vs 102, 2: 563 vs 114, 8: 476 vs 81, 1: 437 vs 57 |
| the-quarry | The Quarry (Aurora) | high | 72/80 | 54 | 18 holes vs 20; par 2: 5 vs 3, 4: 3 vs 4, 5: 5 vs 3, 7: 3 vs 5, 9: 4 vs 5, 10: 4 vs 5, 13: 4 vs 5, 14: 5 vs 3; fits another hole: 2→16, 5→13, 6→15, 7→5, 8→6, 9→12, 10→15, 12→6, 13→8, 14→13, 15→1; length (13 off) 7: 193 vs 613, 2: 570 vs 178, 5: 523 vs 199, 14: 517 vs 214 |
| tournament-club-of-iowa | Tournament Club of Iowa (Polk City) | high | 71/71 | 57 | par 3: 4 vs 3, 5: 4 vs 3, 6: 3 vs 4, 7: 3 vs 5, 8: 5 vs 4, 9: 4 vs 3, 12: 3 vs 4, 14: 3 vs 4, 15: 5 vs 3, 16: 4 vs 3, 17: 3 vs 5; fits another hole: 3→11, 7→9, 8→7, 9→11, 10→6, 11→14, 16→11, 17→9, 18→11; length (17 off) 17: 156 vs 637, 7: 155 vs 556, 6: 172 vs 480, 12: 141 vs 442 |
| victoria-national-golf-club | Victoria National Golf Club (Lamar) | high | 72/85 | 20 | par 1: 4 vs 5, 2: 4 vs 5, 4: 4 vs 5, 5: 3 vs 5, 6: 4 vs 5, 7: 3 vs 5, 8: 4 vs 5, 11: 3 vs 5, 12: 4 vs 5, 13: 4 vs 5 |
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

