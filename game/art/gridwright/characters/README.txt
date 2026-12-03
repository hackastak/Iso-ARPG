GRIDWRIGHT ISOMETRIC CHARACTERS  v1.0
=====================================

10 animated pixel art characters for isometric games, made for the 32x16 ground diamond of Gridwright
Isometric Tiles and Isometric Interiors (and any 2:1 isometric map). Every character is drawn in 8 directions, every
direction rendered on its own (none is mirrored, so the sword stays in the right hand and the shield on the left
arm), on exact 64x64 cells. 358 frames per direction, 2864 frames in total, plus an arrow, two
magic bolts with impacts and a shadow sprite. Standing, the characters are 27 to 41 px tall at 1x.

THE CAST (animation and frame count)
  Knight     hero   sword and shield, slash, block
             idle 4, walk 8, run 6, attack 7, block 4, hurt 3, death 7  (39 frames per direction)
  Ranger     hero   bow, draws, aims and shoots an arrow
             idle 4, walk 8, run 6, attack 7, hurt 3, death 7  (35 frames per direction)
  Mage       hero   staff, raises it and casts an arcane bolt
             idle 4, walk 8, run 6, attack 7, hurt 3, death 7  (35 frames per direction)
  Rogue      hero   two daggers, a right and a left stab
             idle 4, walk 8, run 6, attack 7, hurt 3, death 7  (35 frames per direction)
  Barbarian  hero   two-handed battle axe, an overhead smash
             idle 4, walk 8, run 6, attack 7, hurt 3, death 7  (35 frames per direction)
  Villager   npc    no weapon; chops wood and mines with tools
             idle 4, walk 8, run 6, chop 6, mine 6, hurt 3, death 7  (40 frames per direction)
  Skeleton   enemy  rusty sword, slash
             idle 4, walk 8, run 6, attack 7, hurt 3, death 7  (35 frames per direction)
  Goblin     enemy  small, a spear, a lunge
             idle 4, walk 8, run 6, attack 6, hurt 3, death 7  (34 frames per direction)
  Orc        enemy  big, a spiked club, an overhead smash
             idle 4, walk 8, run 6, attack 7, hurt 3, death 7  (35 frames per direction)
  Cultist    enemy  hooded robe, a hooked staff, casts a shadow bolt
             idle 4, walk 8, run 6, attack 7, hurt 3, death 7  (35 frames per direction)

THE ANIMATIONS
  idle     4 frames, 6 fps, loop      breathing, weapon at rest
  walk     8 frames, 10 fps, loop     a full stride
  run      6 frames, 12 fps, loop     leaning in, arms pumping
  attack   6-7 frames, play once      slash, bow shot, staff cast, double stab, overhead smash or spear lunge
  block    4 frames (knight)          frame 2 is the raised shield (hold it while blocking), frame 3 takes a hit
  chop     6 frames, loop (villager)  an axe into a tree trunk in front
  mine     6 frames, loop (villager)  a pickaxe into a rock in front
  hurt     3 frames, play once        a recoil
  death    7 frames, play once        falls back and stays down (the last frame holds)

DIRECTIONS
  Every sheet has 8 rows in this order: s, sw, w, nw, n, ne, e, se
  s = facing the viewer (down the screen), then clockwise: sw down-left, w left, nw up-left, n away from the viewer,
  ne up-right, e right, se down-right. On the tile grid a step is: s col +1 row +1, sw col +0 row +1, w col -1 row +1, nw col -1 row +0, n col -1 row -1, ne col +0 row -1, e col +1 row -1, se col +1 row +0
  (col goes to the lower right, row to the lower left, as in Gridwright Isometric Tiles).

FOLDERS
  Sheets\1x\<character>\<character>_<animation>.png   8 rows (the directions) x the frames, 64x64 cells
  Sheets\1x\<character>\<character>.json              everything below, per character
  Sheets\2x, Sheets\3x                                 the same, pre-scaled (all numbers x2, x3)
  PNG\1x\<character>\<animation>\<character>_<animation>_<direction>_<nn>.png   every frame on its own (also 2x, 3x)
  Effects\1x\arrow.png                                 32x32, one row per direction
  Effects\1x\arcane_bolt.png, shadow_bolt.png          32x32, 4-frame loop, one row per direction
  Effects\1x\arcane_impact.png, shadow_impact.png      32x32, 5 frames
  Effects\1x\shadow.png                                32x16 oval for under the feet; frames\ has every effect frame
  characters.json                                       the cast, the animations, the grid and placement rules
  Palettes\gridwright_isometric_characters.hex / .gpl, Preview\

PLACING THEM
  feet point  (32, 46) of every 64x64 cell at 1x. Put it on the centre of a ground diamond: for the cell (col, row)
              with its surface at height h, x = X0 + 16 (col - row), y = Y0 + 8 (col + row) + 8 - h, and draw the
              frame at (x - 32, y - 46). With Gridwright Isometric Tiles, h is 16 for one block.
  draw order  sort characters with the tiles by col + row of the cell under their feet, after the blocks and
              objects of that cell.
  shadow      draw Effects\1x\shadow.png (anchor 16, 8) at the feet point at about 35% opacity. No frame has a
              baked shadow.
  speed       walk and run move the body at a fixed speed per frame so the feet don't slide: the JSON gives it
              per direction in pixels per frame (ground_speed_px_per_frame).
  hit         attack.hit_frames (counted from 1) and attack.hit_box[direction] [x, y, w, h]: where the weapon is
              when the strike lands (the villager's chop and mine have them too).
  spawn       the ranger's and the casters' attack.spawn_frame and spawn_point[direction] [x, y]: start the arrow
              or the bolt there (spawn_ground is the point on the ground under it, for sorting and collision).

THE GRID AND THE PIXELS
  Every frame is exactly 64x64 at 1x; nothing touches the cell's edges. Only fully opaque or fully transparent
  pixels. Use nearest-neighbour ("point") filtering and whole-number scales; 2x and 3x are scaled copies of the 1x art.

LICENCE (the full text is in LICENSE.txt)
  Use and modify in personal and commercial projects. No resale or redistribution of the assets.
  Credit appreciated, not required. Not for AI training or NFTs.

HOW IT WAS MADE
  Every frame is drawn by code: each character is a set of 3D parts (spheres, tapered limbs, turned ellipsoids) posed
  per frame and seen through the same 30-degree isometric camera as Gridwright Isometric Tiles, lit from the top left
  and banded onto 6-tone colour ramps with outlines. The scenes in Preview\ use Gridwright Isometric Tiles (sold
  separately, not included). No third-party art.

QUESTIONS, BUGS, REQUESTS
  Ask in the Gridwright Discord: https://discord.gg/CmXcSgBQ6V Missing a character, an animation or a weapon? Ask: the pack gets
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
