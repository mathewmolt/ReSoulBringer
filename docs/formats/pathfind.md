# pathfind.tyy / pathfind.tyz (ai.dll path-finding data)

Per level (`levels/<level>/`). Loaded by `ai_pathfind_load_or_build_for_map` (ai 0x10003d30). Little-endian.
Units: map units (256 per cell; ai.dll's internal fixed point is x64, it reads `pos >> 6`). Code: `PathfindGraph`.

## pathfind.tyy (`ai_pathfind_grid_read` ai 0x10031260)

| order | field | size |
|---|---|---|
| 1 | i32 nIdx, nSeg, nRec, W, H (faith 505, 126, 88, 127, 127) | 20 |
| 2 | wall segments: u8 flags, u8 dir (16-way; only 0/2/4/6 seen), u16 x0, y0, x1, y1 | nSeg x 10 |
| 3 | corner records (map +0x2c): +0 key -1, +4..+0x17 runtime cache, +0x18 u8 face (0x10 = facing valid, low nibble the facing), +0x1a u16 x, +0x1c u16 y, +0x20 / +0x28 two i32 wall-edge vectors | nRec x 0x30 |
| 4 | segment index list | nIdx x u32 |
| 5 | per cell segment count (row-major, cell = cy*W + cx) | W*H x u32 |
| 6 | per cell first index into 4 | W*H x u32 |

A corner's vertex is pushed out by 0x44 along its facing (`ai_grid_pos_offset_by_facing` ai 0x10036480): facing 0
(-d,-d), 1 (+d,-d), 2 (+d,+d), 3 (-d,+d), 4 (0,-d), 5 (+d,0), 6 (0,+d), 7 (-d,0). Segments are widened by 0x43 (67,
the agent radius) at load.

## pathfind.tyz (`ai_load_object_indexed_data` ai 0x10033bd0; built by `ai_pathfind_build_vertex_edges` ai 0x10033680)

u32 N (vertices incl. scratch slots 0, 1), u32 E, E x u16 neighbour, E x u32 cost (rounded distance), then
4 x (N-1) u16 offsets: block b, vertex v in [2, N): edges `tbl[b*(N-1)+v-2] .. tbl[b*(N-1)+v-1]`. The blocks group
the edges by the corner-side pair (rd(v,u), rd(u,v)) = (2,1), (2,2), (1,1), (1,2) (`ai_get_relative_direction`
ai 0x10037f80); a block-0 edge's reverse is in block 3. Edges exist only where the line is clear of the padded walls.

Vertices: 0 and 1 scratch (1 = the walker's start), 2 .. 2+nRec-1 the .tyy corners in file order, 2+nRec .. N-1
object-footprint corners created at load by `ai_scan_cells_for_polygon_edges` (ai 0x10060600) from the level's
object polygons (**not decoded**: the rebuild drops their edges). Faith: N 274, E 3270; eriv: N 531, E 5974. All 58
levels' files are consumed exactly (test `PersonControlTests.PathfindGraphsParse`).
