using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Game.Core;
using Game.Core.Save;
using Game.Core.Tiles;
using Game.Core.World;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Travel layer 3: building doors (Interact exits) and interiors (room walls '|').</summary>
public class InteriorTests
{
    // A yard with a 2x2 house (H) whose door marker '2' is on the floor cell in front of it, and a room behind '|'.
    private const string YardMap =
        "######\n" +
        "#P...#\n" +
        "#.HH.#\n" +
        "#.HH.#\n" +
        "#.2..#\n" +
        "######\n";

    private const string RoomMap =
        "|||||\n" +
        "|...|\n" +
        "|...|\n" +
        "||1||\n";

    private static (WorldDef World, Dictionary<string, MapData> Maps) Tiny(ExitUse doorUse = ExitUse.Interact, bool seamless = false)
    {
        var yard = new AreaDef("yard", "Yard", new[] { new AreaExitDef("house_door", '2', "house", "door", seamless, doorUse) });
        var house = new AreaDef("house", "House", new[] { new AreaExitDef("door", '1', "yard", "house_door", seamless) });
        var maps = new Dictionary<string, MapData> { ["yard"] = MapData.Parse(YardMap), ["house"] = MapData.Parse(RoomMap) };
        return (new WorldDef("yard", new[] { yard, house }), maps);
    }

    // --- legend and walls --------------------------------------------------------------------------------------

    [Fact]
    public void RoomWall_BlocksButHasNoTileAndNoFloor()
    {
        MapData m = MapData.Parse(RoomMap);
        Assert.True(MapLegend.IsWall('|'));
        Assert.Equal(CellKind.Wall, m.GetCell(0, 0));
        Assert.False(m.IsWalkable(0, 1));
        Assert.Null(GridwrightTiles.WallAt(m, 0, 0));
        Assert.Null(GridwrightTiles.FloorAt(m, 0, 0));
        Assert.NotNull(GridwrightTiles.FloorAt(m, 1, 1));
        Assert.NotNull(GridwrightTiles.FloorAt(m, 2, 3)); // the doorway has a floor
        Assert.True(m.IsWalkable(2, 3));
    }

    [Fact]
    public void InteriorWalls_FullAtTheBack_LowAtTheFront_DoorwayInTheGap()
    {
        Dictionary<(int, int), InteriorWallPiece> p = InteriorWalls.Pieces(MapData.Parse(RoomMap)).ToDictionary(w => (w.X, w.Y), w => w.Piece);
        Assert.Equal(InteriorWallPiece.Corner, p[(1, 1)]);
        Assert.Equal(InteriorWallPiece.Ne, p[(2, 1)]);
        Assert.Equal(InteriorWallPiece.Ne, p[(3, 1)]);
        Assert.Equal(InteriorWallPiece.Nw, p[(1, 2)]);
        Assert.False(p.ContainsKey((2, 2)));             // middle of the room
        Assert.Equal(InteriorWallPiece.NeLow, p[(1, 3)]); // front wall row
        Assert.Equal(InteriorWallPiece.NeLow, p[(3, 3)]);
        Assert.Equal(InteriorWallPiece.NeDoorLow, p[(2, 3)]);
        Assert.Equal(InteriorWallPiece.NwLow, p[(4, 1)]); // right wall column
        Assert.Equal(InteriorWallPiece.NwLow, p[(4, 2)]);
        Assert.False(p.ContainsKey((0, 0)));
        Assert.False(p.ContainsKey((4, 3)));              // the corner behind nothing
        Assert.True(InteriorWalls.IsLow(InteriorWallPiece.NeDoorLow));
        Assert.False(InteriorWalls.IsLow(InteriorWallPiece.Corner));
        // Low front walls sort lower on screen than full back walls, at their own cell's centre.
        Assert.Equal(MapData.CellToWorld(1, 3), InteriorWalls.SortPoint(new WallPieceAt(1, 3, InteriorWallPiece.NeLow)));
        Assert.Equal(InteriorWalls.BackCorner(2, 1), InteriorWalls.SortPoint(new WallPieceAt(2, 1, InteriorWallPiece.Ne)));
    }

    // --- doors -------------------------------------------------------------------------------------------------

    [Fact]
    public void Door_ArrivesOnTheMarkerInFrontOfTheBuilding()
    {
        (WorldDef w, Dictionary<string, MapData> maps) = Tiny();
        Assert.Empty(WorldDef.Validate(w.StartArea, w.Areas.ToList(), a => maps[a.Id]));
        Assert.Equal((2, 4), AreaTransitions.ArrivalCell(maps["yard"], '2', ExitUse.Interact));
        Assert.True(AreaTransitions.TouchesBuilding(maps["yard"], '2'));
        // Walking arrival would step "inward" off the marker; doors put you on it.
        Assert.NotEqual((2, 4), AreaTransitions.ArrivalCell(maps["yard"], '2', ExitUse.Walk));
    }

    [Fact]
    public void Resolve_IsTheTransitionPath_BothWays()
    {
        (WorldDef w, Dictionary<string, MapData> maps) = Tiny();
        // E at the door goes in, landing just inside the doorway.
        var inside = AreaTransitions.Resolve(w, id => maps.GetValueOrDefault(id), "yard", '2', ExitUse.Interact);
        Assert.NotNull(inside);
        Assert.Equal("house", inside!.Value.Exit.TargetArea);
        Assert.Equal((2, 2), inside.Value.Arrival);
        Assert.Equal(CellKind.Floor, maps["house"].GetCell(2, 2));
        Assert.Null(maps["house"].ExitAt(MapData.CellToWorld(2, 2))); // not on the doorway: no bounce back out

        // Walking over the door marker does nothing.
        Assert.Null(AreaTransitions.Resolve(w, id => maps.GetValueOrDefault(id), "yard", '2', ExitUse.Walk));

        // Walking out of the doorway lands in front of the door, outside the house footprint.
        var outside = AreaTransitions.Resolve(w, id => maps.GetValueOrDefault(id), "house", '1', ExitUse.Walk);
        Assert.NotNull(outside);
        Assert.Equal("yard", outside!.Value.Exit.TargetArea);
        Assert.Equal((2, 4), outside.Value.Arrival);
        Assert.Equal(CellKind.Floor, maps["yard"].GetCell(2, 4));
        Assert.Null(AreaTransitions.Resolve(w, id => maps.GetValueOrDefault(id), "house", '1', ExitUse.Interact));
        Assert.Null(AreaTransitions.Resolve(w, id => maps.GetValueOrDefault(id), "house", '9', ExitUse.Walk));
    }

    [Fact]
    public void Validate_RejectsSeamlessDoors_AndDoorsNotAtABuilding()
    {
        (WorldDef w, Dictionary<string, MapData> maps) = Tiny(seamless: true);
        Assert.Contains(WorldDef.Validate(w.StartArea, w.Areas.ToList(), a => maps[a.Id]), e => e.Contains("can't be seamless"));

        (w, maps) = Tiny();
        maps["yard"] = MapData.Parse(YardMap.Replace("#.2..#", "#...2#").Replace("#.HH.#\n#.HH.#", "#HH..#\n#HH..#"));
        Assert.Contains(WorldDef.Validate(w.StartArea, w.Areas.ToList(), a => maps[a.Id]), e => e.Contains("not next to a building"));
    }

    [Fact]
    public void Interior_IsItsOwnLoadSet()
    {
        (WorldDef w, Dictionary<string, MapData> maps) = Tiny();
        WorldLayout l = WorldLayout.Build(w, maps, out List<string> errs);
        Assert.Empty(errs);
        Assert.Equal(new[] { "house" }, l.LoadSet("house"));
        Assert.Equal(new[] { "yard" }, l.LoadSet("yard"));
    }

    // --- the shipped world -------------------------------------------------------------------------------------

    public static IEnumerable<object[]> ShippedDoors() => new[]
    {
        new object[] { "cottage_door", "cottage" },
        new object[] { "stone_house_door", "stone_house" },
        new object[] { "log_cabin_door", "log_cabin" },
    };

    [Theory]
    [MemberData(nameof(ShippedDoors))]
    public void Shipped_DoorsLinkBothWays_AndArriveOutsideTheBuilding(string doorName, string interior)
    {
        (WorldDef w, _, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        AreaExitDef door = w.Find("village")!.ExitByName(doorName)!;
        Assert.Equal(ExitUse.Interact, door.Use);
        Assert.False(door.Seamless);
        Assert.Equal(interior, door.TargetArea);
        AreaExitDef back = w.Find(interior)!.ExitByName(door.TargetExit)!;
        Assert.Equal(ExitUse.Walk, back.Use);
        Assert.Equal(("village", doorName), (back.TargetArea, back.TargetExit));

        MapData village = maps["village"];
        Assert.True(AreaTransitions.TouchesBuilding(village, door.Marker));
        var outside = AreaTransitions.Resolve(w, id => maps.GetValueOrDefault(id), interior, back.Marker, ExitUse.Walk);
        Assert.NotNull(outside);
        (int ox, int oy) = outside!.Value.Arrival;
        Assert.Equal(CellKind.Floor, village.GetCell(ox, oy)); // not inside the footprint
        Assert.True(village.EllipseFits(MapData.CellToWorld(ox, oy), MapData.FeetHalfWidth, MapData.FeetHalfHeight));
        Assert.DoesNotContain(village.Objects, o => ox >= o.X && ox < o.X + o.Width && oy >= o.Y && oy < o.Y + o.Height);

        var inside = AreaTransitions.Resolve(w, id => maps.GetValueOrDefault(id), "village", door.Marker, ExitUse.Interact);
        Assert.NotNull(inside);
        (int ix, int iy) = inside!.Value.Arrival;
        MapData room = maps[interior];
        Assert.Equal(CellKind.Floor, room.GetCell(ix, iy));
        Assert.Null(room.ExitAt(MapData.CellToWorld(ix, iy)));
        Assert.True(room.EllipseFits(MapData.CellToWorld(ix, iy), MapData.FeetHalfWidth, MapData.FeetHalfHeight));
    }

    [Theory]
    [InlineData("cottage")]
    [InlineData("stone_house")]
    [InlineData("log_cabin")]
    public void Shipped_InteriorsAreClosedRooms(string id)
    {
        (_, _, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        MapData m = maps[id];
        Assert.Null(m.PlayerStart);
        Assert.Empty(m.EnemySpawns);                  // no story, NPCs or fights yet
        // Walled all round: the only edge to the void is the outer side of the doorway (the world edge stops you there).
        Vector2[] doorway = MapData.CellDiamond(m.ExitCells('1')[0].X, m.ExitCells('1')[0].Y);
        Assert.All(m.VoidEdges(), e => Assert.True(doorway.Contains(e.A) && doorway.Contains(e.B), $"{id}: open edge {e}"));
        for (int y = 0; y < m.Height; y++)
        for (int x = 0; x < m.Width; x++)
        {
            bool edge = x == 0 || y == 0 || x == m.Width - 1 || y == m.Height - 1;
            if (edge) Assert.True(m.GlyphAt(x, y) == MapLegend.RoomWall || m.ExitAt(x, y) != null, $"{id} ({x},{y}) open");
        }
        Assert.Single(InteriorWalls.Pieces(m), p => p.Piece is InteriorWallPiece.NeDoorLow or InteriorWallPiece.NwDoorLow);
        GapTests.AssertNoPocketsOrSlivers(m, AreaTransitions.ArrivalCell(m, '1')!.Value);
    }

    /// <summary>Regression: the rooms were first written with '.' (grass) floors; every floor cell must be the designed material.</summary>
    [Theory]
    [InlineData("cottage", '=')]      // wooden planks
    [InlineData("log_cabin", '=')]
    [InlineData("stone_house", ';')]  // flagstones
    public void Shipped_InteriorFloors_AreTheDesignedMaterial_NotGrass(string id, char floor)
    {
        (_, _, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        MapData m = maps[id];
        int checkedCells = 0;
        for (int y = 0; y < m.Height; y++)
        for (int x = 0; x < m.Width; x++)
        {
            if (m.GlyphAt(x, y) == MapLegend.RoomWall)
            {
                Assert.Null(GridwrightTiles.FloorAt(m, x, y)); // nothing outside the room
                continue;
            }
            Assert.Equal(floor, m.FloorGlyphAt(x, y)); // under floor, furniture (even a bed ringed by walls) and the doorway
            Assert.NotNull(GridwrightTiles.FloorAt(m, x, y));
            checkedCells++;
        }
        Assert.True(checkedCells >= 20);
    }

    [Fact]
    public void FloorUnderObjectsWithNoFloorNeighbour_ComesFromTheNearestFloorAroundThem()
    {
        // The top-left bed cell touches only walls and bed: it used to fall back to grass.
        var m = MapData.Parse("|||||\n|DD=|\n|DD=|\n|||||\n");
        Assert.Equal('=', m.FloorGlyphAt(1, 1));
        Assert.Equal('.', MapData.Parse("|||\n|D|\n|||\n").FloorGlyphAt(1, 1)); // no floor anywhere: the default
    }

    [Fact]
    public void Shipped_VillageBuildingsCanOnlyBeEnteredByTheDoor()
    {
        (_, _, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        MapData v = maps["village"];
        foreach (char kind in "CSL")
        {
            MapObject house = Assert.Single(v.Objects, o => o.Kind == kind);
            for (int y = house.Y; y < house.Y + house.Height; y++)
            for (int x = house.X; x < house.X + house.Width; x++)
                Assert.False(v.IsWalkable(x, y));
        }
    }

    [Theory]
    [InlineData("cottage")]
    [InlineData("stone_house")]
    [InlineData("log_cabin")]
    public void Shipped_InteriorLetters_AllHaveFurnitureOfTheRightSize(string id)
    {
        (_, _, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        string set = RepoFiles.Read("resources/props/interior_props.tres");
        var sizes = new Dictionary<char, (int, int)>();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(set, "path=\"res://(resources/props/interiors/[^\"]+)\""))
        {
            string text = RepoFiles.Read(m.Groups[1].Value);
            char glyph = System.Text.RegularExpressions.Regex.Match(text, "Glyph = \"(.)\"").Groups[1].Value[0];
            var fp = System.Text.RegularExpressions.Regex.Match(text, "Footprint = Vector2i\\((\\d+), (\\d+)\\)");
            sizes[glyph] = fp.Success ? (int.Parse(fp.Groups[1].Value), int.Parse(fp.Groups[2].Value)) : (1, 1);
        }
        MapData room = maps[id];
        foreach (MapProp p in room.Props) Assert.True(sizes.TryGetValue(p.Kind, out var s1) && s1 == (1, 1), $"{id}: prop '{p.Kind}'");
        foreach (MapObject o in room.Objects)
            Assert.True(sizes.TryGetValue(o.Kind, out var s2) && s2 == (o.Width, o.Height), $"{id}: object '{o.Kind}' {o.Width}x{o.Height}");
    }

    /// <summary>
    /// Room shadow mask (LevelBuilder.ShadowMaskZ) must sit above every shadow layer and below things standing at 0,
    /// and the floor must be below the shadows, or the mask would hide the wrong things. Static check of the sources.
    /// </summary>
    [Fact]
    public void ShadowMask_SitsBetweenTheShadowsAndTheStandingThings()
    {
        int Const(string file, string pattern) =>
            int.Parse(System.Text.RegularExpressions.Regex.Match(RepoFiles.Read(file), pattern).Groups[1].Value);
        int prop = Const("src/Nodes/Visual/PropInstance.cs", @"const int ShadowZ = (-?\d+);");
        int chr = Const("src/Nodes/Visual/CharacterSprite.cs", @"int ShadowZ \{ get; set; \} = (-?\d+);");
        int mask = Const("src/Nodes/LevelBuilder.cs", @"const int ShadowMaskZ = (-?\d+);");
        int floor = Const("scenes/levels/TestLevel.tscn", @"name=""Floor""[^\[]*?z_index = (-?\d+)");
        Assert.True(floor < prop && floor < chr, "floor under the shadows");
        Assert.True(prop < mask && chr < mask, "mask over the shadows");
        Assert.True(mask < 0, "mask under walls, furniture and characters (z 0)");
    }

    // --- saves -------------------------------------------------------------------------------------------------

    [Fact]
    public void Save_InsideAnInterior_RoundTripsAreaPositionAndItsState()
    {
        (WorldDef world, _, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        var w = new WorldState { CurrentArea = "cottage" };
        w.Area("village").Visited = true;
        w.Area("cottage").Visited = true;
        Vector2 spot = MapData.CellToWorld(3, 2);
        w.Area("cottage").SetGroundItems(new[] { new GroundItem("bread", 2, spot.X + 3, spot.Y) });

        var save = new SaveGameData { Area = "cottage", World = w.ToSave() };
        save.Player.X = spot.X;
        save.Player.Y = spot.Y;
        Assert.True(SaveSerializer.TryFromJson(SaveSerializer.ToJson(save), out SaveGameData? back, out string err), err);
        Assert.Empty(SaveSerializer.Migrate(back!, world.StartArea, id => world.Find(id) != null));
        Assert.Equal("cottage", back!.Area);

        WorldState w2 = WorldState.FromSave(back.Area, back.World);
        Assert.Equal("cottage", w2.CurrentArea);
        Assert.Equal(w.Area("cottage").GroundItems, w2.Area("cottage").GroundItems);
        Assert.True(w2.Area("cottage").Visited);
        Assert.Empty(w2.Area("stone_house").GroundItems);
        // The saved spot is used as-is (it fits in the room).
        var pos = new Vector2(back.Player.X, back.Player.Y);
        Assert.Equal(pos, AreaTransitions.SafePosition(maps["cottage"], pos));
    }
}
