using System.Collections.Generic;
using Game.Core.World;
using Godot;

namespace Game.Data;

/// <summary>The areas of the world and where a new game starts. Sample: resources/world/world.tres.</summary>
[GlobalClass]
public partial class WorldData : Resource
{
    /// <summary><see cref="AreaData.Id"/> of the area a new game (and R restart) starts in.</summary>
    [Export] public string StartArea { get; set; } = "";
    [Export] public Godot.Collections.Array<AreaData> Areas { get; set; } = new();

    public AreaData? Find(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (AreaData a in Areas)
            if (a != null && a.Id == id) return a;
        return null;
    }

    public WorldDef ToCore()
    {
        var areas = new List<AreaDef>();
        foreach (AreaData a in Areas)
            if (a != null) areas.Add(a.ToCore());
        return new WorldDef(StartArea, areas);
    }
}
