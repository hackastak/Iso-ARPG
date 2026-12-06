using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core.Events;
using Game.Core.Save;

namespace Game.Core.Quests;

public enum QuestStatus { NotStarted = 0, Active = 1, Completed = 2 }

public enum QuestUpdateKind { Started, Progressed, Completed }

/// <summary>Something changed in the log (for toasts and the journal). For Progressed, <see cref="Objective"/> is the
/// objective's index and Progress/Required its new count; Completed carries the quest's rewards to grant.</summary>
public sealed record QuestUpdate(QuestUpdateKind Kind, QuestDef Quest, int Objective = -1, int Progress = 0, int Required = 0);

/// <summary>
/// The player's quests: which are active or completed and each objective's progress, driven by <see cref="GameEvent"/>s.
/// Engine-free; the <c>QuestTracker</c> node feeds it bus events, grants rewards and shows toasts.
/// Rules: objectives are counted in parallel (any order); only events after a quest starts count; progress stops at
/// the objective's count; when every objective is done the quest completes once and its rewards come with the
/// <see cref="QuestUpdateKind.Completed"/> update. An <see cref="EnteredArea"/> event first auto-starts the quests that
/// start in that area, then counts (so a quest can start and reach its area at once).
/// </summary>
public sealed class QuestLog
{
    private readonly List<QuestDef> _quests;
    private readonly Dictionary<string, QuestDef> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, QuestStatus> _status = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int[]> _progress = new(StringComparer.Ordinal);

    public QuestLog(IEnumerable<QuestDef> quests)
    {
        _quests = new List<QuestDef>();
        foreach (QuestDef q in quests)
        {
            if (q == null || string.IsNullOrEmpty(q.Id) || _byId.ContainsKey(q.Id)) continue; // Validate reports these
            _quests.Add(q);
            _byId[q.Id] = q;
        }
        Reset();
    }

    public IReadOnlyList<QuestDef> Quests => _quests;
    public QuestDef? Find(string id) => _byId.TryGetValue(id, out QuestDef? q) ? q : null;
    public QuestStatus StatusOf(string id) => _status.TryGetValue(id, out QuestStatus s) ? s : QuestStatus.NotStarted;
    public int ProgressOf(string id, int objective) =>
        _progress.TryGetValue(id, out int[]? p) && objective >= 0 && objective < p.Length ? p[objective] : 0;
    public IEnumerable<QuestDef> Active => _quests.Where(q => StatusOf(q.Id) == QuestStatus.Active);
    public IEnumerable<QuestDef> Completed => _quests.Where(q => StatusOf(q.Id) == QuestStatus.Completed);

    /// <summary>Every quest back to not started.</summary>
    public void Reset()
    {
        foreach (QuestDef q in _quests)
        {
            _status[q.Id] = QuestStatus.NotStarted;
            _progress[q.Id] = new int[q.Objectives.Count];
        }
    }

    /// <summary>Starts a quest that hasn't started. Empty if it is unknown, active or done.</summary>
    public List<QuestUpdate> Start(string id)
    {
        var updates = new List<QuestUpdate>();
        if (Find(id) is not { } q || StatusOf(id) != QuestStatus.NotStarted) return updates;
        _status[id] = QuestStatus.Active;
        updates.Add(new QuestUpdate(QuestUpdateKind.Started, q));
        CompleteIfDone(q, updates);
        return updates;
    }

    /// <summary>Starts the quests marked <see cref="QuestAutoStart.NewGame"/> (call on a new game, not after a load).</summary>
    public List<QuestUpdate> StartNewGame()
    {
        var updates = new List<QuestUpdate>();
        foreach (QuestDef q in _quests)
            if (q.AutoStart == QuestAutoStart.NewGame) updates.AddRange(Start(q.Id));
        return updates;
    }

    /// <summary>Counts an event towards every active quest; returns what changed.</summary>
    public List<QuestUpdate> Handle(GameEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var updates = new List<QuestUpdate>();
        if (e is EnteredArea entered)
            foreach (QuestDef q in _quests)
                if (q.AutoStart == QuestAutoStart.EnterArea && q.StartArea == entered.AreaId) updates.AddRange(Start(q.Id));

        foreach (QuestDef q in _quests)
        {
            if (StatusOf(q.Id) != QuestStatus.Active) continue;
            int[] p = _progress[q.Id];
            bool changed = false;
            for (int i = 0; i < q.Objectives.Count; i++)
            {
                ObjectiveDef o = q.Objectives[i];
                int add = Counts(o, e);
                if (add <= 0 || p[i] >= o.Required) continue;
                p[i] = Math.Min(o.Required, p[i] + add);
                changed = true;
                updates.Add(new QuestUpdate(QuestUpdateKind.Progressed, q, i, p[i], o.Required));
            }
            if (changed) CompleteIfDone(q, updates);
        }
        return updates;
    }

    /// <summary>How much <paramref name="e"/> adds to objective <paramref name="o"/> (0 = not this one).</summary>
    public static int Counts(ObjectiveDef o, GameEvent e) => (o.Kind, e) switch
    {
        (ObjectiveKind.KillCount, EnemyKilled k) when k.EnemyType == o.Target && InArea(o, k.AreaId) => 1,
        (ObjectiveKind.ReachArea, EnteredArea a) when a.AreaId == o.Target => 1,
        (ObjectiveKind.CollectItem, ItemPickedUp p) when p.ItemId == o.Target => Math.Max(0, p.Count),
        (ObjectiveKind.TalkTo, TalkedTo t) when t.NpcId == o.Target => 1,
        _ => 0,
    };

    private static bool InArea(ObjectiveDef o, string area) => string.IsNullOrEmpty(o.Area) || o.Area == area;

    public bool AllDone(QuestDef q)
    {
        int[] p = _progress[q.Id];
        for (int i = 0; i < q.Objectives.Count; i++)
            if (p[i] < q.Objectives[i].Required) return false;
        return true;
    }

    private void CompleteIfDone(QuestDef q, List<QuestUpdate> updates)
    {
        if (q.Objectives.Count == 0 || !AllDone(q)) return;
        _status[q.Id] = QuestStatus.Completed;
        updates.Add(new QuestUpdate(QuestUpdateKind.Completed, q));
    }

    // --- saves ---------------------------------------------------------------------------------------------------

    /// <summary>Started quests only (not-started ones are the default).</summary>
    public List<QuestSaveData> ToSave()
    {
        var list = new List<QuestSaveData>();
        foreach (QuestDef q in _quests)
        {
            QuestStatus s = StatusOf(q.Id);
            if (s == QuestStatus.NotStarted) continue;
            list.Add(new QuestSaveData
            {
                Id = q.Id,
                Status = s == QuestStatus.Completed ? QuestSaveData.CompletedStatus : QuestSaveData.ActiveStatus,
                Progress = _progress[q.Id].ToList(),
            });
        }
        return list;
    }

    /// <summary>
    /// Replaces the log with a saved one. Forgiving like the rest of the save: unknown quests and bad statuses are
    /// skipped, progress is padded/cut to the objectives and clamped to their counts. Completed quests are not
    /// rewarded again. An active quest whose objectives are all done (data changed) is marked completed without
    /// rewards. Returns warnings.
    /// </summary>
    public List<string> Load(IEnumerable<QuestSaveData>? saved)
    {
        Reset();
        var warnings = new List<string>();
        foreach (QuestSaveData s in saved ?? Enumerable.Empty<QuestSaveData>())
        {
            if (s == null) continue;
            if (Find(s.Id ?? "") is not { } q)
            {
                warnings.Add($"Unknown quest '{s.Id}' skipped.");
                continue;
            }
            bool done = string.Equals(s.Status, QuestSaveData.CompletedStatus, StringComparison.OrdinalIgnoreCase);
            if (!done && !string.Equals(s.Status, QuestSaveData.ActiveStatus, StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add($"Quest '{q.Id}' has unknown status '{s.Status}'; skipped.");
                continue;
            }
            int[] p = _progress[q.Id];
            for (int i = 0; i < p.Length; i++)
            {
                int req = q.Objectives[i].Required;
                p[i] = done ? req : Math.Clamp(s.Progress != null && i < s.Progress.Count ? s.Progress[i] : 0, 0, req);
            }
            if ((s.Progress?.Count ?? 0) != p.Length && !done)
                warnings.Add($"Quest '{q.Id}' had {s.Progress?.Count ?? 0} progress value(s) for {p.Length} objective(s); repaired.");
            _status[q.Id] = done ? QuestStatus.Completed : QuestStatus.Active;
            if (!done && p.Length > 0 && AllDone(q))
            {
                _status[q.Id] = QuestStatus.Completed;
                warnings.Add($"Quest '{q.Id}' was active with every objective done; marked completed (no rewards).");
            }
        }
        return warnings;
    }
}
