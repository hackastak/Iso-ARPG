using System.Numerics;
using System.Text.Json;
using Game.Core.Animation;
using Game.Core.Combat;
using Game.Core.Tiles;
using Xunit;

namespace Game.Core.Tests;

public class GridwrightTileTests
{
    private static Dictionary<string, (int X, int Y, int W, int H)> Sheet(string name)
    {
        using JsonDocument d = JsonDocument.Parse(RepoFiles.Read($"art/gridwright/tiles/Sheets/{name}_2x.json"));
        var r = new Dictionary<string, (int, int, int, int)>();
        foreach (JsonProperty p in d.RootElement.GetProperty("sprites").EnumerateObject())
            r[p.Name] = (p.Value.GetProperty("x").GetInt32(), p.Value.GetProperty("y").GetInt32(),
                         p.Value.GetProperty("w").GetInt32(), p.Value.GetProperty("h").GetInt32());
        return r;
    }

    [Fact]
    public void FloorAndBlockTiles_MatchTheSheets()
    {
        var floors = Sheet("floors");
        var blocks = Sheet("blocks");
        foreach (TileMaterial mat in Enum.GetValues<TileMaterial>())
        {
            string n = mat.ToString().ToLowerInvariant();
            for (int v = 0; v < 3; v++)
            {
                var f = floors[$"floor_{n}_0{v + 1}"];
                Assert.Equal(new TileRef(GridwrightTiles.FloorSource, f.X / 64, f.Y / 32), GridwrightTiles.Floor(mat, v));
                var b = blocks[$"block_{n}_0{v + 1}"];
                Assert.Equal(new TileRef(GridwrightTiles.BlockSource, b.X / 64, b.Y / 64), GridwrightTiles.Block(mat, v));
            }
            var h = blocks[$"half_{n}"];
            Assert.Equal(new TileRef(GridwrightTiles.BlockSource, h.X / 64, h.Y / 64), GridwrightTiles.HalfBlock(mat));
        }
    }

    [Fact]
    public void FenceTiles_MatchTheSheet()
    {
        var fences = Sheet("fences");
        foreach ((FenceKind kind, string prefix) in new[] { (FenceKind.WoodFence, "fence_wood"), (FenceKind.StoneWall, "wall_stone"), (FenceKind.Hedge, "hedge") })
            for (int mask = 0; mask < 16; mask++)
            {
                var r = fences[$"{prefix}_{mask:00}"];
                Assert.Equal(new TileRef(GridwrightTiles.FenceSource, r.X / 64, r.Y / 64), GridwrightTiles.Fence(kind, mask));
            }
    }

    [Fact]
    public void MapLetters_PickTiles()
    {
        var m = MapData.Parse("ff.\n:#,\n");
        Assert.Equal(GridwrightTiles.Fence(FenceKind.WoodFence, 2), GridwrightTiles.WallAt(m, 0, 0));
        Assert.Null(GridwrightTiles.WallAt(m, 2, 0));
        Assert.Equal(TileMaterial.Cobble, GridwrightTiles.FloorMaterial(':'));
        Assert.Equal(GridwrightTiles.BlockSource, GridwrightTiles.WallAt(m, 1, 1)!.Value.Source);
        // Under a wall the floor comes from the neighbours (here up '.' wins the N-first tie... and right/left differ).
        Assert.NotNull(GridwrightTiles.FloorAt(m, 1, 1));
        Assert.Equal(GridwrightTiles.FloorSource, GridwrightTiles.FloorAt(m, 2, 1)!.Value.Source);
    }

    [Fact]
    public void SpriteOffset_PutsTheAnchorOnTheFootprintsBackCorner()
    {
        // A 64x64 block (anchor 32,32 at 2x) on one cell: top-left 32 left and 48 up from the cell centre, which is
        // the same placement as the TileSet's texture_origin (0, 16) for 64x64 tiles.
        Assert.Equal(new Vector2(-32, -48), GridwrightPlacement.SpriteOffset(new Vector2(32, 32), 1, 1));
        // 2x2 cottage (anchor 96,64 at 2x), origin at the footprint middle: the back corner is 32 px above it.
        Assert.Equal(new Vector2(-96, -96), GridwrightPlacement.SpriteOffset(new Vector2(96, 64), 2, 2));
        // 2x1 market stall: the first cell's back corner is half a cell up-left of the middle.
        Assert.Equal(new Vector2(-16 - 64, -8 - 16 - 48), GridwrightPlacement.SpriteOffset(new Vector2(64, 48), 2, 1));
    }
}

public class CharacterSheetTests
{
    private static CharacterSheet Knight() => CharacterSheet.Parse(RepoFiles.Read("art/gridwright/characters/knight/knight.json"));

    [Fact]
    public void ParsesTheKnight2xSheet()
    {
        CharacterSheet k = Knight();
        Assert.Equal("knight", k.Character);
        Assert.Equal(2, k.Scale);
        Assert.Equal((128, 128), (k.CellWidth, k.CellHeight));
        Assert.Equal(new Vector2(64, 92), k.Anchor);
        Assert.Equal(CharacterSheet.DefaultRows, k.Rows);
        Assert.Equal(7, k.Get("attack")!.Frames);
        Assert.Equal(4, k.Get("attack")!.FirstHitFrame);
        Assert.True(k.Get("idle")!.Loop);
        Assert.False(k.Get("death")!.Loop);
        Assert.Equal("knight_walk.png", k.Get("walk")!.Image);
        Assert.Equal(34f, k.WalkSpeed, 2);   // 3.4 px/frame x 10 fps
        Assert.Equal(76.8f, k.RunSpeed, 2);  // 6.4 px/frame x 12 fps
    }

    [Fact]
    public void SkeletonSheetHasTheAnimationsTheEnemyUses()
    {
        CharacterSheet s = CharacterSheet.Parse(RepoFiles.Read("art/gridwright/characters/skeleton/skeleton.json"));
        foreach (string a in new[] { "idle", "walk", "run", "attack", "hurt", "death" }) Assert.True(s.Has(a), a);
        Assert.True(File.Exists(RepoFiles.GamePath("art/gridwright/characters/skeleton/" + s.Get("attack")!.Image)));
    }

    [Theory]
    [InlineData(0, 6)] // E  -> "e"
    [InlineData(1, 7)] // SE -> "se"
    [InlineData(2, 0)] // S  -> "s"
    [InlineData(3, 1)] // SW
    [InlineData(4, 2)] // W
    [InlineData(5, 3)] // NW
    [InlineData(6, 4)] // N
    [InlineData(7, 5)] // NE
    [InlineData(-1, 5)]
    public void FacingIndex_MapsToTheSheetRow(int facing, int row) => Assert.Equal(row, Knight().RowForFacing(facing));

    [Fact]
    public void GridwrightDirections_AreOurPerceivedDirections()
    {
        // Gridwright "se" is one step col+1 = screen (+32, +16) at 2x; un-squashed that's exactly our SE (index 1).
        Assert.Equal(1, IsoMath.DirectionIndex(IsoMath.GroundToPerceived(IsoMath.GridToScreen(new Vector2(1, 0)))));
        Assert.Equal(3, IsoMath.DirectionIndex(IsoMath.GroundToPerceived(IsoMath.GridToScreen(new Vector2(0, 1)))));
        Assert.Equal(2, IsoMath.DirectionIndex(IsoMath.GroundToPerceived(IsoMath.GridToScreen(new Vector2(1, 1)))));
    }

    [Fact]
    public void BadJson_Throws()
    {
        Assert.Throws<FormatException>(() => CharacterSheet.Parse("{}"));
        Assert.Throws<FormatException>(() => CharacterSheet.Parse("not json"));
    }
}

public class CharacterAnimatorTests
{
    private const string Json = """
    { "character": "t", "scale": 2, "cell": [128, 128], "anchor": [64, 92],
      "rows": ["s","sw","w","nw","n","ne","e","se"],
      "ground_speed_px_per_frame": { "walk": { "e": [3.0, 0.0], "s": [0.0, 1.5] }, "run": { "e": [6.0, 0.0] } },
      "animations": {
        "idle": { "image": "i.png", "frames": 4, "fps": 4, "loop": true },
        "walk": { "image": "w.png", "frames": 8, "fps": 10, "loop": true },
        "run": { "image": "r.png", "frames": 6, "fps": 10, "loop": true },
        "attack": { "image": "a.png", "frames": 7, "fps": 14, "loop": false, "hit_frames": [4] },
        "hurt": { "image": "h.png", "frames": 3, "fps": 10, "loop": false },
        "death": { "image": "d.png", "frames": 7, "fps": 10, "loop": false } } }
    """;

    private static CharacterAnimator Make() => new(CharacterSheet.Parse(Json));
    private static CharacterPose Still => new(false, false, AttackPhase.None, 0f, 0f);

    [Fact]
    public void Speeds_ComeFromTheJson() // walk 3 px x 10 fps = 30, run 6 x 10 = 60 (s is 1.5 squashed = 3 perceived)
    {
        CharacterSheet s = CharacterSheet.Parse(Json);
        Assert.Equal(30f, s.WalkSpeed, 3);
        Assert.Equal(60f, s.RunSpeed, 3);
    }

    [Fact]
    public void Idle_Loops()
    {
        var a = Make();
        Assert.Equal(new AnimFrame("idle", 0), a.Update(0.1f, Still));
        Assert.Equal(new AnimFrame("idle", 1), a.Update(0.2f, Still));   // 0.3 s x 4 fps
        Assert.Equal(new AnimFrame("idle", 0), a.Update(0.75f, Still));  // 1.05 s wraps (1 s loop)
    }

    [Fact]
    public void Locomotion_WalkBelowTheThresholdRunAbove_AndScalesPlayback()
    {
        var a = Make(); // threshold = (30 + 60) / 2 = 45
        Assert.Equal("walk", a.Update(0.01f, Still with { Speed = 30f }).Animation);
        Assert.Equal("run", a.Update(0.01f, Still with { Speed = 50f }).Animation);
        // At 120 px/s run plays at 2x (the max): 0.1 s shows frame 2 instead of 1.
        var b = Make();
        b.Update(0f, Still with { Speed = 120f });
        Assert.Equal(new AnimFrame("run", 2), b.Update(0.1f, Still with { Speed = 120f }));
        Assert.Equal("idle", Make().Update(0.01f, Still with { Speed = 3f }).Animation);
    }

    [Fact]
    public void Death_HoldsTheLastFrame_AndWinsOverEverything()
    {
        var a = Make();
        var dead = new CharacterPose(true, true, AttackPhase.Active, 0.5f, 100f);
        Assert.Equal(new AnimFrame("death", 0), a.Update(0f, dead));
        Assert.Equal(new AnimFrame("death", 6), a.Update(5f, dead));
    }

    [Fact]
    public void Hurt_PlaysOnce_AndRestartReplaysIt()
    {
        var a = Make();
        var hurt = Still with { Hurt = true };
        Assert.Equal(new AnimFrame("hurt", 2), a.Update(1f, hurt)); // held on the last frame
        a.Restart();
        Assert.Equal(new AnimFrame("hurt", 0), a.Update(0.05f, hurt));
    }

    [Fact]
    public void Attack_FollowsTheTimeline_NotTheClock()
    {
        var a = Make();
        Assert.Equal(new AnimFrame("attack", 0), a.Update(10f, Still with { AttackPhase = AttackPhase.Startup, AttackProgress = 0f }));
        Assert.Equal(new AnimFrame("attack", 3), a.Update(0f, Still with { AttackPhase = AttackPhase.Active, AttackProgress = 0.5f }));
        // Attack beats hurt.
        Assert.Equal("attack", a.Update(0f, new CharacterPose(false, true, AttackPhase.Recovery, 0f, 0f)).Animation);
    }

    [Theory]
    [InlineData(AttackPhase.Startup, 0f, 0)]
    [InlineData(AttackPhase.Startup, 0.34f, 1)]
    [InlineData(AttackPhase.Startup, 0.99f, 2)]
    [InlineData(AttackPhase.Startup, 1f, 2)]
    [InlineData(AttackPhase.Active, 0f, 3)]   // hit frame 4 (1-based) for the whole active window
    [InlineData(AttackPhase.Active, 1f, 3)]
    [InlineData(AttackPhase.Recovery, 0f, 4)]
    [InlineData(AttackPhase.Recovery, 0.5f, 5)]
    [InlineData(AttackPhase.Recovery, 1f, 6)]
    [InlineData(AttackPhase.None, 0.5f, 0)]
    public void AttackFrames_SevenFramesHitOnFour(AttackPhase phase, float progress, int frame)
        => Assert.Equal(frame, AttackFrames.FrameAt(phase, progress, 7, 4));

    [Fact]
    public void AttackFrames_EdgeCases()
    {
        Assert.Equal(0, AttackFrames.FrameAt(AttackPhase.Startup, 0.5f, 6, 1)); // hit on the first frame
        Assert.Equal(0, AttackFrames.FrameAt(AttackPhase.Active, 0.5f, 6, 1));
        Assert.Equal(5, AttackFrames.FrameAt(AttackPhase.Recovery, 0.5f, 6, 6)); // hit on the last frame
        Assert.Equal(3, AttackFrames.FrameAt(AttackPhase.Active, 0f, 6, 0));  // no hit frame: middle
        Assert.Equal(0, AttackFrames.FrameAt(AttackPhase.Active, 0f, 1, 1));
    }
}
