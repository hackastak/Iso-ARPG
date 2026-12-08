using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Core.Events;
using Game.Core.Quests;
using Game.Core.Save;
using Game.Core.World;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Tracked quest, objective targets, the area graph, marker/compass placement, and save v6 (GD-18).</summary>
public class ObjectiveTrackingTests
{
    // --- the shipped world -------------------------------------------------------------------------------------------

    private sealed record Shipped(WorldDef World, WorldLayout Layout, AreaGraph Graph, TargetIndex Index);

    private static Shipped LoadShipped()
    {
        (WorldDef world, _, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        WorldLayout layout = WorldLayout.Build(world, maps, out List<string> errors);
        Assert.Empty(errors);
        return new Shipped(world, layout, new AreaGraph(world), new TargetIndex(layout, Placed("Npcs", "resources/npcs"), Placed("Chests", "resources/chests")));
    }

    /// <summary>NPCs or chests standing in the shipped areas, with their ids read from their own resources.</summary>
    private static List<PlacedObject> Placed(string key, string dir)
    {
        var idByPath = new Dictionary<string, string>();
        foreach (string f in System.IO.Directory.GetFiles(RepoFiles.GamePath(dir), "*.tres"))
            idByPath[dir + "/" + System.IO.Path.GetFileName(f)] = Tres.Str(Tres.Read(dir + "/" + System.IO.Path.GetFileName(f)).Main, "Id");
        var list = new List<PlacedObject>();
        foreach (string f in System.IO.Directory.GetFiles(RepoFiles.GamePath("resources/world/areas"), "*.tres"))
        {
            Tres t = Tres.Read("resources/world/areas/" + System.IO.Path.GetFileName(f));
            string area = Tres.Str(t.Main, "Id");
            foreach (string sid in Tres.SubIds(t.Main, key))
            {
                var p = t.Subs[sid];
                string id = Tres.ExtIds(p, key == "Npcs" ? "Npc" : "Chest").Select(i => idByPath.GetValueOrDefault(t.Ext[i], "")).First();
                list.Add(new PlacedObject(area, id, Tres.Int(p, "CellX", 0), Tres.Int(p, "CellY", 0)));
            }
        }
        return list;
    }

    private static Vector2 WorldOf(WorldLayout l, string area, int x, int y)
    {
        (int wx, int wy) = l.ToWorldCell(area, x, y);
        return MapData.CellToWorld(wx, wy);
    }

    // --- area graph --------------------------------------------------------------------------------------------------

    [Fact]
    public void AreaGraph_ShippedWorld_RoutesThroughJoinsDoorsAndTheBoat()
    {
        Shipped s = LoadShipped();
        IReadOnlyList<Hop> toHarbor = s.Graph.Route("village", "harbor")!;
        Assert.Single(toHarbor);
        Assert.Equal(new Hop("village", '5', "harbor", HopKind.Dock, "village_harbor"), toHarbor[0]);

        IReadOnlyList<Hop> meadow = s.Graph.Route("east_meadow", "harbor")!;
        Assert.Equal(new[] { HopKind.Seamless, HopKind.Dock }, meadow.Select(h => h.Kind));
        Assert.Equal(new[] { "east_meadow", "village" }, meadow.Select(h => h.From));

        IReadOnlyList<Hop> fromCottage = s.Graph.Route("cottage", "harbor")!;
        Assert.Equal(new[] { HopKind.Edge, HopKind.Dock }, fromCottage.Select(h => h.Kind)); // out the doorway, then the boat
        Assert.Equal("cottage", fromCottage[0].From);

        IReadOnlyList<Hop> intoCottage = s.Graph.Route("harbor", "cottage")!;
        Assert.Equal(new[] { HopKind.Dock, HopKind.Door }, intoCottage.Select(h => h.Kind));
        Assert.Equal('1', intoCottage[0].Marker); // the Harbor end of the boat route

        Assert.Empty(s.Graph.Route("village", "village")!);
        Assert.Null(s.Graph.Route("village", "nowhere"));
        Assert.Null(s.Graph.Route("nowhere", "village"));
    }

    [Fact]
    public void AreaGraph_ShippedWorld_EveryAreaReachesEveryOther()
    {
        Shipped s = LoadShipped();
        foreach (AreaDef a in s.World.Areas)
        foreach (AreaDef b in s.World.Areas)
            Assert.True(s.Graph.Route(a.Id, b.Id) != null, $"no route {a.Id} -> {b.Id}");
    }

    private static WorldDef Chain(bool shortcut, bool island = false)
    {
        AreaExitDef E(string name, char m, string to, string back, ExitUse use = ExitUse.Walk) => new(name, m, to, back, false, use);
        var a = new AreaDef("a", "A", new[] { E("ab", '1', "b", "ba"), E("ad", '2', "d", "da") }.Where(e => shortcut || e.TargetArea != "d").ToList());
        var b = new AreaDef("b", "B", new[] { E("ba", '1', "a", "ab"), E("bc", '2', "c", "cb") });
        var c = new AreaDef("c", "C", new[] { E("cb", '1', "b", "bc"), E("cd", '2', "d", "dc") });
        var d = new AreaDef("d", "D", new[] { E("dc", '1', "c", "cd") }.Concat(shortcut ? new[] { E("da", '2', "a", "ad") } : new AreaExitDef[0]).ToList());
        var areas = new List<AreaDef> { a, b, c, d };
        if (island) areas.Add(new AreaDef("lonely", "Lonely", new List<AreaExitDef>()));
        return new WorldDef("a", areas);
    }

    [Fact]
    public void AreaGraph_TakesTheFewestHops_AndReportsUnreachable()
    {
        Assert.Equal(new[] { "d" }, new AreaGraph(Chain(shortcut: true)).Route("a", "d")!.Select(h => h.To));
        Assert.Equal(new[] { "b", "c", "d" }, new AreaGraph(Chain(shortcut: false)).Route("a", "d")!.Select(h => h.To));
        Assert.Null(new AreaGraph(Chain(false, island: true)).Route("a", "lonely"));
    }

    [Fact]
    public void AreaGraph_TravelRoutesWorkBothWays_AndIgnoreUnknownAreas()
    {
        var world = new WorldDef("a", new[] { new AreaDef("a", "A", new List<AreaExitDef>()), new AreaDef("b", "B", new List<AreaExitDef>()) },
            new[] { new TravelRouteDef("r", new TravelStop("a", '4'), new TravelStop("b", '6')), new TravelRouteDef("bad", new TravelStop("a", '1'), new TravelStop("ghost", '1')) });
        var g = new AreaGraph(world);
        Assert.Equal(new Hop("a", '4', "b", HopKind.Dock, "r"), g.Route("a", "b")!.Single());
        Assert.Equal(new Hop("b", '6', "a", HopKind.Dock, "r"), g.Route("b", "a")!.Single());
        Assert.Null(g.Route("a", "ghost"));
    }

    // --- target resolution -------------------------------------------------------------------------------------------

    [Fact]
    public void Defaults_TalkToUsesTheNpcPlacement_ReachAreaTheArea_KillCountItsAreaFilter_CollectNothing()
    {
        Shipped s = LoadShipped();
        Assert.Equal(new ObjectiveTarget("harbor", (11, 3)), ObjectiveTargets.Resolve(new ObjectiveDef(ObjectiveKind.TalkTo, "test_dockhand"), s.Index));
        Assert.Equal(new ObjectiveTarget("east_meadow"), ObjectiveTargets.Resolve(new ObjectiveDef(ObjectiveKind.ReachArea, "east_meadow"), s.Index));
        Assert.Equal(new ObjectiveTarget("harbor"), ObjectiveTargets.Resolve(new ObjectiveDef(ObjectiveKind.KillCount, "bandit", 3, "harbor"), s.Index));
        Assert.Null(ObjectiveTargets.Resolve(new ObjectiveDef(ObjectiveKind.KillCount, "bandit", 3), s.Index)); // spawns anywhere: unknown
        Assert.Null(ObjectiveTargets.Resolve(new ObjectiveDef(ObjectiveKind.CollectItem, "flint", 2, "harbor"), s.Index));
        Assert.Null(ObjectiveTargets.Resolve(new ObjectiveDef(ObjectiveKind.TalkTo, "nobody"), s.Index));
        Assert.Null(ObjectiveTargets.Resolve(new ObjectiveDef(ObjectiveKind.ReachArea, "nowhere"), s.Index));
    }

    [Fact]
    public void Explicit_ObjectMarkerCellAndArea_WinOverTheDefaults()
    {
        Shipped s = LoadShipped();
        ObjectiveTarget? T(ObjectiveDef o) => ObjectiveTargets.Resolve(o, s.Index);
        string chest = Placed("Chests", "resources/chests").First(c => c.Area == "harbor").Id;

        // Collect items has no default, but an explicit chest or NPC works.
        Assert.Equal(new ObjectiveTarget("harbor", (13, 4)), T(new ObjectiveDef(ObjectiveKind.CollectItem, "flint", 1, Aim: new ObjectiveAim(Object: chest))));
        Assert.Equal(new ObjectiveTarget("harbor", (11, 3)), T(new ObjectiveDef(ObjectiveKind.CollectItem, "flint", 1, Aim: new ObjectiveAim("harbor", Object: "test_dockhand"))));
        Assert.Null(T(new ObjectiveDef(ObjectiveKind.CollectItem, "flint", 1, Aim: new ObjectiveAim("village", Object: "test_dockhand")))); // not in the village

        // A marker: the middle cell of the Village's boat stop (5), the area from the aim or the objective.
        (int X, int Y)? stop = s.Index.MarkerCell("village", '5');
        Assert.NotNull(stop);
        Assert.Equal(new ObjectiveTarget("village", stop), T(new ObjectiveDef(ObjectiveKind.ReachArea, "harbor", Aim: new ObjectiveAim("village", Marker: "5"))));
        Assert.Equal(new ObjectiveTarget("village", stop), T(new ObjectiveDef(ObjectiveKind.CollectItem, "flint", 1, "village", Aim: new ObjectiveAim(Marker: "5"))));
        Assert.Null(T(new ObjectiveDef(ObjectiveKind.ReachArea, "harbor", Aim: new ObjectiveAim("village", Marker: "9"))));

        // A cell: in the aim's area, else the objective's (ReachArea: its target).
        Assert.Equal(new ObjectiveTarget("village", (4, 6)), T(new ObjectiveDef(ObjectiveKind.KillCount, "bandit", 1, "harbor", Aim: new ObjectiveAim("village", 4, 6))));
        Assert.Equal(new ObjectiveTarget("harbor", (2, 2)), T(new ObjectiveDef(ObjectiveKind.KillCount, "bandit", 1, "harbor", Aim: new ObjectiveAim(X: 2, Y: 2))));
        Assert.Equal(new ObjectiveTarget("east_meadow", (3, 3)), T(new ObjectiveDef(ObjectiveKind.ReachArea, "east_meadow", Aim: new ObjectiveAim(X: 3, Y: 3))));
        Assert.Null(T(new ObjectiveDef(ObjectiveKind.CollectItem, "flint", 1, Aim: new ObjectiveAim(X: 3, Y: 3)))); // no area to look in

        // Just an area, overriding the Area filter.
        Assert.Equal(new ObjectiveTarget("village"), T(new ObjectiveDef(ObjectiveKind.KillCount, "bandit", 1, "harbor", Aim: new ObjectiveAim("village"))));
    }

    [Fact]
    public void ValidateTargets_FlagsAimsTheWorldCannotResolve()
    {
        Shipped s = LoadShipped();
        QuestDef Q(ObjectiveAim aim, string area = "harbor") => new("q", "Q", "", new[] { new ObjectiveDef(ObjectiveKind.CollectItem, "flint", 1, area, Aim: aim) }, new RewardDef[0]);
        Assert.Empty(ObjectiveTargets.Validate(new[] { Q(new ObjectiveAim(Object: "test_dockhand")), Q(new ObjectiveAim("village", Marker: "5")), Q(new ObjectiveAim(X: 1, Y: 1)) }, s.Index));
        Assert.Single(ObjectiveTargets.Validate(new[] { Q(new ObjectiveAim(Object: "ghost")) }, s.Index));
        Assert.Single(ObjectiveTargets.Validate(new[] { Q(new ObjectiveAim("village", Marker: "9")) }, s.Index));
        Assert.Single(ObjectiveTargets.Validate(new[] { Q(new ObjectiveAim(X: 500, Y: 1)) }, s.Index));
        Assert.Single(ObjectiveTargets.Validate(new[] { Q(new ObjectiveAim("nowhere")) }, s.Index));
        Assert.Single(ObjectiveTargets.Validate(new[] { Q(new ObjectiveAim(X: 1, Y: 1), area: "") }, s.Index));
        Assert.Empty(ObjectiveTargets.Validate(new[] { Q(new ObjectiveAim()) }, s.Index)); // no aim = defaults, nothing to check
    }

    [Fact]
    public void QuestValidation_ChecksTheShapeOfAnAim()
    {
        List<string> Errors(ObjectiveAim aim) => QuestValidation.Validate(
            new[] { new QuestDef("q", "Q", "", new[] { new ObjectiveDef(ObjectiveKind.CollectItem, "flint", 1, Aim: aim) }, new RewardDef[0]) }, new ChapterDef[0]);
        Assert.Empty(Errors(new ObjectiveAim("harbor", 1, 2)));
        Assert.Empty(Errors(new ObjectiveAim(Marker: "7")));
        Assert.Contains(Errors(new ObjectiveAim(X: 1)), e => e.Contains("both X and Y"));
        Assert.Contains(Errors(new ObjectiveAim(X: -1, Y: 2)), e => e.Contains("negative"));
        Assert.Contains(Errors(new ObjectiveAim(Marker: "0")), e => e.Contains("1-9"));
        Assert.Contains(Errors(new ObjectiveAim(Marker: "12")), e => e.Contains("1-9"));
        Assert.Contains(Errors(new ObjectiveAim(Object: "a", Marker: "1")), e => e.Contains("pick one"));
        Assert.Contains(Errors(new ObjectiveAim(Object: "a", X: 1, Y: 1)), e => e.Contains("pick one"));
    }

    // --- placing the marker ------------------------------------------------------------------------------------------

    private static readonly string[] VillageSet = { "village", "east_meadow" };

    [Fact]
    public void Locate_TargetCellInALoadedArea_IsMarkedOnTheCell()
    {
        Shipped s = LoadShipped();
        Guide g = ObjectiveGuidance.Locate(new ObjectiveTarget("harbor", (11, 3)), s.Layout, s.Graph, "harbor", new[] { "harbor" }, Vector2.Zero)!;
        Assert.Equal(GuideKind.Target, g.Kind);
        Assert.Null(g.Hop);
        Assert.Equal(WorldOf(s.Layout, "harbor", 11, 3), g.World);

        // A cell in the loaded seamless neighbour is marked directly too (no exit in between).
        Guide meadow = ObjectiveGuidance.Locate(new ObjectiveTarget("east_meadow", (13, 14)), s.Layout, s.Graph, "village", VillageSet, Vector2.Zero)!;
        Assert.Equal(GuideKind.Target, meadow.Kind);
        Assert.Equal(WorldOf(s.Layout, "east_meadow", 13, 14), meadow.World);
    }

    [Fact]
    public void Locate_TargetInAnotherArea_PointsAtTheNextExit()
    {
        Shipped s = LoadShipped();
        // Village -> Harbor: the boat stop.
        Guide g = ObjectiveGuidance.Locate(new ObjectiveTarget("harbor", (11, 3)), s.Layout, s.Graph, "village", VillageSet, Vector2.Zero)!;
        Assert.Equal(GuideKind.Exit, g.Kind);
        Assert.Equal(HopKind.Dock, g.Hop!.Kind);
        Assert.Equal('5', g.Hop.Marker);
        Assert.Contains(g.World, s.Layout.MapOf("village").ExitCells('5').Select(c => WorldOf(s.Layout, "village", c.X, c.Y)));
        Assert.Equal("harbor", g.TargetArea);

        // From the meadow the join is skipped over: the village (loaded next door) already holds the next exit, the boat stop.
        Guide fromMeadow = ObjectiveGuidance.Locate(new ObjectiveTarget("harbor", (11, 3)), s.Layout, s.Graph, "east_meadow", VillageSet, Vector2.Zero)!;
        Assert.Equal(g.World, fromMeadow.World);
        Assert.Equal("village", fromMeadow.Hop!.From);

        // With only the meadow loaded, the join itself is the exit.
        Guide join = ObjectiveGuidance.Locate(new ObjectiveTarget("harbor", (11, 3)), s.Layout, s.Graph, "east_meadow", new[] { "east_meadow" }, Vector2.Zero)!;
        Assert.Equal(HopKind.Seamless, join.Hop!.Kind);

        // From a cottage interior (alone on the grid): its doorway.
        Guide inside = ObjectiveGuidance.Locate(new ObjectiveTarget("harbor", (11, 3)), s.Layout, s.Graph, "cottage", new[] { "cottage" }, Vector2.Zero)!;
        Assert.Equal("cottage", inside.Hop!.From);
        Assert.Equal(HopKind.Edge, inside.Hop.Kind);

        // From the Harbor to a cottage: the boat stop there; from the village: the cottage door.
        Assert.Equal(HopKind.Dock, ObjectiveGuidance.Locate(new ObjectiveTarget("cottage"), s.Layout, s.Graph, "harbor", new[] { "harbor" }, Vector2.Zero)!.Hop!.Kind);
        Guide door = ObjectiveGuidance.Locate(new ObjectiveTarget("cottage"), s.Layout, s.Graph, "village", VillageSet, Vector2.Zero)!;
        Assert.Equal(HopKind.Door, door.Hop!.Kind);
        Assert.Equal('2', door.Hop.Marker);
    }

    [Fact]
    public void Locate_NothingToPointAt_ReturnsNull()
    {
        Shipped s = LoadShipped();
        // The area you are already in, with no cell.
        Assert.Null(ObjectiveGuidance.Locate(new ObjectiveTarget("harbor"), s.Layout, s.Graph, "harbor", new[] { "harbor" }, Vector2.Zero));
        // Unknown areas.
        Assert.Null(ObjectiveGuidance.Locate(new ObjectiveTarget("nowhere"), s.Layout, s.Graph, "harbor", new[] { "harbor" }, Vector2.Zero));
        Assert.Null(ObjectiveGuidance.Locate(new ObjectiveTarget("harbor"), s.Layout, s.Graph, "nowhere", new[] { "harbor" }, Vector2.Zero));
    }

    [Fact]
    public void Locate_WideExit_PicksTheCellNearestThePlayer()
    {
        Shipped s = LoadShipped();
        var cells = s.Layout.MapOf("village").ExitCells('1').Select(c => WorldOf(s.Layout, "village", c.X, c.Y)).ToList();
        Assert.True(cells.Count > 1);
        var target = new ObjectiveTarget("east_meadow");
        Vector2 top = cells.OrderBy(c => c.Y).First(), bottom = cells.OrderBy(c => c.Y).Last();
        Assert.Equal(top, ObjectiveGuidance.Locate(target, s.Layout, s.Graph, "village", new[] { "village" }, top + new Vector2(0, -40))!.World);
        Assert.Equal(bottom, ObjectiveGuidance.Locate(target, s.Layout, s.Graph, "village", new[] { "village" }, bottom + new Vector2(0, 40))!.World);
    }

    [Fact]
    public void TileDistance_CountsMapTiles()
    {
        Assert.Equal(0f, ObjectiveGuidance.TileDistance(MapData.CellToWorld(3, 3), MapData.CellToWorld(3, 3)), 3);
        Assert.Equal(5f, ObjectiveGuidance.TileDistance(MapData.CellToWorld(0, 0), MapData.CellToWorld(5, 0)), 3);
        Assert.Equal(5f, ObjectiveGuidance.TileDistance(MapData.CellToWorld(2, 7), MapData.CellToWorld(2, 2)), 3);
        Assert.Equal(5f, ObjectiveGuidance.TileDistance(MapData.CellToWorld(0, 0), MapData.CellToWorld(3, 4)), 3);
    }

    // --- compass -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Compass_OnScreen_IsLeftAlone()
    {
        CompassPoint p = CompassMath.Clamp(new Vector2(300, 200), new Vector2(800, 600), 40);
        Assert.False(p.OffScreen);
        Assert.Equal(new Vector2(300, 200), p.Position);
        Assert.False(CompassMath.Clamp(new Vector2(400, 300), new Vector2(800, 600), 40).OffScreen); // exactly the centre
        Assert.False(CompassMath.Clamp(new Vector2(759, 300), new Vector2(800, 600), 40).OffScreen); // just inside the margin
    }

    [Fact]
    public void Compass_OffScreen_ClampsToTheMarginAndPointsAtTheMarker()
    {
        var vp = new Vector2(800, 600);
        CompassPoint right = CompassMath.Clamp(new Vector2(2000, 300), vp, 40);
        Assert.True(right.OffScreen);
        Assert.Equal(760f, right.Position.X, 2);
        Assert.Equal(300f, right.Position.Y, 2);
        Assert.Equal(0f, right.Angle, 3);

        CompassPoint up = CompassMath.Clamp(new Vector2(400, -900), vp, 40);
        Assert.Equal(40f, up.Position.Y, 2);
        Assert.Equal(400f, up.Position.X, 2);
        Assert.Equal(-MathF.PI / 2, up.Angle, 3);

        // A diagonal ends on the margin rectangle, on the line to the marker.
        Vector2 target = new(1800, 1500);
        CompassPoint diag = CompassMath.Clamp(target, vp, 40);
        Assert.True(diag.OffScreen);
        Assert.InRange(diag.Position.X, 40f - 0.01f, 760f + 0.01f);
        Assert.InRange(diag.Position.Y, 40f - 0.01f, 560f + 0.01f);
        Assert.True(MathF.Abs(diag.Position.X - 760f) < 0.01f || MathF.Abs(diag.Position.Y - 560f) < 0.01f);
        Vector2 d1 = Vector2.Normalize(diag.Position - new Vector2(400, 300)), d2 = Vector2.Normalize(target - new Vector2(400, 300));
        Assert.Equal(d2.X, d1.X, 3);
        Assert.Equal(d2.Y, d1.Y, 3);

        // A viewport smaller than the margin still gives a finite point.
        CompassPoint tiny = CompassMath.Clamp(new Vector2(500, 500), new Vector2(50, 50), 40);
        Assert.True(float.IsFinite(tiny.Position.X) && float.IsFinite(tiny.Position.Y));
    }

    // --- tracked quest -----------------------------------------------------------------------------------------------

    private static QuestDef Q(string id, params ObjectiveDef[] objectives) =>
        new(id, id.ToUpperInvariant(), "", objectives.Length > 0 ? objectives : new[] { new ObjectiveDef(ObjectiveKind.TalkTo, "npc_" + id) }, new RewardDef[0]);

    private static (QuestLog Log, QuestTracking Tr) Setup(params string[] ids)
        => (new QuestLog(ids.Select(i => Q(i))), new QuestTracking());

    private static void Start(QuestLog log, QuestTracking tr, string id) => tr.Apply(log.Start(id));

    [Fact]
    public void Tracking_TheNewestStartedQuestIsTracked()
    {
        (QuestLog log, QuestTracking tr) = Setup("a", "b", "c");
        Assert.Null(tr.TrackedId);
        Start(log, tr, "a");
        Assert.Equal("a", tr.TrackedId);
        Start(log, tr, "b");
        Assert.Equal("b", tr.TrackedId);
        Assert.Equal(new[] { "b", "a" }, tr.Order);
    }

    [Fact]
    public void Tracking_PlayerPicksAnActiveQuest_NotOthers()
    {
        (QuestLog log, QuestTracking tr) = Setup("a", "b", "c");
        Start(log, tr, "a");
        Start(log, tr, "b");
        Assert.True(tr.Track(log, "a"));
        Assert.Equal("a", tr.TrackedId);
        Assert.False(tr.Track(log, "c")); // not started
        Assert.False(tr.Track(log, "ghost"));
        Assert.Equal("a", tr.TrackedId);
        log.Handle(new TalkedTo("npc_a"));
        tr.Apply(new List<QuestUpdate>()); // nothing to apply
        Assert.False(tr.Track(log, "a")); // completed now
    }

    [Fact]
    public void Tracking_WhenTheTrackedQuestCompletes_FallsBackToTheMostRecentOther()
    {
        (QuestLog log, QuestTracking tr) = Setup("a", "b", "c");
        Start(log, tr, "a");
        Start(log, tr, "b");
        Start(log, tr, "c");
        Assert.True(tr.Track(log, "a")); // order: a, c, b
        tr.Apply(log.Handle(new TalkedTo("npc_a")));
        Assert.Equal("c", tr.TrackedId);
        tr.Apply(log.Handle(new TalkedTo("npc_c")));
        Assert.Equal("b", tr.TrackedId);
        tr.Apply(log.Handle(new TalkedTo("npc_b")));
        Assert.Null(tr.TrackedId);
    }

    [Fact]
    public void Tracking_ACompletedQuestThatWasNotTracked_JustDropsOut()
    {
        (QuestLog log, QuestTracking tr) = Setup("a", "b");
        Start(log, tr, "a");
        Start(log, tr, "b");
        tr.Apply(log.Handle(new TalkedTo("npc_a")));
        Assert.Equal("b", tr.TrackedId);
        Assert.Equal(new[] { "b" }, tr.Order);
    }

    [Fact]
    public void Tracking_AQuestThatStartsAlreadyDone_IsNotTracked()
    {
        var log = new QuestLog(new[] { Q("a"), new QuestDef("instant", "Instant", "", new[] { new ObjectiveDef(ObjectiveKind.CollectItem, "x") }, new RewardDef[0]) });
        var tr = new QuestTracking();
        tr.Apply(log.Start("a"));
        log.Handle(new ItemPickedUp("x", 1)); // pickups before the quest starts don't count, so this stays active
        tr.Apply(log.Start("instant"));
        Assert.Equal("instant", tr.TrackedId);

        // Started then completed in one batch ends with the earlier quest tracked.
        var done = new QuestUpdate[] { new(QuestUpdateKind.Started, Q("z")), new(QuestUpdateKind.Completed, Q("z")) };
        tr.Apply(done);
        Assert.Equal("instant", tr.TrackedId);
    }

    [Fact]
    public void Tracking_NextCyclesThroughActiveQuestsInLogOrder_AndWraps()
    {
        (QuestLog log, QuestTracking tr) = Setup("a", "b", "c");
        Assert.Null(tr.Next(log));
        Start(log, tr, "a");
        Assert.Equal("a", tr.Next(log)); // only one
        Start(log, tr, "c"); // tracked: c
        Assert.Equal("a", tr.Next(log)); // wraps past the end
        Start(log, tr, "b"); // tracked: b
        Assert.Equal("c", tr.Next(log));
        Assert.Equal("a", tr.Next(log));
        Assert.Equal("b", tr.Next(log));
    }

    [Fact]
    public void Tracking_Restore_UsesTheSavedQuestWhenActive_ElseTheFirstActive()
    {
        var log = new QuestLog(new[] { Q("a"), Q("b"), Q("c") });
        log.Start("a");
        log.Start("b");
        log.Start("c");
        log.Handle(new TalkedTo("npc_a"));
        var tr = new QuestTracking();
        tr.Restore(log, "c");
        Assert.Equal(new[] { "c", "b" }, tr.Order);
        tr.Restore(log, "a"); // completed: ignored
        Assert.Equal("b", tr.TrackedId);
        tr.Restore(log, "ghost");
        Assert.Equal("b", tr.TrackedId);
        tr.Restore(log, null);
        Assert.Equal(new[] { "b", "c" }, tr.Order);
        tr.Restore(new QuestLog(new[] { Q("a") }), "a"); // nothing active
        Assert.Null(tr.TrackedId);
        tr.Clear();
        Assert.Empty(tr.Order);
    }

    // --- which objective ---------------------------------------------------------------------------------------------

    [Fact]
    public void Focus_FirstUnfinishedObjectiveWithATarget_ElseFirstUnfinished_ElseNull()
    {
        Shipped s = LoadShipped();
        var quest = Q("q",
            new ObjectiveDef(ObjectiveKind.CollectItem, "flint", 2),            // no target
            new ObjectiveDef(ObjectiveKind.TalkTo, "test_dockhand"),             // target: the dockhand
            new ObjectiveDef(ObjectiveKind.ReachArea, "east_meadow"));           // target: the meadow
        var log = new QuestLog(new[] { quest });
        log.Start("q");

        FocusedObjective f = ObjectiveFocus.Pick(quest, log, s.Index)!;
        Assert.Equal(1, f.Index);
        Assert.Equal(new ObjectiveTarget("harbor", (11, 3)), f.Target);
        Assert.Equal("Q: Talk to test_dockhand", ObjectiveFocus.Line(f));

        log.Handle(new TalkedTo("test_dockhand"));
        Assert.Equal(2, ObjectiveFocus.Pick(quest, log, s.Index)!.Index);

        log.Handle(new EnteredArea("east_meadow"));
        FocusedObjective last = ObjectiveFocus.Pick(quest, log, s.Index)!;
        Assert.Equal(0, last.Index); // only the untargeted one is left: shown, with no marker
        Assert.Null(last.Target);
        log.Handle(new ItemPickedUp("flint", 1));
        Assert.Equal("Q: Collect 2 flint 1/2", ObjectiveFocus.Line(ObjectiveFocus.Pick(quest, log, s.Index)!));
        log.Handle(new ItemPickedUp("flint", 1));
        Assert.Null(ObjectiveFocus.Pick(quest, log, s.Index)); // quest completed

        // Without an index nothing resolves but the line still works.
        Assert.Null(ObjectiveFocus.Pick(Q("r"), new QuestLog(new[] { Q("r") }), null)!.Target);
    }

    // --- save v6 -----------------------------------------------------------------------------------------------------

    [Fact]
    public void SaveV5_MigratesToV6WithNoTrackedQuest_AndTheTrackedQuestRoundTrips()
    {
        const string v5 = """
        { "version": 5, "area": "village", "player": { "x": 1, "y": 2, "health": 50 },
          "quests": [ { "id": "q", "status": "active", "progress": [1] } ], "flags": [ "met_smith" ] }
        """;
        Assert.True(SaveSerializer.TryFromJson(v5, out SaveGameData? d, out string err), err);
        Assert.Equal("", d!.TrackedQuest);
        List<string> notes = SaveSerializer.Migrate(d, "village", id => id is "village" or "harbor");
        Assert.Contains(notes, n => n.Contains("v6"));
        Assert.Equal(SaveSerializer.CurrentVersion, d.Version); // v6 then v7 (loot pass)
        Assert.Single(d.Quests);
        Assert.Equal(new[] { "met_smith" }, d.Flags);

        d.TrackedQuest = "q";
        string json = SaveSerializer.ToJson(d);
        Assert.Contains("\"trackedQuest\": \"q\"", json);
        Assert.True(SaveSerializer.TryFromJson(json, out SaveGameData? back, out _));
        Assert.Empty(SaveSerializer.Migrate(back!, "village", id => id is "village" or "harbor"));
        Assert.Equal("q", back!.TrackedQuest);

        Assert.True(SaveSerializer.TryFromJson("{\"version\":6, \"area\":\"village\", \"trackedQuest\": null}", out SaveGameData? n6, out _));
        Assert.Equal("", n6!.TrackedQuest);
        Assert.False(SaveSerializer.TryFromJson($"{{\"version\":{SaveSerializer.CurrentVersion + 1}}}", out _, out _)); // from the future
    }

    [Fact]
    public void LoadingAV5Save_TracksTheFirstActiveQuest()
    {
        (QuestLog log, QuestTracking tr) = Setup("a", "b");
        log.Start("a");
        log.Start("b");
        var saved = log.ToSave();
        var log2 = new QuestLog(new[] { Q("a"), Q("b") });
        log2.Load(saved);
        tr.Restore(log2, ""); // a v5 save has no tracked quest
        Assert.Equal("a", tr.TrackedId);
        tr.Restore(log2, "b");
        Assert.Equal("b", tr.TrackedId);
    }

    // --- the shipped content -----------------------------------------------------------------------------------------

    [Fact]
    public void ShippedQuests_PointAtTheDockhandAndTheHarbor_AndValidate()
    {
        Shipped s = LoadShipped();
        (List<QuestDef> quests, _) = ShippedQuests.Load();
        Assert.Empty(ObjectiveTargets.Validate(quests, s.Index));

        QuestDef talk = quests.Single(q => q.Id == "test_talk_to_dockhand");
        Assert.Equal("test_dockhand", talk.Objectives[0].Aim!.Object);
        Assert.Equal(new ObjectiveTarget("harbor", (11, 3)), ObjectiveTargets.Resolve(talk.Objectives[0], s.Index));

        QuestDef bandits = quests.Single(q => q.Id == "test_clear_harbor_bandits");
        Assert.Equal(new ObjectiveTarget("harbor"), ObjectiveTargets.Resolve(bandits.Objectives[0], s.Index));
        Assert.False(bandits.Objectives[0].Aim!.IsPositional); // the game then follows the nearest living bandit
        foreach (QuestDef q in quests)
            foreach (ObjectiveDef o in q.Objectives)
                Assert.NotNull(ObjectiveTargets.Resolve(o, s.Index));
    }
}
