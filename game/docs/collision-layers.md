# Collision layers

Defined in code by `Game.Core.CollisionLayers` (`src/Core/CollisionLayers.cs`) and named in
`project.godot` under `[layer_names]` (2D physics).

| Layer | Name    | Bit value | Used by |
| ----- | ------- | --------- | ------- |
| 1     | world   | 1         | Wall/fence/hedge tiles (TileSet physics layer 0), props, trees and buildings (`PropInstance`), `Pillar` |
| 2     | player  | 2         | The player body |
| 3     | enemy   | 4         | Enemy bodies |
| 4     | hitbox  | 8         | `Hitbox` Area2D (deals damage) |
| 5     | hurtbox | 16        | `Hurtbox` Area2D (receives damage) |

## Bodies

| Body | Layer | Mask | Effect |
| ---- | ----- | ---- | ------ |
| Player (`Player.tscn`) | player (2) | world + enemy (1+4 = 5) | Stopped by walls, pillars and enemies |
| Enemy (`Enemy.tscn`) | enemy (4) | world + player + enemy (1+2+4 = 7) | Stopped by walls, the player and each other (plus a soft separation push in code) |
| Dead enemy | none (0) | world (1) | Corpse no longer blocks anyone, still slides against walls while its knockback runs out |
| Wall tiles, props/buildings (`PropInstance`), Pillar, NPCs (`Npc.tscn`), chests (`Chest.tscn`) | world (1) | 0 | Static, detect nothing |

Enemy masks are set in `Enemy._Ready()` as well as in the scene, so the code is the source of truth.

## Combat areas

| Area | Layer | Mask | Monitoring | Monitorable |
| ---- | ----- | ---- | ---------- | ----------- |
| `Hitbox` | hitbox (8) | hurtbox (16) | on | off |
| `Hurtbox` | hurtbox (16) | 0 | off | on (off once dead) |

`Hitbox._Ready()` and `Hurtbox._Ready()` force these values, so a scene can't get them wrong.
The hitbox does the detecting: while its attack is in the active window it polls `GetOverlappingAreas()` every physics
tick and hits each hurtbox once per swing.

**Both sides share layers 4 and 5.** Who can hurt whom is decided by `Faction` (`Player`, `Enemy`, `Neutral`) on each
hitbox/hurtbox, via `CombatRules.CanHit` (same faction never hits). So the player's swing can't hurt the player, and
enemies don't hurt each other. If friendly fire between enemy types is ever wanted, change `CombatRules`, not the layers.

Hit/hurt shapes are generated in code (`CombatShapes.EnsureEllipse`): a 16-sided ground-plane ellipse around the feet
(radius in ground pixels, height squashed by 0.5). This is why the Area2D nodes have no CollisionShape2D child in the
scene files, and why the editor may show a "no shape" warning icon on them. That warning is expected.

## Item pickups

Items on the ground (`ItemPickup`) use **no physics layer**. `PlayerInventory` finds the nearest one in the `pickups`
group by distance, so pickups never block movement, hits or navigation. Left click on an item (click-to-move, see
controls.md) also finds it by distance, not by physics. If pickups ever need physics (a magnet), add a `pickup` layer 6
here, in `CollisionLayers.cs` and in `project.godot`.
