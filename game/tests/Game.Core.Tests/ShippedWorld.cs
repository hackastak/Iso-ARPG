using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Game.Core.World;

namespace Game.Core.Tests;

/// <summary>Reads the shipped world (resources/world/*.tres and the maps) without Godot, for tests.</summary>
internal static class ShippedWorld
{
    public static (WorldDef World, List<AreaDef> Areas, Dictionary<string, MapData> Maps, Dictionary<string, string> MapPaths) Load()
    {
        string world = RepoFiles.Read("resources/world/world.tres");
        string start = Regex.Match(world, "StartArea = \"([^\"]*)\"").Groups[1].Value;
        var areas = new List<AreaDef>();
        var maps = new Dictionary<string, MapData>();
        var paths = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(world, "path=\"res://(resources/world/areas/[^\"]+\\.tres)\""))
        {
            string text = RepoFiles.Read(m.Groups[1].Value);
            string id = Regex.Match(text, "\\nId = \"([^\"]*)\"").Groups[1].Value;
            string name = Regex.Match(text, "DisplayName = \"([^\"]*)\"").Groups[1].Value;
            paths[id] = Regex.Match(text, "MapPath = \"res://([^\"]*)\"").Groups[1].Value;
            maps[id] = MapData.Parse(RepoFiles.Read(paths[id]));
            var exits = Regex.Matches(text,
                    "Name = \"([^\"]*)\"\\nMarker = \"(.)\"\\nTargetArea = \"([^\"]*)\"\\nTargetExit = \"([^\"]*)\"\\n(Seamless = true\\n)?(Use = (\\d+)\\n)?")
                .Select(x => new AreaExitDef(x.Groups[1].Value, x.Groups[2].Value[0], x.Groups[3].Value, x.Groups[4].Value,
                    x.Groups[5].Success, x.Groups[7].Success ? (ExitUse)int.Parse(x.Groups[7].Value) : ExitUse.Walk))
                .ToList();
            areas.Add(new AreaDef(id, name, exits));
        }
        return (new WorldDef(start, areas), areas, maps, paths);
    }
}
