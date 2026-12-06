using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Game.Core.Dialogue;
using Game.Core.Events;
using Game.Core.Interaction;
using Game.Core.Npcs;
using Game.Core.Quests;
using Game.Core.Save;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Dialogue graph walking, conditions and actions, flags, validation, NPC placement, interact priority, save v4 and the shipped test NPC.</summary>
public class DialogueTests
{
    /// <summary>Records every action and answers conditions from plain dictionaries.</summary>
    private sealed class FakeCtx : IDialogueContext
    {
        public Dictionary<string, QuestStatus> Quests { get; } = new();
        public Dictionary<string, int> Items { get; } = new();
        public GameFlags Flags { get; } = new();
        public List<string> Log { get; } = new();

        public QuestStatus StatusOfQuest(string id) => Quests.GetValueOrDefault(id, QuestStatus.NotStarted);
        public int ItemCount(string id) => Items.GetValueOrDefault(id);
        public bool HasFlag(string flag) => Flags.Has(flag);
        public void StartQuest(string id) { Log.Add("start:" + id); Quests[id] = QuestStatus.Active; }
        public void GiveItem(string id, int n) { Log.Add($"give:{id}x{n}"); Items[id] = ItemCount(id) + n; }
        public void TakeItem(string id, int n) { Log.Add($"take:{id}x{n}"); Items[id] = System.Math.Max(0, ItemCount(id) - n); }
        public void SetFlag(string flag, bool on) { Log.Add($"flag:{flag}={on}"); Flags.Set(flag, on); }
    }

    private static ConditionDef Cond(ConditionKind k, string t, int n = 1) => new(k, t, n);
    private static ActionDef Act(ActionKind k, string t, int n = 1) => new(k, t, n);

    /// <summary>entry_a (needs flag "a") and entry_b (always) lead to a hub with text choices and a few branches.</summary>
    private static DialogueDef Sample() => new("sample", new[]
    {
        new DialogueNodeDef("entry_a", "A", "Hello again.", Entry: true)
            { Conditions = new[] { Cond(ConditionKind.FlagSet, "met") }, Choices = new[] { new ChoiceDef("", "hub") } },
        new DialogueNodeDef("entry_b", "", "Hello.", Entry: true)
            { Actions = new[] { Act(ActionKind.SetFlag, "met") }, Choices = new[] { new ChoiceDef("", "hub") } },
        new DialogueNodeDef("hub", "B", "What now?")
        {
            Choices = new[]
            {
                new ChoiceDef("Take the job", "job") { Conditions = new[] { Cond(ConditionKind.QuestNotStarted, "q1") },
                    Actions = new[] { Act(ActionKind.StartQuest, "q1") } },
                new ChoiceDef("Show the key", "gate") { Conditions = new[] { Cond(ConditionKind.HasItem, "key", 2) },
                    Actions = new[] { Act(ActionKind.TakeItem, "key", 2), Act(ActionKind.GiveItem, "coin", 5) } },
                new ChoiceDef("About the job", "later"), // only visible once its target node's own condition (quest complete) passes
                new ChoiceDef("Bye", ""),
            },
        },
        new DialogueNodeDef("job", "B", "Good luck.") { Actions = new[] { Act(ActionKind.SetFlag, "took_job") } },
        new DialogueNodeDef("gate", "B", "Through you go.") { Choices = new[] { new ChoiceDef("", "hub") } },
        new DialogueNodeDef("later", "B", "Not yet.")
            { Conditions = new[] { Cond(ConditionKind.QuestComplete, "q1") }, Choices = new[] { new ChoiceDef("", "") } },
    });

    // --- entry and walking -------------------------------------------------------------------------------------------

    [Fact]
    public void Begin_PicksTheFirstEntryWhosConditionsPass_AndAppliesItsActions()
    {
        var ctx = new FakeCtx();
        DialogueSession s = DialogueSession.Begin(Sample(), ctx)!;
        Assert.Equal("entry_b", s.Node!.Id);
        Assert.Equal(new[] { "flag:met=True" }, ctx.Log);
        s.Close();

        DialogueSession again = DialogueSession.Begin(Sample(), ctx)!; // "met" is set now
        Assert.Equal("entry_a", again.Node!.Id);
        Assert.Equal("A", again.Speaker);

        var none = new DialogueDef("x", new[]
        {
            new DialogueNodeDef("only", "", "Hi", Entry: true) { Conditions = new[] { Cond(ConditionKind.FlagSet, "nope") } },
            new DialogueNodeDef("plain", "", "Not an entry"),
        });
        Assert.Null(DialogueSession.Begin(none, new FakeCtx()));
    }

    [Fact]
    public void Walk_ContinueChoicesAndActions()
    {
        var ctx = new FakeCtx();
        DialogueSession s = DialogueSession.Begin(Sample(), ctx)!;
        Assert.True(s.IsOpen);
        Assert.Empty(s.Choices);           // a plain line
        s.Choose(0);                        // no visible text choices: ignored
        Assert.Equal("entry_b", s.Node!.Id);
        s.Advance();                        // the continue link
        Assert.Equal("hub", s.Node!.Id);
        // "Take the job" (not started) and "Bye" are visible; the item and active-quest choices are hidden.
        Assert.Equal(new[] { "Take the job", "Bye" }, s.Choices.Select(c => c.Text));
        s.Advance();                        // text choices present: Advance does nothing
        Assert.Equal("hub", s.Node!.Id);

        s.Choose(0);
        Assert.Equal("job", s.Node!.Id);
        Assert.Equal(QuestStatus.Active, ctx.StatusOfQuest("q1"));
        Assert.True(ctx.HasFlag("took_job"));
        Assert.Equal(new[] { "flag:met=True", "start:q1", "flag:took_job=True" }, ctx.Log);
        Assert.Empty(s.Choices);
        s.Advance();                        // no choices at all: the conversation ends
        Assert.False(s.IsOpen);
        Assert.Null(s.Node);
        s.Advance();
        s.Choose(0);
        Assert.False(s.IsOpen);
    }

    [Fact]
    public void ChoicesHideOnTheirOwnConditions_AndOnTheTargetNodesConditions()
    {
        var ctx = new FakeCtx();
        ctx.Items["key"] = 1;
        DialogueSession s = DialogueSession.Begin(Sample(), ctx)!;
        s.Advance();
        Assert.DoesNotContain(s.Choices, c => c.Text == "Show the key"); // needs 2
        ctx.Items["key"] = 2;
        s.Close();
        s = DialogueSession.Begin(Sample(), ctx)!;
        s.Advance();
        Assert.Equal(new[] { "Take the job", "Show the key", "Bye" }, s.Choices.Select(c => c.Text));

        s.Choose(1); // takes the keys, gives coins, moves on to "gate"
        Assert.Equal("gate", s.Node!.Id);
        Assert.Equal(0, ctx.ItemCount("key"));
        Assert.Equal(5, ctx.ItemCount("coin"));
        s.Advance();
        Assert.Equal("hub", s.Node!.Id);

        // "About the job" leads to a node that needs the quest complete: hidden while it is only active.
        ctx.Quests["q1"] = QuestStatus.Active;
        s.Close();
        s = DialogueSession.Begin(Sample(), ctx)!;
        s.Advance();
        Assert.DoesNotContain(s.Choices, c => c.Text == "About the job");
        ctx.Quests["q1"] = QuestStatus.Completed;
        s.Close();
        s = DialogueSession.Begin(Sample(), ctx)!;
        s.Advance();
        Assert.Contains(s.Choices, c => c.Text == "About the job");
    }

    [Fact]
    public void EmptyNextEndsAndDanglingNextEnds()
    {
        var ctx = new FakeCtx();
        DialogueSession s = DialogueSession.Begin(Sample(), ctx)!;
        s.Advance();
        s.Choose(1); // Bye
        Assert.False(s.IsOpen);

        var d = new DialogueDef("d", new[]
        {
            new DialogueNodeDef("a", "", "x", Entry: true) { Choices = new[] { new ChoiceDef("Go", "missing") { Actions = new[] { Act(ActionKind.SetFlag, "went") } } } },
        });
        DialogueSession t = DialogueSession.Begin(d, ctx)!;
        t.Choose(0);
        Assert.False(t.IsOpen);
        Assert.True(ctx.HasFlag("went")); // the choice's actions still ran
    }

    [Fact]
    public void ConditionalContinueLinks_TakeTheFirstVisible()
    {
        var d = new DialogueDef("d", new[]
        {
            new DialogueNodeDef("a", "", "x", Entry: true)
            {
                Choices = new[]
                {
                    new ChoiceDef("", "rich") { Conditions = new[] { Cond(ConditionKind.HasItem, "coin", 3) } },
                    new ChoiceDef("", "poor"),
                },
            },
            new DialogueNodeDef("rich", "", "r"),
            new DialogueNodeDef("poor", "", "p"),
        });
        var ctx = new FakeCtx();
        DialogueSession s = DialogueSession.Begin(d, ctx)!;
        s.Advance();
        Assert.Equal("poor", s.Node!.Id);
        ctx.Items["coin"] = 3;
        s = DialogueSession.Begin(d, ctx)!;
        s.Advance();
        Assert.Equal("rich", s.Node!.Id);
    }

    [Fact]
    public void Cycles_NeedInputEachStep()
    {
        var d = new DialogueDef("d", new[]
        {
            new DialogueNodeDef("a", "", "ping", Entry: true) { Choices = new[] { new ChoiceDef("", "b") } },
            new DialogueNodeDef("b", "", "pong") { Choices = new[] { new ChoiceDef("", "a") } },
        });
        DialogueSession s = DialogueSession.Begin(d, new FakeCtx())!;
        for (int i = 0; i < 5; i++) s.Advance();
        Assert.Equal("b", s.Node!.Id); // "pong"
        Assert.True(s.IsOpen);
    }

    [Fact]
    public void Conditions_AndActionsCoverEveryKind()
    {
        var ctx = new FakeCtx();
        ctx.Quests["a"] = QuestStatus.Active;
        ctx.Quests["c"] = QuestStatus.Completed;
        ctx.Items["x"] = 3;
        ctx.Flags.Set("f", true);
        Assert.True(DialogueLogic.Passes(Cond(ConditionKind.QuestNotStarted, "zzz"), ctx));
        Assert.False(DialogueLogic.Passes(Cond(ConditionKind.QuestNotStarted, "a"), ctx));
        Assert.True(DialogueLogic.Passes(Cond(ConditionKind.QuestActive, "a"), ctx));
        Assert.True(DialogueLogic.Passes(Cond(ConditionKind.QuestComplete, "c"), ctx));
        Assert.True(DialogueLogic.Passes(Cond(ConditionKind.HasItem, "x", 3), ctx));
        Assert.False(DialogueLogic.Passes(Cond(ConditionKind.HasItem, "x", 4), ctx));
        Assert.True(DialogueLogic.Passes(Cond(ConditionKind.HasItem, "x", 0), ctx)); // a count below 1 means 1
        Assert.True(DialogueLogic.Passes(Cond(ConditionKind.FlagSet, "f"), ctx));
        Assert.True(DialogueLogic.Passes(Cond(ConditionKind.FlagNotSet, "g"), ctx));
        Assert.False(DialogueLogic.Passes(new ConditionDef((ConditionKind)99, "x"), ctx));
        Assert.True(DialogueLogic.AllPass(new ConditionDef[0], ctx));
        Assert.False(DialogueLogic.AllPass(new[] { Cond(ConditionKind.FlagSet, "f"), Cond(ConditionKind.FlagSet, "g") }, ctx));

        DialogueLogic.ApplyAll(new[]
        {
            Act(ActionKind.StartQuest, "q"), Act(ActionKind.GiveItem, "i", 0), Act(ActionKind.TakeItem, "x", 2),
            Act(ActionKind.SetFlag, "s"), Act(ActionKind.ClearFlag, "f"), new ActionDef((ActionKind)99, "?"),
        }, ctx);
        Assert.Equal(new[] { "start:q", "give:ix1", "take:xx2", "flag:s=True", "flag:f=False" }, ctx.Log);
        Assert.False(ctx.HasFlag("f"));
    }

    // --- flags -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Flags_SetClearSaveAndLoad()
    {
        var f = new GameFlags();
        f.Set("b", true);
        f.Set("a", true);
        f.Set("", true);
        f.Set("  ", true);
        Assert.Equal(new[] { "a", "b" }, f.ToSave());
        f.Set("a", false);
        Assert.False(f.Has("a"));
        Assert.False(f.Has(""));
        f.Load(new[] { "x", "", "y", "x" });
        Assert.Equal(new[] { "x", "y" }, f.ToSave());
        f.Load(null);
        Assert.Equal(0, f.Count);
        Assert.True(GameFlags.IsValidName("met_smith2"));
        Assert.False(GameFlags.IsValidName("met smith"));
        Assert.False(GameFlags.IsValidName(""));
    }

    [Fact]
    public void SaveV3_MigratesToV4WithNoFlags_AndFlagsRoundTrip()
    {
        const string v3 = """
        { "version": 3, "area": "harbor", "player": { "x": 1, "y": 2, "health": 50 }, "quests": [ { "id": "q", "status": "active", "progress": [1] } ] }
        """;
        Assert.True(SaveSerializer.TryFromJson(v3, out SaveGameData? d, out string err), err);
        Assert.Empty(d!.Flags);
        List<string> notes = SaveSerializer.Migrate(d, "village", id => id is "village" or "harbor");
        Assert.Contains(notes, n => n.Contains("v4"));
        Assert.Equal(SaveSerializer.CurrentVersion, d.Version);
        Assert.Single(d.Quests); // quests survive the migration

        d.Flags = new List<string> { "met_smith" };
        string json = SaveSerializer.ToJson(d);
        Assert.Contains($"\"version\": {SaveSerializer.CurrentVersion}", json);
        Assert.True(SaveSerializer.TryFromJson(json, out SaveGameData? back, out _));
        Assert.Equal(new[] { "met_smith" }, back!.Flags);
        Assert.Empty(SaveSerializer.Migrate(back, "village", id => id is "village" or "harbor"));

        Assert.True(SaveSerializer.TryFromJson("{\"version\":4, \"area\": \"village\", \"flags\": null}", out SaveGameData? n4, out _));
        Assert.NotNull(n4!.Flags);
    }

    // --- validation --------------------------------------------------------------------------------------------------

    [Fact]
    public void Validate_AcceptsGoodData()
    {
        Assert.Empty(DialogueValidation.Validate(new[] { Sample() }, id => id is "q1", id => id is "key" or "coin"));
    }

    [Fact]
    public void Validate_ReportsBadData()
    {
        var bad = new[]
        {
            new DialogueDef("", new DialogueNodeDef[0]),
            new DialogueDef("empty", new DialogueNodeDef[0]),
            new DialogueDef("dup", new DialogueNodeDef[0]),
            new DialogueDef("dup", new[] { new DialogueNodeDef("only", "", "x") }), // duplicate dialogue id, no entry, unreachable node
            new DialogueDef("graph", new[]
            {
                new DialogueNodeDef("a", "", "ok", Entry: true)
                {
                    Conditions = new[] { Cond(ConditionKind.QuestActive, "ghost_quest") },
                    Choices = new[]
                    {
                        new ChoiceDef("Dangling", "nowhere"),
                        new ChoiceDef("Bad things", "b")
                        {
                            Conditions = new[] { Cond(ConditionKind.HasItem, "ghost_item", 0), Cond(ConditionKind.FlagSet, "bad flag"), Cond(ConditionKind.QuestActive, "") },
                            Actions = new[] { Act(ActionKind.StartQuest, "ghost_quest2"), Act(ActionKind.GiveItem, "ghost_item2", 0), Act(ActionKind.SetFlag, "no-dash") },
                        },
                        new ChoiceDef("", "b"), // mixes continue and text
                    },
                },
                new DialogueNodeDef("b", "", ""),            // no text
                new DialogueNodeDef("b", "", "twice"),       // duplicate node id
                new DialogueNodeDef("orphan", "", "never"),  // unreachable
                new DialogueNodeDef("many", "", "m", Entry: true) // last entry
                {
                    Conditions = new[] { Cond(ConditionKind.FlagSet, "x") },
                    Choices = Enumerable.Range(0, 10).Select(i => new ChoiceDef("c" + i, "a")).ToList(),
                },
            }),
        };
        string all = string.Join("\n", DialogueValidation.Validate(bad, id => id == "real_quest", id => id == "real_item"));
        foreach (string expected in new[]
        {
            "A dialogue has no id.", "dialogue empty: no nodes.", "Duplicate dialogue id 'dup'.",
            "dialogue dup: no entry node", "dialogue dup node 'only': unreachable",
            "dialogue graph: duplicate node id 'b'.", "node 'b': no text.", "node 'orphan': unreachable",
            "choice 1: leads to unknown node 'nowhere'.", "node 'a': mixes continue links",
            "condition QuestActive: quest 'ghost_quest' doesn't exist.", "condition HasItem: count 0 must be at least 1.",
            "condition HasItem: item 'ghost_item' doesn't exist.", "condition FlagSet: flag name 'bad flag'",
            "condition QuestActive has no target.", "action StartQuest: quest 'ghost_quest2' doesn't exist.",
            "action GiveItem: count 0 must be at least 1.", "action GiveItem: item 'ghost_item2' doesn't exist.",
            "action SetFlag: flag name 'no-dash'", "the last entry node 'many' has conditions", "node 'many': 10 choices (at most 9).",
        })
            Assert.Contains(expected, all);
    }

    // --- NPCs and placement -----------------------------------------------------------------------------------------

    private static MapData Map() => MapData.Parse("""
        ###########
        #..a.e.P.1#
        #.........#
        ###########
        """);

    [Fact]
    public void NpcValidation_GoodAndBad()
    {
        var npcs = new[] { new NpcDef("smith", "Smith", "d1") };
        IReadOnlyDictionary<string, IReadOnlyList<NpcPlacement>> Place(params NpcPlacement[] p) =>
            new Dictionary<string, IReadOnlyList<NpcPlacement>> { ["town"] = p };
        MapData? MapOf(string id) => id == "town" ? Map() : null;

        Assert.Empty(NpcValidation.Validate(npcs, Place(new NpcPlacement("smith", 1, 2, 5)), id => id == "d1", MapOf));

        var errors = NpcValidation.Validate(
            new[] { new NpcDef("", "x", "d"), new NpcDef("smith", "Smith", "d1"), new NpcDef("smith", "", ""), new NpcDef("lost", "Lost", "nope") },
            Place(
                new NpcPlacement("ghost", 1, 1),           // unknown NPC
                new NpcPlacement("smith", 1, 2),
                new NpcPlacement("smith", 1, 2),           // same cell
                new NpcPlacement("smith", 0, 0),           // wall
                new NpcPlacement("smith", 3, 1),           // prop
                new NpcPlacement("smith", 5, 1),           // enemy spawn
                new NpcPlacement("smith", 7, 1),           // player start
                new NpcPlacement("smith", 9, 1),           // exit marker
                new NpcPlacement("smith", 50, 50),         // out of bounds
                new NpcPlacement("smith", 2, 2, 9)),       // bad facing
            id => id == "d1", MapOf);
        string all = string.Join("\n", errors);
        foreach (string expected in new[]
        {
            "An NPC has no id.", "Duplicate NPC id 'smith'.", "npc smith: no display name.", "npc smith: no dialogue.",
            "npc lost: dialogue 'nope' doesn't exist.", "npc 'ghost' at (1,1): unknown NPC.", "another NPC stands on the same cell.",
            "npc 'smith' at (0,0): the cell is not plain floor", "at (3,1): the cell is not plain floor", "at (5,1): the cell is not plain floor",
            "at (7,1): the cell is not plain floor", "at (9,1): the cell is not plain floor", "at (50,50): the cell is not plain floor",
            "facing 9 must be 0-7.",
        })
            Assert.Contains(expected, all);
    }

    // --- interaction priority ----------------------------------------------------------------------------------------

    [Theory]
    [InlineData(true, true, InteractTarget.Npc, InteractTarget.Pickup)]
    [InlineData(true, false, InteractTarget.Chest, InteractTarget.Pickup)]
    [InlineData(false, true, InteractTarget.Npc, InteractTarget.Door)]
    [InlineData(false, true, InteractTarget.Chest, InteractTarget.Door)]
    [InlineData(false, false, InteractTarget.Npc, InteractTarget.Npc)]
    [InlineData(false, false, InteractTarget.Chest, InteractTarget.Chest)]
    [InlineData(false, false, InteractTarget.None, InteractTarget.None)]
    public void InteractPriority_PickupThenDoorThenNearby(bool pickup, bool door, InteractTarget nearby, InteractTarget expected) =>
        Assert.Equal(expected, InteractPriority.Choose(pickup, door, nearby));

    [Fact]
    public void Nearest_UsesGroundDistanceAndEachOnesRange()
    {
        var feet = new Vector2(0, 0);
        // 20 px straight down on screen is 40 px on the ground (the 2:1 squash); 30 px sideways is 30.
        Assert.Equal(40.0, InteractPriority.GroundDistance(feet, new Vector2(0, 20)), 3);
        var list = new List<(Vector2, float)> { (new Vector2(0, 20), 56f), (new Vector2(30, 0), 56f), (new Vector2(5, 0), 4f) };
        Assert.Equal(1, InteractPriority.Nearest(feet, list));            // 30 beats 40; the third is closest but out of its own range
        Assert.Equal(-1, InteractPriority.Nearest(feet, new List<(Vector2, float)> { (new Vector2(100, 0), 56f) }));
        Assert.Equal(-1, InteractPriority.Nearest(feet, new List<(Vector2, float)>()));
    }

    // --- the shipped test NPC ------------------------------------------------------------------------------------------

    [Fact]
    public void ShippedDialogueData_IsValid_AndTheTestNpcStandsOnTheHarborPier()
    {
        ShippedDialogues data = ShippedDialogues.Load();
        (List<QuestDef> quests, _) = ShippedQuests.Load();
        (_, List<Game.Core.World.AreaDef> areas, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        var items = new HashSet<string>(System.IO.Directory.GetFiles(RepoFiles.GamePath("resources/items"), "*.tres")
            .Select(f => System.Text.RegularExpressions.Regex.Match(System.IO.File.ReadAllText(f), "\\nId = \"([^\"]*)\"").Groups[1].Value)
            .Where(id => id.Length > 0));
        Assert.Contains("bread", items);

        var questIds = new HashSet<string>(quests.Select(q => q.Id));
        Assert.Empty(DialogueValidation.Validate(data.Dialogues, questIds.Contains, items.Contains));
        Assert.Empty(NpcValidation.Validate(data.Npcs, data.Placements.ToDictionary(k => k.Key, k => (IReadOnlyList<NpcPlacement>)k.Value),
            id => data.Dialogues.Any(d => d.Id == id), id => maps.GetValueOrDefault(id)));

        NpcDef npc = Assert.Single(data.Npcs);
        Assert.Equal(("test_dockhand", "Test Dockhand"), (npc.Id, npc.DisplayName));
        Assert.True(data.NpcIsTestData["test_dockhand"]);
        Assert.True(data.DialogueIsTestData["test_dockhand_dialogue"]);
        NpcPlacement place = Assert.Single(data.Placements["harbor"]);
        Assert.Equal("test_dockhand", place.NpcId);
        Assert.True(maps["harbor"].IsDeck(place.X, place.Y)); // on the pier
        Assert.Contains(areas, a => a.Id == "harbor");
        // The pier's boat stop cells stay free and the NPC isn't on one.
        Assert.DoesNotContain((place.X, place.Y), maps["harbor"].ExitCells('1'));

        // Every question text is neutral placeholder text marked as a test.
        foreach (DialogueNodeDef n in data.Dialogues[0].Nodes) Assert.StartsWith("(Test)", n.Text);
    }

    /// <summary>The full test conversation against a real QuestLog, item counts and flags (what the DialogueController wires up).</summary>
    private sealed class GameCtx : IDialogueContext
    {
        public QuestLog Log { get; }
        public Dictionary<string, int> Items { get; } = new();
        public GameFlags Flags { get; } = new();
        public GameCtx(QuestLog log) => Log = log;
        public QuestStatus StatusOfQuest(string id) => Log.StatusOf(id);
        public int ItemCount(string id) => Items.GetValueOrDefault(id);
        public bool HasFlag(string flag) => Flags.Has(flag);
        public void StartQuest(string id) => Log.Start(id);
        public void GiveItem(string id, int n) => Items[id] = ItemCount(id) + n;
        public void TakeItem(string id, int n) => Items[id] = System.Math.Max(0, ItemCount(id) - n);
        public void SetFlag(string flag, bool on) => Flags.Set(flag, on);
    }

    private static DialogueSession Talk(QuestLog log, GameCtx ctx, DialogueDef def)
    {
        log.Handle(new TalkedTo("test_dockhand")); // the controller publishes this when E starts a conversation
        return DialogueSession.Begin(def, ctx)!;
    }

    [Fact]
    public void ShippedTestConversation_BranchesOnTheTestQuest_AndTheTalkToQuestCompletes()
    {
        ShippedDialogues data = ShippedDialogues.Load();
        DialogueDef def = data.Dialogues[0];
        (List<QuestDef> quests, _) = ShippedQuests.Load();
        var log = new QuestLog(quests);
        var ctx = new GameCtx(log);

        // Before the Harbor quest has started (talking from elsewhere): the default greeting.
        DialogueSession s = Talk(log, ctx, def);
        Assert.Equal("greet_default", s.Node!.Id);
        s.Close();

        // In the Harbor the quest is active.
        log.Handle(new EnteredArea("harbor"));
        s = Talk(log, ctx, def);
        Assert.Equal("greet_active", s.Node!.Id);
        s.Advance();
        Assert.Equal("menu", s.Node!.Id);
        Assert.Equal(new[] { "Start the test errand.", "Ask for a test item.", "Goodbye." }, s.Choices.Select(c => c.Text));

        // Start the test errand (StartQuest action): the TalkTo quest is active, and the choice is gone.
        s.Choose(0);
        Assert.Equal("errand_started", s.Node!.Id);
        Assert.Equal(QuestStatus.Active, log.StatusOf("test_talk_to_dockhand"));
        s.Advance();
        Assert.False(s.IsOpen);

        // Talking again publishes TalkedTo: the TalkTo objective is done.
        List<QuestUpdate> done = log.Handle(new TalkedTo("test_dockhand"));
        Assert.Equal(QuestUpdateKind.Completed, done.Last().Kind);
        Assert.Equal(QuestStatus.Completed, log.StatusOf("test_talk_to_dockhand"));
        s = DialogueSession.Begin(def, ctx)!;
        s.Advance();
        Assert.DoesNotContain(s.Choices, c => c.Text == "Start the test errand.");
        Assert.Equal(new[] { "Ask for a test item.", "Goodbye." }, s.Choices.Select(c => c.Text));

        // The item: give, the flag hides the choice; handing it back needs the item.
        s.Choose(0);
        Assert.Equal(1, ctx.ItemCount("bread"));
        Assert.True(ctx.HasFlag("test_dockhand_gift"));
        s.Advance();
        Assert.Equal(new[] { "Hand back a bread.", "Goodbye." }, s.Choices.Select(c => c.Text));
        s.Choose(0);
        Assert.Equal(0, ctx.ItemCount("bread"));
        s.Advance();
        Assert.Equal(new[] { "Goodbye." }, s.Choices.Select(c => c.Text));
        s.Choose(0);
        Assert.False(s.IsOpen);

        // The Harbor quest finished: the greeting changes.
        for (int i = 0; i < 3; i++) log.Handle(new EnemyKilled("bandit", "harbor"));
        Assert.Equal(QuestStatus.Completed, log.StatusOf("test_clear_harbor_bandits"));
        s = Talk(log, ctx, def);
        Assert.Equal("greet_done", s.Node!.Id);
    }
}

/// <summary>Reads the shipped dialogues, NPCs and area placements (resources/) without Godot, for tests.</summary>
internal sealed class ShippedDialogues
{
    public List<DialogueDef> Dialogues { get; } = new();
    public List<NpcDef> Npcs { get; } = new();
    public Dictionary<string, List<NpcPlacement>> Placements { get; } = new();
    public Dictionary<string, bool> NpcIsTestData { get; } = new();
    public Dictionary<string, bool> DialogueIsTestData { get; } = new();

    public static ShippedDialogues Load()
    {
        var r = new ShippedDialogues();
        var dialogueByPath = new Dictionary<string, string>();
        foreach (string file in Files("resources/dialogue"))
        {
            DialogueDef d = Dialogue(file, out bool test);
            r.Dialogues.Add(d);
            r.DialogueIsTestData[d.Id] = test;
            dialogueByPath[file] = d.Id;
        }
        var npcByPath = new Dictionary<string, string>();
        foreach (string file in Files("resources/npcs"))
        {
            Tres t = Tres.Read(file);
            string dialogue = Tres.ExtIds(t.Main, "Dialogue").Select(i => dialogueByPath.GetValueOrDefault(t.Ext[i], "")).FirstOrDefault() ?? "";
            string id = Tres.Str(t.Main, "Id");
            r.Npcs.Add(new NpcDef(id, Tres.Str(t.Main, "DisplayName"), dialogue));
            r.NpcIsTestData[id] = Tres.Bool(t.Main, "IsTestData");
            npcByPath[file] = id;
        }
        foreach (string file in Files("resources/world/areas"))
        {
            Tres t = Tres.Read(file);
            var list = new List<NpcPlacement>();
            foreach (string sid in Tres.SubIds(t.Main, "Npcs"))
            {
                Dictionary<string, string> p = t.Subs[sid];
                string npc = Tres.ExtIds(p, "Npc").Select(i => npcByPath.GetValueOrDefault(t.Ext[i], "")).FirstOrDefault() ?? "";
                list.Add(new NpcPlacement(npc, Tres.Int(p, "CellX", 0), Tres.Int(p, "CellY", 0), Tres.Int(p, "Facing", 3)));
            }
            if (list.Count > 0) r.Placements[Tres.Str(t.Main, "Id")] = list;
        }
        return r;
    }

    private static IEnumerable<string> Files(string dir) =>
        System.IO.Directory.GetFiles(RepoFiles.GamePath(dir), "*.tres").OrderBy(f => f, System.StringComparer.Ordinal)
            .Select(f => dir + "/" + System.IO.Path.GetFileName(f));

    private static DialogueDef Dialogue(string path, out bool isTest)
    {
        Tres t = Tres.Read(path);
        isTest = Tres.Bool(t.Main, "IsTestData");
        var nodes = new List<DialogueNodeDef>();
        foreach (string nid in Tres.SubIds(t.Main, "Nodes"))
        {
            Dictionary<string, string> n = t.Subs[nid];
            nodes.Add(new DialogueNodeDef(Tres.Str(n, "Id"), Tres.Str(n, "Speaker"), Tres.Str(n, "Text"), Tres.Bool(n, "Entry"))
            {
                Conditions = Conditions(t, n),
                Actions = Actions(t, n),
                Choices = Tres.SubIds(n, "Choices").Select(cid =>
                {
                    Dictionary<string, string> c = t.Subs[cid];
                    return new ChoiceDef(Tres.Str(c, "Text"), Tres.Str(c, "Next")) { Conditions = Conditions(t, c), Actions = Actions(t, c) };
                }).ToList(),
            });
        }
        return new DialogueDef(Tres.Str(t.Main, "Id"), nodes);
    }

    private static List<ConditionDef> Conditions(Tres t, Dictionary<string, string> owner) =>
        Tres.SubIds(owner, "Conditions").Select(i => t.Subs[i])
            .Select(c => new ConditionDef((ConditionKind)Tres.Int(c, "Kind", (int)ConditionKind.QuestActive), Tres.Str(c, "Target"), Tres.Int(c, "Count", 1))).ToList();

    private static List<ActionDef> Actions(Tres t, Dictionary<string, string> owner) =>
        Tres.SubIds(owner, "Actions").Select(i => t.Subs[i])
            .Select(a => new ActionDef((ActionKind)Tres.Int(a, "Kind", (int)ActionKind.SetFlag), Tres.Str(a, "Target"), Tres.Int(a, "Count", 1))).ToList();
}
