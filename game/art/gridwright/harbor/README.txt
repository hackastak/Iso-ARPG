GRIDWRIGHT ISOMETRIC HARBOR  v1.0
=================================

A harbour on the isometric grid of Gridwright Isometric Tiles, Interiors and Castle & Siege (32 x 16 px ground
diamonds): harbour water with surf foam, cobbles and wharf boards, a stone quay, wooden docks on posts, a warehouse,
a tavern front, a fish market stall, a crane, cannons, a lighthouse, ships that bob, buoys, seagulls and cargo.
170 pieces + 29 shadow sprites, every piece at 1x, 2x and 3x, with isometric.json (anchors,
footprints, facings, frames, shadows). Buildings and ships are drawn facing all 4 ways (never mirrored).

WHAT'S INSIDE
  ground     15   5 grounds x 3 variants that tile exactly: harbour water, deep water, cobblestones,
                  sand, wharf boards
  foam       16   surf foam along each edge of a water tile (ne, nw, se, sw), 4 frames each; lay it where the
                  water meets land or the quay (water also holds the buoy)
  walls      32   2 finishes x 16: quay stone and tarred timber, full (48 px) and low (16 px): ne, nw,
                  corner, post, doorway, lit window, mixed corners. The low quay wall is the stone edge of the
                  quay over the water
  doors       8   a harbour door for ne and nw doorways, opening in 4 frames
  buildings and props in 4 rotations: warehouse (2x2), tavern front (2x1), fish market stall (2x1), crane,
                  cannon, dock end with a bollard and a ladder; dock deck on posts in 2 plank directions
  ships      48   a rowboat (1x2), a sloop (1x3) and a two-masted merchant ship (2x4) facing 4 ways,
                  4 bobbing frames each (the oars sweep, the flags flutter)
  one view: barrel, cargo crates, anchor, rope coil, net pile, bollard, lamp post; lighthouse (the beam turns),
                  buoy (bobs and blinks), seagull (flaps), 4 frames each
  wall decor for ne and nw walls: life ring, ship's wheel, hanging net
  shadows    29   solid shadow sprites with the same anchor as their piece

PLACING THINGS
  A cell (col, row) has its back corner at screen x = X0 + 16 (col - row), y = Y0 + 8 (col + row). Draw a sprite at
  (x - anchor[0], y - anchor[1]). Draw order: ground and water, foam, shadows (about 35% opacity), then cell by cell
  from back to front: the cell's walls and wall decor, then pieces whose front cell it is.
  Ships float: their waterline is the cell's ground level, so put them on water cells. Docks stand on water cells on
  their posts; a pier is a row of dock pieces ending in a dock end.

FITS WITH
  Gridwright Isometric Tiles (its water and blocks), Castle & Siege (walls and towers for a fortified port),
  Isometric Characters and Isometric Army (people for the docks), and the Isometric Builder.

THE GRID
  Every image is a whole multiple of 16 px. Use nearest-neighbour ("point") filtering and whole-number scales.
  2x and 3x are scaled copies of the 1x art.

LICENCE (the full text is in LICENSE.txt)
  Use and modify in personal and commercial projects. No resale or redistribution of the assets.
  Credit is required: write "Art by Gridwright" with a link to https://gridwrightstudio.itch.io in your game's credits or on its store page. Not for AI training or NFTs.

HOW IT WAS MADE
  Every piece is modelled in code as simple 3D shapes and rendered to pixel art by our own ray caster, once for each
  facing. No third-party art.

QUESTIONS, BUGS, REQUESTS
  Ask in the Gridwright Discord: https://discord.gg/CmXcSgBQ6V Missing a ship or a building? Ask: the pack gets updates.

v1.0  first release

MORE GRIDWRIGHT
---------------
Every Gridwright pack in one bundle for $20: https://itch.io/s/207198
Need art made for your game? Order a custom pack: https://gridwright.store/custom
All Gridwright packs: https://gridwrightstudio.itch.io

Join the Gridwright Discord for new packs the day they come out, free assets, sales,
pack requests and help with these files:
https://discord.gg/CmXcSgBQ6V
