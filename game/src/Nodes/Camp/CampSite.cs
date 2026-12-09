using System;
using Game.Core.Camp;
using Game.Data;
using Game.Nodes.Crafting;
using Game.Nodes.Visual;
using Godot;

namespace Game.Nodes.Camp;

/// <summary>
/// A placed camp in the world: a <see cref="CraftingStation"/> (so recipes with its station id are made near it and
/// <see cref="CampController"/> finds it to rest) plus the picture from <see cref="CampData.Prop"/>. The picture has no collision,
/// so a camp set up at the player's feet never traps them. Built by <c>LevelBuilder</c> from the saved camp spots, in the
/// owning area's group, so it is freed and respawned with its area. See docs/camp.md.
/// </summary>
public partial class CampSite : CraftingStation
{
    public static CampSite Create(CampData data, CampSettings settings)
    {
        var site = new CampSite { Name = "Camp", StationId = settings.StationId, Radius = settings.StationRadius };
        if (data.Prop != null)
            site.AddChild(PropInstance.Create(data.Prop, 1, 1, Array.Empty<Vector2>(), blocking: false));
        return site;
    }
}
