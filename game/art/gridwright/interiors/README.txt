GRIDWRIGHT ISOMETRIC INTERIORS  v1.0
====================================

A pixel art isometric interior kit on one exact grid: a 32 x 16 floor diamond, the same grid as Gridwright
Isometric Tiles. 278 pieces (24 of them animation frames) + 105 shadow sprites, each at
1x, 2x and 3x, as single PNGs named after what they are and on sheets, with one JSON (isometric.json) that gives
every sprite its footprint, anchor, facing and height. No baked shadows.

WHAT'S INSIDE
  floors          30   10 materials x 3 variants: oak boards, walnut boards, parquet, chequered
                       marble, terracotta, slate flags, white marble, red carpet, blue carpet,
                       bathroom tiles. Every floor repeats every tile, so any floor meets any other.
  walls           96   6 finishes (plaster, striped wallpaper with wainscot, wood planks, brick,
                       castle stone, white tiles) x 16 pieces: ne and nw walls, inner corner, end
                       post, doorway and window on each side (48 px tall); the same set as low
                       cut-away walls (16 px) without the windows; two mixed corners
  doors           16   a plank door and a panel door for each wall side, 4 frames from closed to
                       open (they fit the full-height doorways)
  living          30   sofa, armchair, bookshelf, TV stand, upright piano (4 rotations each), an
                       animated fireplace for each wall side (4 frames), side table, floor lamp (lit)
  bedroom         20   single bed, double bed, nightstand with lamp, wardrobe, dresser (4 rotations)
  kitchen         23   counter, counter with sink, stove, fridge, dining chair (4 rotations), dining
                       table (2 ways), round table
  bathroom        12   bathtub, toilet, wash basin (4 rotations)
  office          13   computer desk, office chair, filing cabinet (4 rotations), waste bin
  shop            19   shop counter with cash box, goods shelf, display table, tavern table with
                       benches (4 rotations), barrel, crate, stool
  decor           19   rugs (2 colours x 2 ways, round), painting, mirror, wall shelf, clock,
                       kitchen wall cabinet and curtains for each wall side, small and large plant
  shadows        105   one solid shadow sprite per piece of furniture (pieces of the same shape share
                       one)

FOLDERS
  PNG\1x\<category>\<name>.png     single sprites (also PNG\2x, PNG\3x)
  Sheets\<category>_<k>x.png        one sheet per category, with a JSON of every sprite's rectangle
  isometric.json                    every sprite: file, size, footprint, anchor, facing, height, wall side,
                                    frames, shadow
  Palettes\, Preview\

THE GRID AND HOW TO PLACE A SPRITE
  The floor diamond of one cell is 32 x 16 px. Cell (col, row) has its back corner at
      x = X0 + 16 * (col - row)        y = Y0 + 8 * (col + row)
  Draw a sprite at (x - anchor_x, y - anchor_y), with the anchor from isometric.json. Col runs to the lower
  right of the screen, row to the lower left. A piece bigger than one cell is placed by its back cell (the
  smallest col and row it covers). In an engine with an isometric grid, set the cell to 32 x 16 px and place each
  sprite by its anchor. Works with Gridwright Isometric Tiles (same grid; a block there is 16 px tall).

WALLS
  Walls stand on a cell's back edges, inside the cell: wall_<finish>_ne on the edge towards row - 1, _nw on the
  edge towards col - 1, _corner where both meet, _post for a wall that stops in the middle of a floor (put it on
  the cell whose back corner is the wall's end). A wall on a room's front edge is the ne or nw piece of the cell
  in front of it; use the _low (cut-away) pieces there so the room stays visible. Where a low wall meets a full
  one in a cell, use corner_ne_full (full ne + low nw) or corner_nw_full (full nw + low ne).
  _door is a doorway (36 px tall, 10 px wide at 1x), _window a window (sill at 20 px), _door_low a gap in a low
  wall. Every wall's pattern runs on from cell to cell and round corners.

DOORS
  door_<plank|panel>_<ne|nw>_f1 (closed) to _f4 (open 90 degrees, into the room) go on the same cell as a full
  _door wall piece, drawn right after it. Keep that cell free of furniture.

FURNITURE AND ROTATIONS
  <name>_sw and _se show the front (it faces row + 1 or col + 1), _ne and _nw the back. Every rotation is drawn
  on its own (not mirrored), so the light stays on the left. Pieces made to stand against a back wall have their
  back 0.14 of a cell from the cell's edge, clear of the wall. Wall decor (<name>_ne, <name>_nw) hangs on the wall
  of the same cell; curtains go on a window cell.

DRAW ORDER
  1. All floor tiles, 2. rugs, 3. shadow sprites, 4. back to front by col + row: on each cell its walls, then
  its door leaf and wall decor, then the furniture whose front cell it is. A piece that covers several cells is
  drawn before the walls and furniture of the cells just in front of it.

ANIMATION
  Doors _f1 to _f4 (play forward to open, backward to close), about 10 fps. Fireplace _f1 to _f4, about 8 fps.

SHADOWS
  <name>_shadow.png (named in isometric.json under "shadow") has the same anchor as its piece: draw it on the
  floor before the furniture, at about 35% opacity. The light comes from the left and above.

LICENCE (the full text is in LICENSE.txt)
  Use and modify in personal and commercial projects. No resale or redistribution of the assets.
  Credit appreciated, not required. Not for AI training or NFTs.

HOW IT WAS MADE
  Every piece is drawn by code: a small ray caster draws each wall, floor and piece of furniture from simple solids on
  the exact 2:1 grid, turns it to all four sides, lights it from the left and bands it onto 6-tone colour ramps. The
  rooms in Preview\ were put together from these same sprites. No third-party art.

QUESTIONS, BUGS, REQUESTS
  Ask in the Gridwright Discord: https://discord.gg/CmXcSgBQ6V Missing a room, a wall or a piece of furniture? Ask: the pack gets
  updates.

v1.0  first release

MORE GRIDWRIGHT
---------------
Every Gridwright pack in one bundle for $20: https://itch.io/s/207198
Need art made for your game? Order a custom pack: https://gridwright.store/custom
All Gridwright packs: https://gridwrightstudio.itch.io

Join the Gridwright Discord for new packs the day they come out, free assets, sales,
pack requests and help with these files:
https://discord.gg/CmXcSgBQ6V
