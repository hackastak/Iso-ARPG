using System.Collections.Generic;
using Game.Core.Crafting;
using Godot;

namespace Game.Nodes.Crafting;

/// <summary>
/// A crafting station in the world (a campfire, a workbench, ...). Put one under the level at the spot where the player
/// should stand near; recipes whose StationId matches <see cref="StationId"/> become craftable within
/// <see cref="Radius"/> ground pixels of it. It has no look and no collision: pair it with a prop for the picture. The
/// crafting panel finds stations through the "crafting_stations" group (see <see cref="NearbyIds"/>). The campfire
/// is the station that ships: <see cref="Camp.CampSite"/> (a subclass) is spawned when the player sets up a camp. See docs/crafting.md and docs/camp.md.
/// </summary>
[GlobalClass]
public partial class CraftingStation : Node2D
{
    public const string Group = "crafting_stations";

    /// <summary>Matches RecipeData.StationId, for example "campfire". A station with no id does nothing.</summary>
    [Export] public string StationId { get; set; } = "";
    /// <summary>How close (ground px, the iso 2:1 squash undone) the player's feet must be to count as near.</summary>
    [Export(PropertyHint.Range, "16,400,1,or_greater")] public float Radius { get; set; } = 96f;

    public override void _EnterTree() => AddToGroup(Group);

    /// <summary>The ids of every station near these feet (empty when none, or when no station is in the world).</summary>
    public static HashSet<string> NearbyIds(SceneTree tree, Vector2 feet)
    {
        var spots = new List<StationSpot>();
        foreach (Node n in tree.GetNodesInGroup(Group))
            if (n is CraftingStation s && !s.IsQueuedForDeletion())
                spots.Add(new StationSpot(s.StationId, s.GlobalPosition.X, s.GlobalPosition.Y, s.Radius));
        return StationProximity.Near(feet.X, feet.Y, spots);
    }
}
