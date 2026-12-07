using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Core.Save;
using Game.Core.Tiles;
using Game.Core.World;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Travel layer 2: water, dock decks and travel routes (the boat between the Village and the Harbor).</summary>
public class TravelTests
{
    // A shore with a two-wide pier going down into the water (along +y), its end being stop '5', and a boat beside it.
    private const string PortMap =
        "hhhhhh\n" +
        "h.P.th\n" +
        "h'::'h\n" +
        "~~++~~\n" +
        "~~55~B\n" +
        "~~~~~B\n";

    // An island reached only by boat: stop '1' at the end of a pier along -y.
    private const string IslandMap =
        "~~11~~\n" +
        "~~++~~\n" +
        "w::::w\n" +
        "w.e..w\n" +
        "wwwwww\n";

    private static readonly TravelRouteDef Ferry = new("ferry", new TravelStop("port", '5'), new TravelStop("island", '1'));

    private static (List<AreaDef> Areas, Dictionary<string, MapData> Maps) Tiny()
    {
        var areas = new List<AreaDef> { new("port", "Port", new AreaExitDef[0]), new("island", "The Island", new AreaExitDef[0]) };
        var maps = new Dictionary<string, MapData> { ["port"] = MapData.Parse(PortMap), ["island"] = MapData.Parse(IslandMap) };
        return (areas, maps);
    }

    // --- legend: water, decks, sand ------------------------------------------------------------------------------

    [Fact]
    public void Water_BlocksLikeAWall_ButIsGroundWithAFloorTile()
    {
        var m = MapData.Parse(PortMap);
        Assert.Equal(CellKind.Water, m.GetCell(0, 3));
        Assert.True(m.IsWater(0, 3));
        Assert.False(m.IsWalkable(0, 3));
        Assert.False(m.IsWall(0, 3)); // no wall tile, no joins
        Assert.Null(GridwrightTiles.WallAt(m, 0, 3));
        Assert.True(m.PointBlocked(MapData.CellToWorld(0, 3)));
        Assert.True(m.SegmentBlocked(MapData.CellToWorld(2, 2), MapData.CellToWorld(0, 4)));
        Assert.Equal('~', m.FloorGlyphAt(0, 3));
        Assert.Equal(GridwrightTiles.Water(MapData.FloorVariant(0, 3, 3)), GridwrightTiles.FloorAt(m, 0, 3));
        Assert.Empty(m.VoidEdges()); // water never makes edge walls (only floor facing void does)
    }

    [Fact]
    public void Deck_IsWalkableFloorOverWater()
    {
        var m = MapData.Parse(PortMap);
        Assert.True(MapLegend.IsFloor('+'));
        Assert.Equal('~', MapLegend.GroundOf('+'));
        Assert.True(m.IsWalkable(2, 3));
        Assert.True(m.IsDeck(2, 3));
        Assert.Equal('~', m.FloorGlyphAt(2, 3));
        Assert.Equal(GridwrightTiles.HarborFloorSource, GridwrightTiles.FloorAt(m, 2, 3)!.Value.Source);
        // The stop marker out on the pier is a deck too (nothing but water and decks around it).
        Assert.True(m.IsDeck(2, 4));
        Assert.True(m.IsDeck(3, 4));
        // Land is not.
        Assert.False(m.IsDeck(2, 2));
        Assert.False(m.IsDeck(2, 1));
    }

    [Fact]
    public void Sand_IsAFloorWithTheSandTiles()
    {
        Assert.True(MapLegend.IsFloor('\''));
        Assert.Equal(TileMaterial.Sand, GridwrightTiles.FloorMaterial('\''));
        var m = MapData.Parse(PortMap);
        Assert.Equal(GridwrightTiles.Floor(TileMaterial.Sand, MapData.FloorVariant(1, 2, 3)), GridwrightTiles.FloorAt(m, 1, 2));
    }

    [Fact]
    public void FloorUnderThings_LandBeatsWater_ButFloatingObjectsGetWater()
    {
        // A tree on the shore with two water neighbours and one grass one stands on grass.
        var shore = MapData.Parse("~~~\n~t.\n...\n");
        Assert.Equal('.', shore.FloorGlyphAt(1, 1));
        // A marker with only water and deck around it is on the water (a deck).
        Assert.Equal('~', MapData.Parse(PortMap).FloorGlyphAt(2, 4));
        // A boat (object) in the water: water under it, even next to the pier.
        var port = MapData.Parse(PortMap);
        Assert.Equal('~', port.FloorGlyphAt(5, 4));
        Assert.Equal('~', port.FloorGlyphAt(5, 5));
        // An object takes the most common ground: on the shore with three water sides it floats.
        Assert.Equal('~', MapData.Parse("~~~\n~B~\n...\n").FloorGlyphAt(1, 1));
        // Without water nothing changes: under a wall the most common floor, N first on ties.
        Assert.Equal(':', MapData.Parse(".:.\n:#:\n.,.\n").FloorGlyphAt(1, 1));
    }

    [Fact]
    public void CombinedMap_KeepsAPlayerStartOnAPierWalkable()
    {
        var a = new AreaDef("a", "A", new AreaExitDef[0]);
        var maps = new Dictionary<string, MapData> { ["a"] = MapData.Parse("~P~\n~+~\n:::\n") };
        WorldLayout layout = WorldLayout.Build(new WorldDef("a", new[] { a }), maps, out List<string> errors);
        Assert.Empty(errors);
        Assert.Equal('+', layout.CombinedGlyph("a", 1, 0));
        Assert.True(layout.Compose(new[] { "a" }).IsWalkable(1, 0));
    }

    // --- dock decks ------------------------------------------------------------------------------------------------

    [Fact]
    public void DockDecks_PierAlongY_PlanksThenEndsFacingTheWater()
    {
        var port = MapData.Parse(PortMap);
        Assert.Equal(DeckPiece.Nwse, DockDecks.PieceAt(port, 2, 3));
        Assert.Equal(DeckPiece.Nwse, DockDecks.PieceAt(port, 3, 3));
        Assert.Equal(DeckPiece.EndSw, DockDecks.PieceAt(port, 2, 4));
        Assert.Equal(DeckPiece.EndSw, DockDecks.PieceAt(port, 3, 4));
        Assert.Null(DockDecks.PieceAt(port, 2, 2)); // land
        Assert.Null(DockDecks.PieceAt(port, 0, 3)); // water
        Assert.Equal(4, DockDecks.Pieces(port).Count);

        var island = MapData.Parse(IslandMap);
        Assert.Equal(DeckPiece.EndNe, DockDecks.PieceAt(island, 2, 0));
        Assert.Equal(DeckPiece.Nwse, DockDecks.PieceAt(island, 2, 1));
    }

    [Fact]
    public void DockDecks_PierAlongX_UsesTheOtherPlanksAndSideEnds()
    {
        var east = MapData.Parse(".++++~\n.++++~\n");
        Assert.Equal(DeckPiece.Nesw, DockDecks.PieceAt(east, 2, 0));
        Assert.Equal(DeckPiece.EndSe, DockDecks.PieceAt(east, 4, 0));
        Assert.Equal(DeckPiece.EndSe, DockDecks.PieceAt(east, 4, 1));
        var west = MapData.Parse("~+++.\n");
        Assert.Equal(DeckPiece.EndNw, DockDecks.PieceAt(west, 1, 0));
        Assert.Equal(DeckPiece.Nesw, DockDecks.PieceAt(west, 2, 0));
    }

    [Fact]
    public void DockDecks_LandCovers_AreTheLandCellsNextToAPier()
    {
        // Port: cobble at y=2 next to the first deck row. Island: cobble at y=2 next to the last deck row (land is south).
        Assert.Equal(new[] { (2, 2), (3, 2) }, DockDecks.LandCovers(MapData.Parse(PortMap)));
        Assert.Equal(new[] { (2, 2), (3, 2) }, DockDecks.LandCovers(MapData.Parse(IslandMap)));
        var west = MapData.Parse("~+++.\n");
        Assert.Equal(new[] { (4, 0) }, DockDecks.LandCovers(west));
        Assert.Empty(DockDecks.LandCovers(MapData.Parse("~~~~\n~++~\n~~~~\n"))); // a pier with no land

        var village = MapData.Parse(RepoFiles.Read("data/maps/test_map.txt"));
        Assert.Equal(new[] { (15, 26), (16, 26) }, DockDecks.LandCovers(village));
        var harbor = MapData.Parse(RepoFiles.Read("data/maps/harbor.txt"));
        Assert.Equal(new[] { (10, 4), (11, 4) }, DockDecks.LandCovers(harbor));
    }

    // --- routes ----------------------------------------------------------------------------------------------------

    [Fact]
    public void Route_ServesBothEnds_AndLeadsToTheOther()
    {
        Assert.True(Ferry.Serves("port", '5'));
        Assert.True(Ferry.Serves("island", '1'));
        Assert.False(Ferry.Serves("port", '1'));
        Assert.Equal(new TravelStop("island", '1'), Ferry.Destination("port", '5'));
        Assert.Equal(new TravelStop("port", '5'), Ferry.Destination("island", '1'));
        Assert.Null(Ferry.Destination("island", '5'));
        Assert.Same(Ferry, TravelRoutes.RouteAt(new[] { Ferry }, "island", '1'));
        Assert.Null(TravelRoutes.RouteAt(new[] { Ferry }, "port", '4'));
        // Defaults: a free boat, 2.5 s.
        Assert.Equal(TravelVehicle.Boat, Ferry.Vehicle);
        Assert.Equal(0, Ferry.Cost);
        Assert.Equal(2.5f, Ferry.TravelTime);
    }

    [Fact]
    public void Resolve_ArrivesOnTheOtherStop_BothWays()
    {
        (_, Dictionary<string, MapData> maps) = Tiny();
        var there = TravelRoutes.Resolve(new[] { Ferry }, id => maps.GetValueOrDefault(id), "port", '5');
        Assert.NotNull(there);
        Assert.Equal("island", there!.Value.To.Area);
        Assert.Equal((2, 0), there.Value.Arrival); // the stop's middle cell (first of two), like a door
        Assert.True(maps["island"].IsWalkable(2, 0));

        var back = TravelRoutes.Resolve(new[] { Ferry }, id => maps.GetValueOrDefault(id), "island", '1');
        Assert.Equal(("port", (2, 4)), (back!.Value.To.Area, back.Value.Arrival));

        Assert.Null(TravelRoutes.Resolve(new[] { Ferry }, id => maps.GetValueOrDefault(id), "port", '1'));
        Assert.Null(TravelRoutes.Resolve(new[] { Ferry }, _ => null, "port", '5')); // destination map missing
    }

    [Theory]
    [InlineData(2.5f, 0.4f, 1.7f, 0.4f)]
    [InlineData(1f, 0.333f, 0.334f, 0.333f)] // short trips: fades shrink to a third each
    [InlineData(30f, 0.4f, 9.2f, 0.4f)]    // clamped to 10 s
    public void Timing_FadeCardFade_AddsUpToTheTravelTime(float time, float fadeOut, float hold, float fadeIn)
    {
        var r = Ferry with { TravelTime = time };
        (float o, float h, float i) = TravelRoutes.Timing(r);
        float total = TravelRoutes.CardSeconds(r);
        Assert.Equal(total, o + h + i, 3);
        Assert.Equal(fadeOut, o, 2);
        Assert.Equal(fadeIn, i, 2);
        Assert.Equal(hold, h, 2);
        Assert.Equal(TravelRoutes.DefaultTime, TravelRoutes.CardSeconds(Ferry with { TravelTime = float.NaN }));
    }

    [Fact]
    public void Words_DependOnTheVehicleOnly()
    {
        Assert.Equal("Sailing to The Harbor\u2026", TravelRoutes.CardText(TravelVehicle.Boat, "The Harbor"));
        Assert.Equal("[E] Sail to The Harbor", TravelRoutes.PromptText(TravelVehicle.Boat, "The Harbor"));
        Assert.Equal("Riding to Millbrook\u2026", TravelRoutes.CardText(TravelVehicle.Cart, "Millbrook"));
        Assert.Equal("[E] Ride to Millbrook", TravelRoutes.PromptText(TravelVehicle.Cart, "Millbrook"));
    }

    [Fact]
    public void Validate_AcceptsTheFerry_AndStopsNeedNoExit()
    {
        (List<AreaDef> areas, Dictionary<string, MapData> maps) = Tiny();
        Assert.Empty(WorldDef.Validate("port", areas, a => maps[a.Id], new[] { Ferry }));
        // Without the route the stop markers are orphans.
        List<string> orphans = WorldDef.Validate("port", areas, a => maps[a.Id]);
        Assert.Contains(orphans, e => e.Contains("port: map marker '5' has no exit") && e.Contains("not a travel stop"));
    }

    [Fact]
    public void Validate_RejectsBadRoutes()
    {
        (List<AreaDef> areas, Dictionary<string, MapData> maps) = Tiny();
        List<string> E(params TravelRouteDef[] routes) => TravelRoutes.Validate(routes, areas, a => maps[a.Id]);

        Assert.Contains(E(Ferry with { B = new TravelStop("nowhere", '1') }), e => e.Contains("area 'nowhere' doesn't exist"));
        Assert.Contains(E(Ferry with { B = new TravelStop("island", '7') }), e => e.Contains("marker '7' is not in the map"));
        Assert.Contains(E(Ferry with { B = new TravelStop("island", 'x') }), e => e.Contains("is not 1-9"));
        Assert.Contains(E(Ferry with { B = new TravelStop("port", '5') }), e => e.Contains("both stops are in 'port'"));
        Assert.Contains(E(Ferry with { TravelTime = 0.2f }), e => e.Contains("travel time"));
        Assert.Contains(E(Ferry with { Cost = -1 }), e => e.Contains("negative"));
        Assert.Contains(E(Ferry with { Id = "" }), e => e.Contains("no id"));
        Assert.Contains(E(Ferry, Ferry), e => e.Contains("Duplicate travel route id 'ferry'"));
        Assert.Contains(E(Ferry, Ferry with { Id = "other" }), e => e.Contains("also a stop of route 'ferry'"));
        // A stop that is also an exit of its area.
        var withExit = new List<AreaDef> { new("port", "Port", new[] { new AreaExitDef("gate", '5', "island", "x") }), areas[1] };
        Assert.Contains(TravelRoutes.Validate(new[] { Ferry }, withExit, a => maps[a.Id]), e => e.Contains("is also exit 'gate'"));
        // A boat stop inland; a cart may stop there.
        var inland = new Dictionary<string, MapData>(maps) { ["island"] = MapData.Parse("w11w\nw..w\nwwww\n") };
        Assert.Contains(TravelRoutes.Validate(new[] { Ferry }, areas, a => inland[a.Id]), e => e.Contains("must be on a dock or next to water"));
        Assert.Empty(TravelRoutes.Validate(new[] { Ferry with { Vehicle = TravelVehicle.Cart } }, areas, a => inland[a.Id]));
    }

    [Fact]
    public void Saves_AfterATrip_RoundTripTheNewAreaAndSpot()
    {
        (_, Dictionary<string, MapData> maps) = Tiny();
        var trip = TravelRoutes.Resolve(new[] { Ferry }, id => maps.GetValueOrDefault(id), "port", '5')!.Value;
        Vector2 spot = MapData.CellToWorld(trip.Arrival.X, trip.Arrival.Y);
        var w = new WorldState { CurrentArea = trip.To.Area };
        w.Area("port").Visited = true;
        w.Area("island").Visited = true;
        var save = new SaveGameData { Area = trip.To.Area, World = w.ToSave() };
        save.Player.X = spot.X;
        save.Player.Y = spot.Y;
        Assert.True(SaveSerializer.TryFromJson(SaveSerializer.ToJson(save), out SaveGameData? back, out string err), err);
        Assert.Equal("island", back!.Area);
        var pos = new Vector2(back.Player.X, back.Player.Y);
        Assert.Equal(pos, AreaTransitions.SafePosition(maps["island"], pos)); // the dock spot fits, so it is kept
    }

    // --- the shipped boat -------------------------------------------------------------------------------------------

    [Fact]
    public void Shipped_BoatLinksTheVillageDockAndTheHarbor_BothWays()
    {
        (WorldDef world, List<AreaDef> areas, Dictionary<string, MapData> maps, Dictionary<string, string> paths) = ShippedWorld.Load();
        TravelRouteDef boat = Assert.Single(world.Routes);
        Assert.Equal("village_harbor", boat.Id);
        Assert.Equal(TravelVehicle.Boat, boat.Vehicle);
        Assert.Equal(0, boat.Cost); // free for now
        Assert.InRange(boat.TravelTime, 2f, 3f);
        Assert.Equal("data/maps/harbor.txt", paths["harbor"]);
        Assert.Empty(TravelRoutes.Validate(world.Routes, areas, a => maps[a.Id]));

        var there = TravelRoutes.Resolve(world.Routes, id => maps.GetValueOrDefault(id), "village", '5')!.Value;
        Assert.Equal("harbor", there.To.Area);
        Assert.True(maps["harbor"].IsDeck(there.Arrival.X, there.Arrival.Y), "arrive on the harbor's pier");
        var back = TravelRoutes.Resolve(world.Routes, id => maps.GetValueOrDefault(id), "harbor", '1')!.Value;
        Assert.Equal("village", back.To.Area);
        Assert.True(maps["village"].IsDeck(back.Arrival.X, back.Arrival.Y), "arrive on the Village's pier");
        Assert.Equal("The Harbor", areas.Single(a => a.Id == "harbor").DisplayName);
    }

    [Fact]
    public void Shipped_HarborIsItsOwnRegion_WithEnemiesAndAStart()
    {
        (WorldDef world, _, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        WorldLayout layout = WorldLayout.Build(world, maps, out List<string> errors);
        Assert.Empty(errors);
        Assert.Equal(new[] { "harbor" }, layout.LoadSet("harbor"));
        Assert.NotEqual(layout.ComponentOf("village"), layout.ComponentOf("harbor"));
        MapData harbor = maps["harbor"];
        Assert.InRange(harbor.EnemySpawns.Count, 2, 5);
        Assert.NotNull(harbor.PlayerStart); // fallback spot for a save that no longer fits
        Assert.Contains(harbor.Objects, o => o.Kind == 'B'); // a boat at the pier
        Assert.Contains(maps["village"].Objects, o => o.Kind == 'B');
    }

    [Fact]
    public void Shipped_RowboatsSitAlongsideThePier_OneCellEastOfTheStop()
    {
        // Village marker 5 and Harbor marker 1: hull is 2 wide, one water cell east of the pier end, same row as the stop.
        (_, _, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        AssertAlongside(maps["village"], '5');
        AssertAlongside(maps["harbor"], '1');
    }

    static void AssertAlongside(MapData map, char marker)
    {
        MapObject boat = Assert.Single(map.Objects, o => o.Kind == 'B');
        Assert.Equal((2, 1), (boat.Width, boat.Height));
        var cells = map.ExitCells(marker);
        Assert.Equal(cells.Max(c => c.X) + 2, boat.X);
        Assert.Contains(cells, c => c.Y == boat.Y);
        Assert.True(map.IsWater(boat.X - 1, boat.Y));
        for (int x = boat.X; x < boat.X + boat.Width; x++)
            Assert.Equal('~', map.FloorGlyphAt(x, boat.Y));
    }

    [Theory]
    [InlineData("village")]
    [InlineData("east_meadow")]
    [InlineData("harbor")]
    public void Shipped_OutdoorLetters_AllHaveArtOfTheRightSize(string id)
    {
        (_, _, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        string set = RepoFiles.Read("resources/props/gridwright_props.tres");
        var sizes = new Dictionary<char, (int, int)>();
        foreach (Match m in Regex.Matches(set, "path=\"res://(resources/props/[^\"]+)\""))
        {
            string text = RepoFiles.Read(m.Groups[1].Value);
            char glyph = Regex.Match(text, "Glyph = \"(.)\"").Groups[1].Value[0];
            var fp = Regex.Match(text, "Footprint = Vector2i\\((\\d+), (\\d+)\\)");
            Assert.False(sizes.ContainsKey(glyph), $"letter '{glyph}' used twice in the outdoor set");
            sizes[glyph] = fp.Success ? (int.Parse(fp.Groups[1].Value), int.Parse(fp.Groups[2].Value)) : (1, 1);
        }
        MapData map = maps[id];
        foreach (MapProp p in map.Props) Assert.True(sizes.TryGetValue(p.Kind, out var s1) && s1 == (1, 1), $"{id}: prop '{p.Kind}'");
        foreach (MapObject o in map.Objects)
            Assert.True(sizes.TryGetValue(o.Kind, out var s2) && s2 == (o.Width, o.Height), $"{id}: object '{o.Kind}' {o.Width}x{o.Height}");
    }

    [Theory]
    [InlineData("village")]
    [InlineData("harbor")]
    public void Shipped_BoatsAndBuoysFloat_AndNothingElseStandsInTheWater(string id)
    {
        (_, _, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        MapData m = maps[id];
        foreach (MapObject o in m.Objects)
        {
            bool floats = o.Kind is 'B' or 'U';
            for (int y = o.Y; y < o.Y + o.Height; y++)
            for (int x = o.X; x < o.X + o.Width; x++)
                Assert.True((m.FloorGlyphAt(x, y) == '~') == floats, $"{id}: '{o.Kind}' at ({x},{y}) floor '{m.FloorGlyphAt(x, y)}'");
        }
        foreach (MapProp p in m.Props) Assert.NotEqual('~', m.FloorGlyphAt(p.X, p.Y));
    }

    [Fact]
    public void HarborFloorTiles_MatchTheSheet_AndTheTileSetHasThem()
    {
        using JsonDocument d = JsonDocument.Parse(RepoFiles.Read("art/gridwright/harbor/Sheets/floors_2x.json"));
        JsonElement sprites = d.RootElement.GetProperty("sprites");
        for (int v = 0; v < 3; v++)
        {
            JsonElement r = sprites.GetProperty($"floor_water_0{v + 1}");
            Assert.Equal(new TileRef(GridwrightTiles.HarborFloorSource, r.GetProperty("x").GetInt32() / 64, r.GetProperty("y").GetInt32() / 32),
                GridwrightTiles.Water(v));
        }
        string tileset = RepoFiles.Read("resources/tilesets/gridwright_2x.tres");
        Assert.Contains("path=\"res://art/gridwright/harbor/Sheets/floors_2x.png\"", tileset);
        Assert.Contains($"sources/{GridwrightTiles.HarborFloorSource} = SubResource(\"TileSetAtlasSource_harbor_floors\")", tileset);
    }

    /// <summary>Decks draw on the floor layer's water and under every shadow (static check of the sources).</summary>
    [Fact]
    public void DeckZ_IsBetweenTheFloorAndTheShadows()
    {
        int Const(string file, string pattern) => int.Parse(Regex.Match(RepoFiles.Read(file), pattern).Groups[1].Value);
        int deck = Const("src/Nodes/LevelBuilder.cs", @"const int DeckZ = (-?\d+);");
        int cover = Const("src/Nodes/LevelBuilder.cs", @"const int LandCoverZ = (-?\d+);");
        int prop = Const("src/Nodes/Visual/PropInstance.cs", @"const int ShadowZ = (-?\d+);");
        int floor = Const("scenes/levels/TestLevel.tscn", @"name=""Floor""[^\[]*?z_index = (-?\d+)");
        Assert.True(floor < deck && deck < cover && cover < prop);
        Assert.Contains("Decks = ExtResource(", RepoFiles.Read("scenes/levels/TestLevel.tscn"));
    }

    [Fact]
    public void ShippedRowboat_IsStillAndBobs_NotARowingLoop()
    {
        string tres = RepoFiles.Read("resources/props/harbor/rowboat_se.tres");
        Assert.Contains("Bob = 2", tres);
        Assert.DoesNotContain("Frames =", tres); // one still frame; oars would row if the pack's f1..f4 looped
        string buoy = RepoFiles.Read("resources/props/harbor/buoy.tres");
        Assert.Contains("Frames =", buoy);
        Assert.DoesNotContain("Bob =", buoy);
    }
}
