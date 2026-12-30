# Mortan invisible floor strip: exact sources (2026-10-24)

**The supplied capture has collision over bare floor in front of the left pews**.
The source is **authored
`hcoll.dat` whole-cell blocking, not a displaced `.spt` footprint**. The inspected original constructs
these same bodies. No gameplay change has been made: removing them and asserting that this strip has
no blocking bodies would contradict the requested original behavior.

**Update (2026-10-24):** these blocks and the matching right-side strip are now removed under [OB-001](../original-bug-fixes.md). The report below records the
original behaviour before that decision; its statements that no fix is authorized are historical.

## Bare-floor strip

Map is `levels/stemple/TBOT.*`, width 256, height 128. Record indices are zero-based. Cells
**(43,28)..(43,31)** cover x=11008..11263, y=7168..8191 (inclusive original bounds). Each has:

- `TBOT.map` +0x2a feature mask **0**, +0x2c stale feature index **182**, height **1024**.
- `hcoll.dat[index]` **1**.
- `invis.dat[index*4..+3]` **00 00 00 00**.

| Cell | Map record offset | hcoll byte offset | invis record offset | Original inclusive rectangle |
|---|---|---|---|---|
| 43,28 | 0x62968 | 0x1c2b | 0x70ac | (11008,7168)..(11263,7423) |
| 43,29 | 0x66168 | 0x1d2b | 0x74ac | (11008,7424)..(11263,7679) |
| 43,30 | 0x69968 | 0x1e2b | 0x78ac | (11008,7680)..(11263,7935) |
| 43,31 | 0x6d168 | 0x1f2b | 0x7cac | (11008,7936)..(11263,8191) |

With the supplied save46 camera, the first rectangle's projected corners are approximately
(42,422), (94,389), (173,395), (126,429); the next two continue to (254,401)/(211,435) and
(336,407)/(299,442). This directly locates the identified floor outline. The fourth continues
rightward behind the foreground architecture, outside the narrow screen box in the request.
There is no visible feature in these cells; index 182 is ignored because the mask is zero.

The first visible pew starts in cell (44,28), `.spt` record **174**, offset **0x1b30**, shape **2**
(east strip), extents **128,128**, relative top **80**, face mask **0xf9**. Its collision is
x=11392..11519, y=7168..7423. The next cells down column 44 use records **176,178,180**.
Thus an actual **128-unit open floor gap**, x=11264..11391, separates the authored invisible
strip from the drawn pew. Neither collision nor geometry is shifted one row.

## Far-left wall and right pew outlines

[Per-body record inventory](mortan-collision-sources.csv) lists every terrain rectangle with an
actually sampled overlay edge/diagonal crossing the three requested screen boxes. It uses the exact
save46 eye/target, 1280x960 projection, 3000-unit overlay range, and 64-unit line subdivisions;
behind-camera segments are excluded. Boxes overlap, so some bodies have multiple group labels.
Offsets locate the beginning of each file record. The CSV's feature height is zero when no feature
is enabled; its extent 2 for hcoll is the rebuild's unused default, whereas the original carries
previous extents (irrelevant for whole-cell blocks).

- **Long far-left lines across the wall:** hcoll whole-cell blocks at **(43..51,26)**,
  with the top grid from **(46..51,25)** and **(47..51,24)**. All have mask 0, hcoll 1,
  disabled invis. Row 26 has height 1744; the next row drops to 1024 at the interior wall.
  The overlay samples that changing height and draws through geometry (`DepthStencilState.None`),
  producing the long slanted red edges across the wall. These are not secondary rectangles.
  Ordinary left pew outlines also enter the broad screen box: cells **(44,28..30)**,
  **(46,28..29)**, **(48,28)**. Foreground pillar cell **(41,32)**, `.spt` **301**,
  also crosses its bottom-right corner.
- **Right pew block:** east strips **(46,40..41)**, **(48,40..42)**,
  **(50,40..42)** enter the exact box. Their `.spt` records are respectively **184,192**;
  **186,194,202**; **188,196,204**. All extents are 128,128, top +80, base 1024,
  hcoll 0, invis disabled. Bounds are `(col*256+128,row*256)..(col*256+255,row*256+255)`.
  Foreground architecture overlaps that box too: **(41,38)** `.spt` **332**, shape 2,
  and **(41,39)** `.spt` **302**, shape 0, both top +608. The CSV separates these from pews.

None of these outlined bodies originates from **invis.dat, object .col, or doors**. Terrain outlines
are red; object outlines are yellow/cyan and doors magenta. The original and rebuild's `.spt`
rectangles are axis-aligned; no placement rotation/flip enters this path. Screen projection of
an edge on the exact feature boundary may sample the lower ground height (`HeightAt` uses strict
inside tests), which does not relocate its 2D blocking footprint.

## Original construction and the low-height hypothesis

References in the study: `src/game/0058f810_level_finish_load_and_init.c`, the corresponding ai files
in `src/ai/`:
`10003cc0_ai_grid_cell_store_three_layers.c` and `10003f20_ai_grid_cell_clear_occupant_flag_2000.c`.

1. **game 0x58f810:** enabled invis wins; otherwise nonzero feature mask selects `.spt` unless hcoll
   opens it; **zero feature mask plus nonzero hcoll selects shape 0**. This last branch constructs
   the bare-floor strip. `0x4c2a00` reads hcoll bytes directly; no inversion at file loading.
2. **ai 0x10003cc0:** shape mapping at **0x1007c0e0** is `9,1,2,3,4,8,5,6,7,0`.
   ExtentY is stored at grid +0x68 and ExtentX at +0x64. The rebuild does not swap the axes.
3. **ai 0x10031750 -> 0x10031690:** constructs each cell using those type/extents.
4. **ai 0x100313d0:** type 9 creates a whole-cell rectangle; type 2 creates the east strip.
   **0x10031530** only constructs second rectangles for types 5..8. None of the main suspect
   bodies uses those types, so secondary extents cannot explain them.
5. The subsequent low-height/hcoll pass calls **ai 0x10003f20**, clearing only **0x2000**
   (obstructs visibility) in object flags +0x58. It does not delete the body or clear movement
   collision. Both the 80-high pews and hcoll strip still block walking (movement.md A7/A7a).
