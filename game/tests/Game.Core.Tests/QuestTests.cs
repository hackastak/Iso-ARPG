using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Game.Core.Events;
using Game.Core.Quests;
using Game.Core.Save;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Event bus, quest log (progress, completion, rewards, auto-start, saves), validation and the shipped quest book.</summary>
public class QuestTests
{
    private static readonly QuestDef Bandits = new("bandits", "Clear the bandits", "",
        new[] { new ObjectiveDef(ObjectiveKind.KillCount, "bandit", 3, Area: "harbor") },
        new[] { new RewardDef("bread", 2) }, QuestAutoStart.EnterArea, "harbor");

    private static readonly QuestDef Errand = new("errand", "Errand", "Several things in any order",
        new[]
        {
            new ObjectiveDef(ObjectiveKind.CollectItem, "flint", 3),
            new ObjectiveDef(ObjectiveKind.ReachArea, "east_meadow"),
            new ObjectiveDef(ObjectiveKind.TalkTo, "smith"),
        },
        new RewardDef[0]);

    private static readonly QuestDef Opening = new("opening", "Opening", "",
        new[] { new ObjectiveDef(ObjectiveKind.ReachArea, "village") }, new RewardDef[0], QuestAutoStart.NewGame);

    private static QuestLog NewLog() => new(new[] { Bandits, Errand, Opening });

    // --- event bus -------------------------------------------------------------------------------------------------

    [Fact]
    public void Bus_DeliversByType_AndUnsubscribes()
    {
        var bus = new EventBus();
        var kills = new List<EnemyKilled>();
        var all = new List<GameEvent>();
        System.IDisposable a = bus.Subscribe<EnemyKilled>(kills.Add);
        bus.Subscribe<GameEvent>(all.Add);
        bus.Publish(new EnemyKilled("bandit", "harbor"));
        bus.Publish(new ItemPickedUp("bread", 1));
        Assert.Single(kills);
        Assert.Equal(2, all.Count);
        a.Dispose();
        a.Dispose(); // twice is fine
        bus.Publish(new EnemyKilled("bandit", "harbor"));
        Assert.Single(kills);
        Assert.Equal(1, bus.SubscriberCount);
        bus.Clear();
        Assert.Equal(0, bus.SubscriberCount);
    }

    [Fact]
    public void Bus_PublishingOrUnsubscribingWhileHandlingIsSafe()
    {
        var bus = new EventBus();
        var seen = new List<string>();
        System.IDisposable? self = null;
        self = bus.Subscribe<EnteredArea>(e =>
        {
            seen.Add("a:" + e.AreaId);
            self!.Dispose();
            bus.Publish(new TalkedTo("smith"));
        });
        bus.Subscribe<EnteredArea>(e => seen.Add("b:" + e.AreaId));
        bus.Subscribe<TalkedTo>(e => seen.Add("t:" + e.NpcId));
        bus.Publish(new EnteredArea("harbor"));
        bus.Publish(new EnteredArea("village"));
        Assert.Equal(new[] { "a:harbor", "t:smith", "b:harbor", "b:village" }, seen);
    }

    // --- quest log -------------------------------------------------------------------------------------------------

    [Fact]
    public void KillCount_StartsOnFirstEntry_CountsOnlyMatchingKills_AndCompletesOnceWithRewards()
    {
        QuestLog log = NewLog();
        Assert.Empty(log.Handle(new EnemyKilled("bandit", "harbor"))); // not started yet: doesn't count
        Assert.Equal(QuestStatus.NotStarted, log.StatusOf("bandits"));

        List<QuestUpdate> u = log.Handle(new EnteredArea("harbor"));
        Assert.Equal(QuestUpdateKind.Started, Assert.Single(u).Kind);
        Assert.Equal(QuestStatus.Active, log.StatusOf("bandits"));
        Assert.Empty(log.Handle(new EnteredArea("harbor"))); // a second entry doesn't restart it

        Assert.Empty(log.Handle(new EnemyKilled("bandit", "village"))); // wrong area
        Assert.Empty(log.Handle(new EnemyKilled("wolf", "harbor")));     // wrong type
        QuestUpdate p = Assert.Single(log.Handle(new EnemyKilled("bandit", "harbor")));
        Assert.Equal((QuestUpdateKind.Progressed, 0, 1, 3), (p.Kind, p.Objective, p.Progress, p.Required));
        log.Handle(new EnemyKilled("bandit", "harbor"));
        u = log.Handle(new EnemyKilled("bandit", "harbor"));
        Assert.Equal(new[] { QuestUpdateKind.Progressed, QuestUpdateKind.Completed }, u.Select(x => x.Kind));
        Assert.Equal(new[] { new RewardDef("bread", 2) }, u[1].Quest.Rewards);
        Assert.Equal(QuestStatus.Completed, log.StatusOf("bandits"));
        Assert.Equal(3, log.ProgressOf("bandits", 0));
        Assert.Empty(log.Handle(new EnemyKilled("bandit", "harbor"))); // done: no more updates, no second reward
        Assert.Equal(new[] { "bandits" }, log.Completed.Select(q => q.Id));
    }

    [Fact]
    public void ObjectivesCountInAnyOrder_ProgressIsCapped_AndStartIsManualWithoutAutoStart()
    {
        QuestLog log = NewLog();
        Assert.Empty(log.Handle(new EnteredArea("east_meadow")));
        Assert.Equal(QuestStatus.NotStarted, log.StatusOf("errand"));
        Assert.Equal(QuestUpdateKind.Started, Assert.Single(log.Start("errand")).Kind);
        Assert.Empty(log.Start("errand"));
        Assert.Empty(log.Start("nope"));

        log.Handle(new TalkedTo("smith"));
        log.Handle(new ItemPickedUp("flint", 2));
        Assert.Equal(2, log.ProgressOf("errand", 0));
        log.Handle(new ItemPickedUp("flint", 5)); // capped at 3
        Assert.Equal(3, log.ProgressOf("errand", 0));
        Assert.Equal(QuestStatus.Active, log.StatusOf("errand"));
        List<QuestUpdate> u = log.Handle(new EnteredArea("east_meadow"));
        Assert.Equal(QuestUpdateKind.Completed, u.Last().Kind);
        Assert.Equal(QuestStatus.Completed, log.StatusOf("errand"));
    }

    [Fact]
    public void NewGameQuestsStartOnlyOnStartNewGame()
    {
        QuestLog log = NewLog();
        Assert.Equal(QuestStatus.NotStarted, log.StatusOf("opening"));
        List<QuestUpdate> u = log.StartNewGame();
        Assert.Equal("opening", Assert.Single(u).Quest.Id);
        Assert.Equal(new[] { "opening" }, log.Active.Select(q => q.Id));
        Assert.Equal(QuestUpdateKind.Completed, log.Handle(new EnteredArea("village")).Last().Kind);
    }

    [Fact]
    public void AutoStartAndReachInTheSameEvent()
    {
        var q = new QuestDef("arrive", "Arrive", "", new[] { new ObjectiveDef(ObjectiveKind.ReachArea, "harbor") },
            new RewardDef[0], QuestAutoStart.EnterArea, "harbor");
        var log = new QuestLog(new[] { q });
        Assert.Equal(new[] { QuestUpdateKind.Started, QuestUpdateKind.Progressed, QuestUpdateKind.Completed },
            log.Handle(new EnteredArea("harbor")).Select(x => x.Kind));
    }

    [Fact]
    public void BadOrDuplicateQuestsAreSkippedByTheLog()
    {
        var log = new QuestLog(new[] { Bandits, Bandits with { Title = "dupe" }, Bandits with { Id = "" } });
        Assert.Single(log.Quests);
        Assert.Equal("Clear the bandits", log.Find("bandits")!.Title);
    }

    [Fact]
    public void Counts_MatchesKindsTargetsAndAreas()
    {
        var kill = new ObjectiveDef(ObjectiveKind.KillCount, "bandit", 2);
        Assert.Equal(1, QuestLog.Counts(kill, new EnemyKilled("bandit", "")));
        Assert.Equal(0, QuestLog.Counts(kill, new ItemPickedUp("bandit", 1)));
        Assert.Equal(0, QuestLog.Counts(new ObjectiveDef(ObjectiveKind.CollectItem, "flint", 2), new ItemPickedUp("flint", -3)));
        Assert.Equal(1, new ObjectiveDef(ObjectiveKind.ReachArea, "x", 5).Required);
        Assert.Equal(1, new ObjectiveDef(ObjectiveKind.KillCount, "x", 0).Required);
    }

    // --- saves -----------------------------------------------------------------------------------------------------

    [Fact]
    public void SaveRoundTrip_KeepsStatusAndProgress_AndCompletedQuestsDontRewardAgain()
    {
        QuestLog log = NewLog();
        log.Handle(new EnteredArea("harbor"));
        log.Handle(new EnemyKilled("bandit", "harbor"));
        log.StartNewGame();
        log.Handle(new EnteredArea("village")); // completes "opening"

        var data = new SaveGameData { Quests = log.ToSave() };
        Assert.True(SaveSerializer.TryFromJson(SaveSerializer.ToJson(data), out SaveGameData? back, out string err), err);
        Assert.Equal(2, back!.Quests.Count); // started quests only

        QuestLog again = NewLog();
        Assert.Empty(again.Load(back.Quests));
        Assert.Equal(QuestStatus.Active, again.StatusOf("bandits"));
        Assert.Equal(1, again.ProgressOf("bandits", 0));
        Assert.Equal(QuestStatus.Completed, again.StatusOf("opening"));
        Assert.Equal(QuestStatus.NotStarted, again.StatusOf("errand"));
        Assert.Empty(again.StartNewGame()); // already done
        Assert.Empty(again.Handle(new EnteredArea("harbor"))); // already started: no restart
        again.Handle(new EnemyKilled("bandit", "harbor"));
        Assert.Equal(QuestUpdateKind.Completed, again.Handle(new EnemyKilled("bandit", "harbor")).Last().Kind);
    }

    [Fact]
    public void Load_IsForgiving()
    {
        QuestLog log = NewLog();
        log.Handle(new EnteredArea("harbor")); // replaced by the load
        List<string> warnings = log.Load(new[]
        {
            new QuestSaveData { Id = "gone", Status = "active" },
            new QuestSaveData { Id = "bandits", Status = "weird" },
            new QuestSaveData { Id = "errand", Status = "ACTIVE", Progress = new List<int> { 99, -4 } }, // short, out of range
            null!,
        });
        Assert.Equal(3, warnings.Count);
        Assert.Equal(QuestStatus.NotStarted, log.StatusOf("bandits"));
        Assert.Equal(QuestStatus.Active, log.StatusOf("errand"));
        Assert.Equal(new[] { 3, 0, 0 }, Enumerable.Range(0, 3).Select(i => log.ProgressOf("errand", i)));

        // Active with everything done (the quest's data changed): completed, with a warning, no rewards.
        warnings = log.Load(new[] { new QuestSaveData { Id = "bandits", Progress = new List<int> { 3 } } });
        Assert.Single(warnings);
        Assert.Equal(QuestStatus.Completed, log.StatusOf("bandits"));
        Assert.Empty(log.Load(null));
        Assert.Equal(QuestStatus.NotStarted, log.StatusOf("bandits"));
    }

    [Fact]
    public void SaveV2_MigratesToV3WithNoQuests()
    {
        const string v2 = """
        { "version": 2, "area": "harbor", "player": { "x": 1, "y": 2, "health": 50 }, "world": { "harbor": { "visited": true } } }
        """;
        Assert.True(SaveSerializer.TryFromJson(v2, out SaveGameData? d, out string err), err);
        Assert.Empty(d!.Quests);
        List<string> notes = SaveSerializer.Migrate(d, "village", id => id is "village" or "harbor");
        Assert.Contains(notes, n => n.Contains("v3"));
        Assert.Equal(SaveSerializer.CurrentVersion, d.Version);
        Assert.Equal("harbor", d.Area);
        Assert.True(d.World["harbor"].Visited);
        Assert.True(SaveSerializer.TryFromJson($"{{\"version\":{SaveSerializer.CurrentVersion}, \"area\": \"village\", \"quests\": null}}", out SaveGameData? n3, out _));
        Assert.NotNull(n3!.Quests);
        Assert.Empty(SaveSerializer.Migrate(n3, "village"));
    }

    // --- text ------------------------------------------------------------------------------------------------------

    [Fact]
    public void Text_LinesAndToasts()
    {
        ObjectiveDef kill = Bandits.Objectives[0];
        Assert.Equal("Defeat 3 bandit in harbor 1/3", QuestText.Line(kill, 1));
        Assert.Equal("Defeat 3 bandit in harbor (done)", QuestText.Line(kill, 3));
        Assert.Equal("Go to east_meadow", QuestText.Line(Errand.Objectives[1], 0));
        Assert.Equal("Custom 0/2", QuestText.Line(new ObjectiveDef(ObjectiveKind.TalkTo, "smith", 2, Text: " Custom "), 0));
        Assert.Equal("New quest: Clear the bandits", QuestText.Toast(new QuestUpdate(QuestUpdateKind.Started, Bandits)));
        Assert.Equal("Clear the bandits: Defeat 3 bandit in harbor 2/3",
            QuestText.Toast(new QuestUpdate(QuestUpdateKind.Progressed, Bandits, 0, 2, 3)));
        Assert.Equal("Quest complete: Clear the bandits", QuestText.Toast(new QuestUpdate(QuestUpdateKind.Completed, Bandits)));
    }

    // --- validation ------------------------------------------------------------------------------------------------

    [Fact]
    public void Validate_AcceptsGoodData()
    {
        var chapters = new[] { new ChapterDef("c1", "One", new[] { "bandits", "errand" }, new string[0]) };
        Assert.Empty(QuestValidation.Validate(new[] { Bandits, Errand, Opening }, chapters,
            id => id is "bread" or "flint", id => id is "harbor" or "east_meadow" or "village", id => id == "bandit", id => id == "smith"));
    }

    [Fact]
    public void Validate_ReportsBadData()
    {
        var bad = new[]
        {
            new QuestDef("", "x", "", new[] { Bandits.Objectives[0] }, new RewardDef[0]),
            Bandits,
            Bandits with { Title = "" },  // duplicate id, no title
            new QuestDef("empty", "Empty", "", new ObjectiveDef[0], new RewardDef[0]),
            new QuestDef("objs", "Objs", "", new[]
            {
                new ObjectiveDef(ObjectiveKind.KillCount, "", 1),
                new ObjectiveDef(ObjectiveKind.KillCount, "dragon", 0),
                new ObjectiveDef(ObjectiveKind.ReachArea, "moon", 2),
                new ObjectiveDef(ObjectiveKind.TalkTo, "smith", 1, Area: "harbor"),
                new ObjectiveDef(ObjectiveKind.CollectItem, "gold_bar", 1, Area: "atlantis"),
                new ObjectiveDef(ObjectiveKind.TalkTo, "ghost"),
            }, new[] { new RewardDef("", 1), new RewardDef("cake", 0) }),
            new QuestDef("start1", "S1", "", Opening.Objectives, new RewardDef[0], QuestAutoStart.EnterArea, ""),
            new QuestDef("start2", "S2", "", Opening.Objectives, new RewardDef[0], QuestAutoStart.EnterArea, "moon"),
            new QuestDef("start3", "S3", "", Opening.Objectives, new RewardDef[0], QuestAutoStart.None, "village"),
        };
        var chapters = new[]
        {
            new ChapterDef("c1", "", new[] { "bandits", "bandits", "ghost" }, new string[0]),
            new ChapterDef("c1", "Again", new[] { "objs" }, new string[0]),
            new ChapterDef("c2", "Two", new[] { "objs" }, new string[0]),
            new ChapterDef("", "None", new string[0], new string[0]),
        };
        List<string> e = QuestValidation.Validate(bad, chapters,
            id => id == "bread", id => id is "harbor" or "village", id => id == "bandit", id => id == "smith");
        string all = string.Join("\n", e);
        foreach (string expected in new[]
        {
            "A quest has no id.", "Duplicate quest id 'bandits'.", "quest bandits: no title.", "quest empty: no objectives.",
            "objective 1 (KillCount): no target.", "NPC 'ghost' doesn't exist.", "count 0 must be at least 1.", "enemy type 'dragon' doesn't exist.",
            "objective 3 (ReachArea): count must be 1.", "area 'moon' doesn't exist.", "only applies to KillCount and CollectItem.",
            "area 'atlantis' doesn't exist.", "item 'gold_bar' doesn't exist.", "a reward has no item.",
            "reward item 'cake' doesn't exist.", "reward 'cake' count 0", "quest start1: starts on entering an area but StartArea is empty.",
            "quest start2: start area 'moon' doesn't exist.", "quest start3: StartArea is set but AutoStart is None",
            "chapter c1: no title.", "chapter c1: quest 'bandits' is listed twice.", "chapter c1: quest 'ghost' is not in the quest book.",
            "Duplicate chapter id 'c1'.", "chapter c2: quest 'objs' is also in chapter 'c1'.", "A chapter has no id.",
        })
            Assert.Contains(expected, all);
    }

    // --- shipped data ------------------------------------------------------------------------------------------------

    [Fact]
    public void ShippedQuestBook_IsValid_AndHasTheHarborTestQuest()
    {
        (List<QuestDef> quests, List<ChapterDef> chapters) = ShippedQuests.Load();
        (_, List<Game.Core.World.AreaDef> areas, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        var items = new HashSet<string>(Regex.Matches(RepoFiles.Read("resources/items/item_database.tres"), "path=\"res://resources/items/([^\"]+)\\.tres\"")
            .Select(m => Regex.Match(RepoFiles.Read($"resources/items/{m.Groups[1].Value}.tres"), "\\nId = \"([^\"]*)\"").Groups[1].Value));
        var enemies = new HashSet<string>(System.IO.Directory.GetFiles(RepoFiles.GamePath("resources/enemies"), "*.tres")
            .Select(f => Regex.Match(System.IO.File.ReadAllText(f), "\\nId = \"([^\"]*)\"").Groups[1].Value));
        var npcs = new HashSet<string>(System.IO.Directory.GetFiles(RepoFiles.GamePath("resources/npcs"), "*.tres")
            .Select(f => Regex.Match(System.IO.File.ReadAllText(f), "\\nId = \"([^\"]*)\"").Groups[1].Value));
        Assert.Empty(QuestValidation.Validate(quests, chapters, items.Contains, id => areas.Any(a => a.Id == id), enemies.Contains, npcs.Contains));

        QuestDef q = Assert.Single(quests, x => x.Id == "test_clear_harbor_bandits");
        Assert.True(q.IsTestData);
        Assert.Contains("TEST", q.Description);
        Assert.Equal((QuestAutoStart.EnterArea, "harbor"), (q.AutoStart, q.StartArea));
        ObjectiveDef o = Assert.Single(q.Objectives);
        Assert.Equal((ObjectiveKind.KillCount, "bandit", 3, "harbor"), (o.Kind, o.Target, o.Count, o.Area));
        Assert.Equal(maps["harbor"].EnemySpawns.Count, o.Count); // "the 3 Harbor bandits": exactly the Harbor's spawns
        Assert.Equal(new[] { new RewardDef("bread", 2) }, q.Rewards);
        ChapterDef c = Assert.Single(chapters);
        Assert.Contains(q.Id, c.QuestIds);
        QuestDef talk = Assert.Single(quests, x => x.Id == "test_talk_to_dockhand");
        Assert.True(talk.IsTestData);
        Assert.Equal(QuestAutoStart.None, talk.AutoStart);
        Assert.Equal((ObjectiveKind.TalkTo, "test_dockhand"), (talk.Objectives[0].Kind, talk.Objectives[0].Target));
        Assert.Contains(talk.Id, c.QuestIds);
        Assert.Empty(c.Requirements); // gating is undecided
    }

    [Fact]
    public void ShippedTestQuest_CompletesFromTheHarborEvents()
    {
        (List<QuestDef> quests, _) = ShippedQuests.Load();
        var log = new QuestLog(quests);
        Assert.Empty(log.StartNewGame());
        log.Handle(new EnteredArea("village"));
        Assert.Equal(QuestStatus.NotStarted, log.StatusOf("test_clear_harbor_bandits"));
        log.Handle(new EnteredArea("harbor"));
        for (int i = 0; i < 2; i++) log.Handle(new EnemyKilled("bandit", "harbor"));
        log.Handle(new EnemyKilled("bandit", "village"));
        Assert.Equal(QuestStatus.Active, log.StatusOf("test_clear_harbor_bandits"));
        Assert.Equal(QuestUpdateKind.Completed, log.Handle(new EnemyKilled("bandit", "harbor")).Last().Kind);
    }

    [Fact]
    public void ShippedEnemyData_HasATypeIdForQuests()
    {
        Assert.Contains("\nId = \"bandit\"", RepoFiles.Read("resources/enemies/bandit.tres"));
    }

    [Fact]
    public void JournalAction_IsBoundToJ()
    {
        string project = RepoFiles.Read("project.godot");
        Assert.Matches(new Regex("\\njournal=\\{[^}]*\"physical_keycode\":74"), project);
        Assert.Contains("AddKey(Journal, Key.J)", RepoFiles.Read("src/Nodes/InputSetup.cs"));
    }
}

/// <summary>Reads resources/quests/quest_book.tres and its quests/chapters without Godot, for tests.</summary>
internal static class ShippedQuests
{
    public static (List<QuestDef> Quests, List<ChapterDef> Chapters) Load()
    {
        string book = RepoFiles.Read("resources/quests/quest_book.tres");
        var paths = Ext(book);
        var quests = new List<QuestDef>();
        var byPath = new Dictionary<string, QuestDef>();
        foreach (string id in ArrayIds(book, "Quests"))
        {
            QuestDef q = Quest(paths[id]);
            quests.Add(q);
            byPath[paths[id]] = q;
        }
        var chapters = new List<ChapterDef>();
        foreach (string id in ArrayIds(book, "Chapters"))
        {
            string text = RepoFiles.Read(paths[id]);
            var cp = Ext(text);
            var qids = ArrayIds(text, "Quests").Select(x => byPath.TryGetValue(cp[x], out QuestDef? q) ? q.Id : Quest(cp[x]).Id).ToList();
            var req = Regex.Match(text, "\\nRequirements = Array\\[String\\]\\(\\[(.*)\\]\\)").Groups[1].Value;
            chapters.Add(new ChapterDef(Str(text, "Id"), Str(text, "Title"), qids,
                Regex.Matches(req, "\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToList()));
        }
        return (quests, chapters);
    }

    private static QuestDef Quest(string path)
    {
        string text = RepoFiles.Read(path);
        var ext = Ext(text);
        var subs = Regex.Matches(text, "\\[sub_resource type=\"Resource\" id=\"([^\"]+)\"\\]\\n((?:[^\\[\\n].*\\n?)*)")
            .ToDictionary(m => m.Groups[1].Value, m => "\n" + m.Groups[2].Value);
        string res = text[text.IndexOf("[resource]")..];
        var objectives = SubIds(res, "Objectives").Select(s => subs[s]).Select(s => new ObjectiveDef(
            (ObjectiveKind)Int(s, "Kind", 0), Str(s, "Target"), Int(s, "Count", 1), Str(s, "Area"), Str(s, "Text"), Aim(s))).ToList();
        var rewards = SubIds(res, "Rewards").Select(s => subs[s]).Select(s => new RewardDef(
            Str(RepoFiles.Read(ext[Regex.Match(s, "\\nItem = ExtResource\\(\"([^\"]+)\"\\)").Groups[1].Value]), "Id"), Int(s, "Count", 1))).ToList();
        return new QuestDef(Str(res, "Id"), Str(res, "Title"), Str(res, "Description"), objectives, rewards,
            (QuestAutoStart)Int(res, "AutoStart", 0), Str(res, "StartArea"), Regex.IsMatch(res, "\\nIsTestData = true"));
    }

    /// <summary>The optional marker target of an objective sub-resource (TargetArea / TargetObject / TargetMarker / TargetCell).</summary>
    private static ObjectiveAim? Aim(string s)
    {
        Match cell = Regex.Match(s, "\\nTargetCell = Vector2i\\((-?\\d+), (-?\\d+)\\)");
        bool hasCell = cell.Success && (int.Parse(cell.Groups[1].Value) >= 0 || int.Parse(cell.Groups[2].Value) >= 0);
        var aim = new ObjectiveAim(Str(s, "TargetArea"), hasCell ? int.Parse(cell.Groups[1].Value) : null,
            hasCell ? int.Parse(cell.Groups[2].Value) : null, Str(s, "TargetObject"), Str(s, "TargetMarker"));
        return aim.IsEmpty ? null : aim;
    }

    private static Dictionary<string, string> Ext(string text) =>
        Regex.Matches(text, "\\[ext_resource [^\\]]*path=\"res://([^\"]+)\" id=\"([^\"]+)\"\\]").ToDictionary(m => m.Groups[2].Value, m => m.Groups[1].Value);
    private static IEnumerable<string> ArrayIds(string text, string key) =>
        Regex.Matches(Regex.Match(text, $"\\n{key} = Array\\[[^\\]]+\\]\\(\\[(.*)\\]\\)").Groups[1].Value, "ExtResource\\(\"([^\"]+)\"\\)").Select(m => m.Groups[1].Value);
    private static IEnumerable<string> SubIds(string text, string key) =>
        Regex.Matches(Regex.Match(text, $"\\n{key} = Array\\[[^\\]]+\\]\\(\\[(.*)\\]\\)").Groups[1].Value, "SubResource\\(\"([^\"]+)\"\\)").Select(m => m.Groups[1].Value);
    private static string Str(string text, string key) => Regex.Match(text, $"\\n{key} = \"([^\"]*)\"").Groups[1].Value;
    private static int Int(string text, string key, int fallback) =>
        Regex.Match(text, $"\\n{key} = (-?\\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : fallback;
}
