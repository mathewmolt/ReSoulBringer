# Level list and named points: `maps.dat`, `spos.dat`, `tele.dat`, `hexstone.dat`

## `data/maps.dat` (text)

One level per line, whitespace (tabs) separated: two-letter code, level directory, map file, default start
point name. `ER eriv east.map ER_allis_hut_out`. Reader: `Soulbringer.Formats.Level.MapsDat`.

## `tele.dat`, `spos.dat`, `hexstone.dat`  // was: map_load_tele_spos_hexstone (0x4a2700)

Same text record, three lines each (`"%d,%d,%f,%d,%d\n%s\n%s\n"`):
```
15360,3328,4.711890,256,256     x, y (world units), angle (radians), w, h
ER_ALLIS_HUT_OUT                name
m_ER_ALLIS_HUT_IN               message / target ("NULL" = none)
```
All three files are appended into one table in that order. Start points named in `maps.dat` are found
here (eriv: `ER_ALLIS_HUT_OUT` in tele.dat at (15360, 3328) = cell (60, 13), next to the docks).
Semantics of w/h (trigger rectangle size?), the angle convention (0 = ?) and message prefixes (`m_` move
inside the level, `t_` travel to another level's point, `p...` script positions) are inferred, not verified.

## Cross-check with the study's atlas

`sbtool dump level eriv --atlas <study>/build/atlas/atlas.json` lists the records and compares them with the atlas links from
`ER`: all 8 `tele.dat` records with an `m_`/`t_` message are links with the same point name and target (`m_` stays in the level,
`t_` leaves it), and the atlas world points lie in or next to the record's rectangle. The other tables of a level (objects, doors,
areas, cameras, ...) are in level-objects.md; the `tele/spos/hexstone` records are also in `LevelObjects` (`Tele`, `Spos`, `Hexstone`).
