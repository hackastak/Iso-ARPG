using System.Collections.Generic;
using Game.Core;
using Game.Nodes.Dialogues;
using Game.Nodes.Shell;
using Godot;

namespace Game.Nodes;

/// <summary>
/// Navigation debug tool (proves the nav region works; enemies chase along the same nav map).
/// Press N to toggle the overlay. While it is on, left-click sets point B; the path from the player (A)
/// to B is drawn in yellow (while the overlay is on, left-click does not click-move or attack; Space does) (red if the straight line A-B would cross an obstacle but the path doesn't,
/// shown for contrast). The nav mesh outline is drawn in cyan.
/// Extra launch args: --nav (overlay on at start), --pathto=GX,GY.
/// Headless self-test: run with `-- --probe` (see docs/phase2-world.md); prints PASS/FAIL and exits.
/// </summary>
public partial class PathProbe : Node2D
{
    [Export] public LevelBuilder? Level { get; set; }
    [Export] public Node2D? Target { get; set; }
    [Export] public NavigationRegion2D? NavRegion { get; set; }

    /// <summary>
    /// True while the overlay is on. Left-click then belongs to the probe (sets point B) and does NOT attack;
    /// Space still attacks. The ClickController checks this.
    /// </summary>
    public static bool CapturesMouse { get; private set; }

    private bool _enabled;
    private bool _hasPoint;
    private Vector2 _pointB;

    public override void _Ready()
    {
        ZIndex = 1000;
        _enabled = HasUserArg("--nav");
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            // --pathto=GX,GY draws the path from the player to that grid cell (handy for screenshots).
            if (!a.StartsWith("--pathto=")) continue;
            string[] p = a[9..].Split(',');
            var w = IsoMath.GridToScreen(new System.Numerics.Vector2(
                float.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture),
                float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture)));
            _pointB = new Vector2(w.X, w.Y);
            _hasPoint = _enabled = true;
        }
        CapturesMouse = _enabled;
        if (HasUserArg("--probe"))
            _ = RunSelfTest();
    }

    public override void _ExitTree() => CapturesMouse = false;

    public override void _UnhandledInput(InputEvent @event)
    {
        // Like the windows: nothing behind the dialogue box or the pause menu (the world is paused then, so this is a second guard).
        if (GamePause.IsPaused || GetTree().GetFirstNodeInGroup(DialogueController.Group) is DialogueController { IsOpen: true }) return;
        if (@event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.N })
        {
            _enabled = !_enabled;
            CapturesMouse = _enabled;
            GD.Print($"PathProbe overlay: {(_enabled ? "on" : "off")}");
            QueueRedraw();
        }
        else if (_enabled && @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            _pointB = GetGlobalMousePosition();
            _hasPoint = true;
            GetViewport().SetInputAsHandled(); // the click is the probe's, not an attack
        }
    }

    public override void _Process(double delta)
    {
        if (_enabled) QueueRedraw();
    }

    public override void _Draw()
    {
        if (!_enabled) return;

        if (NavRegion?.NavigationPolygon is { } nav)
        {
            Vector2[] verts = nav.Vertices;
            for (int i = 0; i < nav.GetPolygonCount(); i++)
            {
                int[] idx = nav.GetPolygon(i);
                var pts = new Vector2[idx.Length + 1];
                for (int k = 0; k < idx.Length; k++) pts[k] = verts[idx[k]];
                pts[idx.Length] = pts[0];
                DrawPolyline(pts, new Color(0f, 0.9f, 1f, 0.45f), 1f);
            }
        }

        if (_hasPoint && Target != null)
        {
            Vector2 a = Target.GlobalPosition;
            Vector2[] path = QueryPath(a, _pointB);
            if (path.Length >= 2)
                DrawPolyline(path, new Color(1f, 0.9f, 0.1f), 2f);
            DrawCircle(a, 4f, new Color(0.2f, 1f, 0.2f));
            DrawCircle(_pointB, 4f, new Color(1f, 0.3f, 0.3f));
            DrawDashedLine(a, _pointB, new Color(1f, 0.3f, 0.3f, 0.6f), 1f, 6f);
        }
    }

    /// <summary>Path from a to b on this world's navigation map (empty if the map isn't ready yet).</summary>
    public Vector2[] QueryPath(Vector2 a, Vector2 b)
        => NavigationServer2D.MapGetPath(GetWorld2D().NavigationMap, a, b, true);

    private async System.Threading.Tasks.Task RunSelfTest()
    {
        // The region registers with the navigation map on the first physics frames.
        // Poll (max ~2 s) until the map answers, rather than guessing a frame count.
        for (int i = 0; i < 120 && QueryPath(Vector2.Zero, new Vector2(0, 64)).Length == 0; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        GD.Print($"PROBE nav map ready, regions={NavigationServer2D.MapGetRegions(GetWorld2D().NavigationMap).Count}");

        MapData? map = Level?.Map;
        int failures = 0;
        if (map == null)
        {
            GD.PrintErr("PROBE FAIL: level has no map.");
            GetTree().Quit(1);
            return;
        }

        // (from cell, to cell, description). Straight lines marked "blocked" must cross an obstacle.
        var cases = new List<(int Ax, int Ay, int Bx, int By, string Name)>
        {
            (3, 15, 18, 15, "around the long wall"),
            (15, 15, 25, 5, "through the room door"),
            (2, 2, 27, 27, "across the map"),
            (3, 20, 8, 12, "past the 3x3 block and pillars"),
            (24, 12, 24, 4, "into the room via its 2-wide door"),
        };

        foreach (var c in cases)
        {
            Vector2 a = ToGodot(MapData.CellToWorld(c.Ax, c.Ay));
            Vector2 b = ToGodot(MapData.CellToWorld(c.Bx, c.By));
            Vector2[] path = QueryPath(a, b);

            bool straightBlocked = map.SegmentBlocked(new System.Numerics.Vector2(a.X, a.Y), new System.Numerics.Vector2(b.X, b.Y));
            bool pathBlocked = false;
            float length = 0f;
            for (int i = 0; i + 1 < path.Length; i++)
            {
                length += path[i].DistanceTo(path[i + 1]);
                if (map.SegmentBlocked(new System.Numerics.Vector2(path[i].X, path[i].Y),
                                       new System.Numerics.Vector2(path[i + 1].X, path[i + 1].Y)))
                    pathBlocked = true;
            }

            bool reached = path.Length >= 2 && path[^1].DistanceTo(b) < 2f;
            bool ok = reached && !pathBlocked;
            if (!ok) failures++;
            GD.Print($"PROBE {(ok ? "PASS" : "FAIL")} [{c.Name}] ({c.Ax},{c.Ay})->({c.Bx},{c.By}) " +
                     $"points={path.Length} length={length:F0} straight={a.DistanceTo(b):F0} " +
                     $"straightBlocked={straightBlocked} reachedB={reached} pathBlocked={pathBlocked}");
        }

        // A target inside a wall must not be reachable: the path ends at the nav-mesh edge, not inside the wall.
        {
            Vector2 a = ToGodot(MapData.CellToWorld(15, 15));
            Vector2 b = ToGodot(MapData.CellToWorld(6, 6)); // centre of the 3x3 block
            Vector2[] path = QueryPath(a, b);
            bool ok = path.Length >= 2 &&
                      !map.PointBlocked(new System.Numerics.Vector2(path[^1].X, path[^1].Y));
            if (!ok) failures++;
            GD.Print($"PROBE {(ok ? "PASS" : "FAIL")} [target inside wall ends outside it] points={path.Length} end={(path.Length > 0 ? path[^1].ToString() : "-")}");
        }

        // The TileMapLayer's cell centres must agree with the pure-C# projection.
        if (Level?.Floor != null)
        {
            bool ok = true;
            foreach (var (x, y) in new[] { (0, 0), (5, 3), (29, 29), (3, 20) })
            {
                Vector2 expect = ToGodot(MapData.CellToWorld(x, y));
                Vector2 got = Level.Floor.ToGlobal(Level.Floor.MapToLocal(new Vector2I(x, y)));
                if (expect.DistanceTo(got) > 0.01f) { ok = false; GD.Print($"  cell ({x},{y}): expected {expect}, MapToLocal {got}"); }
            }
            if (!ok) failures++;
            GD.Print($"PROBE {(ok ? "PASS" : "FAIL")} [TileMapLayer.MapToLocal matches MapData.CellToWorld]");
        }

        failures += await RunCollisionTest(map);

        GD.Print(failures == 0 ? "PROBE RESULT: ALL PASSED" : $"PROBE RESULT: {failures} FAILED");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    /// <summary>
    /// Drives the real Player with simulated input into walls/pillars from several start cells in 8 directions and
    /// checks the body's feet position never ends up inside a wall cell or a pillar footprint.
    /// </summary>
    private async System.Threading.Tasks.Task<int> RunCollisionTest(MapData map)
    {
        if (Target is not CharacterBody2D body) return 0;
        string[][] dirs =
        {
            new[] { "move_up" }, new[] { "move_down" }, new[] { "move_left" }, new[] { "move_right" },
            new[] { "move_up", "move_left" }, new[] { "move_up", "move_right" },
            new[] { "move_down", "move_left" }, new[] { "move_down", "move_right" },
        };
        (int X, int Y)[] starts = { (15, 15), (3, 15), (24, 12) };
        int failures = 0, runs = 0, stoppedAtObstacle = 0;
        foreach ((int sx, int sy) in starts)
        foreach (string[] dir in dirs)
        {
            body.GlobalPosition = ToGodot(MapData.CellToWorld(sx, sy));
            body.Velocity = Vector2.Zero;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Vector2 start = body.GlobalPosition;
            foreach (string a in dir) Input.ActionPress(a);

            bool inside = false;
            Vector2 last = start;
            int still = 0;
            for (int f = 0; f < 420; f++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                var p = body.GlobalPosition;
                if (map.PointBlocked(new System.Numerics.Vector2(p.X, p.Y))) inside = true;
                still = p.DistanceTo(last) < 0.05f ? still + 1 : 0;
                last = p;
            }
            foreach (string a in dir) Input.ActionRelease(a);
            runs++;
            if (still > 30) stoppedAtObstacle++;
            if (inside)
            {
                failures++;
                GD.Print($"PROBE FAIL [collision] start=({sx},{sy}) dir={string.Join('+', dir)} ended inside an obstacle at {last}");
            }
        }
        GD.Print($"PROBE {(failures == 0 ? "PASS" : "FAIL")} [collision] {runs} runs, feet never entered a wall/pillar; " +
                 $"{stoppedAtObstacle}/{runs} runs ended pressed against an obstacle");
        body.Velocity = Vector2.Zero;
        return failures;
    }

    private static Vector2 ToGodot(System.Numerics.Vector2 v) => new(v.X, v.Y);

    internal static bool HasUserArg(string name)
    {
        foreach (string a in OS.GetCmdlineUserArgs())
            if (a == name) return true;
        return false;
    }
}
