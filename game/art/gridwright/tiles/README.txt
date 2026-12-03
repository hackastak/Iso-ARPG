GRIDWRIGHT ISOMETRIC TILES  v1.0
================================

A pixel art isometric map kit on one exact grid: a 32 x 16 ground diamond, blocks 16 px tall (32x32 sprites).
359 pieces (48 of them animation frames) + 58 shadow sprites, each at 1x, 2x and 3x, as
single PNGs named after what they are and on sheets, with one JSON (isometric.json) that gives every sprite its
footprint, anchor and height. No baked shadows.

WHAT'S INSIDE
  blocks          44   11 materials (grass, autumn grass, snow, dirt, tilled soil, sand, stone,
                       cobblestone, brick, wooden planks, dungeon stone): 3 full blocks + 1 half block each
  floors          33   flat 32x16 floor tiles, 3 per material, for flat maps
  ramps           56   ramps in 6 materials, up towards each of the 4 corners, a lower and an upper half
                       (a ramp climbs one block over two tiles, so its slope shows from every side), and
                       stone and wooden stairs in 4 directions
  liquids         26   water and lava as blocks and floors (4 frames each), waterfalls for a block's left
                       or right face (4 frames each), ice block and ice floor
  foam            16   shore foam for each side of a water tile (4 frames)
  paths           45   dirt path, cobblestone road and sand path: 15 corner pieces each, transparent
                       outside the road, laid on top of any block or floor
  fences          52   wooden fence, low stone wall and hedge: 16 joins each; a wooden gate in both
                       directions, open and closed
  nature          34   trees (large and small oak, autumn, blossom, snowy oak, pine, snowy pine, birch,
                       dead tree, palm), bushes (5), rocks (5), flowers (4), grass tufts, reeds,
                       mushrooms, stump, logs, lily pads, cactus
  crops            4   wheat, corn, pumpkins and cabbages, for a tile of tilled soil
  props           37   31 props with their frames: barrel, crate, crate stack, chests (closed,
                       open), sacks, sign, signpost, lamp posts (day, lit), campfire and brazier (4 frames
                       each), well, benches, table, stool, haystack, carts, tent, market stalls (2x1),
                       anvil, woodpile, bucket, scarecrow, tombstones, wooden bridges
  buildings       12   cottage, stone house, log cabin, woodcutter's shed, round tower and mine
                       entrance, each with its door facing left or right (rendered both ways, not
                       mirrored, so the light stays on the same side)
  shadows         58   one solid shadow sprite per tree, prop and building

FOLDERS
  PNG\1x\<category>\<name>.png     single sprites (also PNG\2x, PNG\3x)
  Sheets\<category>_<k>x.png        one sheet per category, with a JSON of every sprite's rectangle
  isometric.json                    every sprite: file, size, footprint, anchor, height, frames, joins, corners
  Palettes\, Preview\

THE GRID AND HOW TO PLACE A SPRITE
  The ground diamond of one cell is 32 x 16 px. Cell (col, row) at height h (px) has its back corner at
      x = X0 + 16 * (col - row)        y = Y0 + 8 * (col + row) - h
  Draw a sprite at (x - anchor_x, y - anchor_y), with the anchor from isometric.json. A full block is 16 px tall,
  so the block on top of it goes at h + 16. Overlays (paths, foam, waterfalls) use the same anchor as the tile they
  lie on. Col runs to the lower right of the screen, row to the lower left.
  In an engine with an isometric grid, set the cell to 32 x 16 px and place each sprite by its anchor. Pixel
  centres never fall on a diamond's edge, so neighbouring tiles share no pixel and leave no gap.

DRAW ORDER
  Back to front by col + row. On one cell: its blocks from the bottom up, then its overlays, then what stands on
  it. An object bigger than one cell (the buildings, the market stalls) counts as its front cell.

ROADS (PATHS)
  path_<kind>_NN.png: NN = the corners of the tile that are road: N = 1 (back), E = 2 (right), S = 4 (front),
  W = 8 (left). Mark the map's vertices that are road; each tile adds up its four corners. 15 pieces per kind
  (0 = no road).

FENCES, WALLS AND HEDGES
  fence_wood_NN, wall_stone_NN, hedge_NN: NN = the sides that join: NE = 1 (row - 1), SE = 2 (col + 1),
  SW = 4 (row + 1), NW = 8 (col - 1). Gates: gate_wood_nwse_* for a run along col, gate_wood_nesw_* along row.

RAMPS AND STAIRS
  ramp_<material>_up_<corner>_<low|high>: low climbs from the cell's base to +8 px, high from +8 to +16, towards
  that corner (ne = row - 1, se = col + 1, sw = row + 1, nw = col - 1). Put low then high to climb one block.
  stairs_<stone|wood>_up_<corner> climb a whole block on one tile.

WATER
  Water and lava blocks have their surface 12 px up, so a bank of full blocks shows 4 px. Foam goes on the water
  tile, on the side that touches land. A waterfall covers a block's left or right face: draw it on the upper
  tile 12 px above the lower water's base when it falls from one water tile into another a block lower.

ANIMATION
  _f1 to _f4: water, foam and waterfalls about 6 fps, lava 4 fps, campfire and brazier 8 fps.

SHADOWS
  <name>_shadow.png has the same anchor as <name>.png: draw it on the ground just before the object, at about
  35% opacity. The light comes from the left and above; shadows fall to the right.

LICENCE (the full text is in LICENSE.txt)
  Use and modify in personal and commercial projects. No resale or redistribution of the assets.
  Credit appreciated, not required. Not for AI training or NFTs.

HOW IT WAS MADE
  Every piece is drawn by code: a small ray caster draws each block, tree, prop and building from simple solids on the
  exact 2:1 grid, lights it from the left and bands it onto 6-tone colour ramps. The demo maps in Preview\ were put
  together from these same sprites. No third-party art.

QUESTIONS, BUGS, REQUESTS
  Ask in the Gridwright Discord: https://discord.gg/CmXcSgBQ6V Missing a block, a building or a prop? Ask: the pack gets updates.

v1.0  first release

MORE GRIDWRIGHT
---------------
Every Gridwright pack in one bundle for $20: https://itch.io/s/207198
Need art made for your game? Order a custom pack: https://gridwright.store/custom
All Gridwright packs: https://gridwrightstudio.itch.io

Join the Gridwright Discord for new packs the day they come out, free assets, sales,
pack requests and help with these files:
https://discord.gg/CmXcSgBQ6V
