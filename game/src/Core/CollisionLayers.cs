namespace Game.Core;

/// <summary>
/// Physics layer bits (Godot 2D physics layers 1..5). Keep in sync with
/// project.godot [layer_names] and docs/collision-layers.md.
/// Godot stores layers/masks as a bitmask: layer N has the value 1 &lt;&lt; (N - 1).
/// </summary>
public static class CollisionLayers
{
    public const uint World = 1u << 0;     // layer 1: walls, props, anything static that blocks movement
    public const uint Player = 1u << 1;    // layer 2: the player body
    public const uint Enemy = 1u << 2;     // layer 3: enemy bodies
    public const uint Hitbox = 1u << 3;    // layer 4: Area2D that deals damage (phase 3)
    public const uint Hurtbox = 1u << 4;   // layer 5: Area2D that receives damage (phase 3)
}
