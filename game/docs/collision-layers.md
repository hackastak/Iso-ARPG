# Collision layers

Defined in code by `Game.Core.CollisionLayers` (`src/Core/CollisionLayers.cs`) and named in
`project.godot` under `[layer_names]` (2D physics).

| Layer | Name    | Bit value | Used by |
| ----- | ------- | --------- | ------- |
| 1     | world   | 1         | Wall tiles (TileSet physics layer 0), props such as `Pillar` |
| 2     | player  | 2         | The player body |
| 3     | enemy   | 4         | Enemy bodies (phase 3) |
| 4     | hitbox  | 8         | Area2D that deals damage (phase 3) |
| 5     | hurtbox | 16        | Area2D that receives damage (phase 3) |

Current masks:

- Player: layer `player`, mask `world` (it will also need `enemy` if enemies should block it).
- Wall tiles and pillars: layer `world`, mask 0 (static bodies don't need to detect anything).

Rules of thumb for phase 3: a hitbox sits on `hitbox` and masks `hurtbox`; a hurtbox sits on `hurtbox` and masks nothing
(or `hitbox`, depending on which side emits the signal). Bodies that should be stopped by walls mask `world`.
