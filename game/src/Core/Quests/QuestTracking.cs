using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core.Quests;

/// <summary>
/// Which quest the player is tracking (one at a time: its objective gets the marker, the compass and the HUD line).
/// Rules: a quest that starts becomes the tracked one (the most recently started active quest); the player can pick any
/// active quest with <see cref="Track"/> or cycle with <see cref="Next"/>; when the tracked quest completes, tracking falls back
/// to the most recently tracked or started quest that is still active, else nothing. Engine-free; the
/// <c>QuestTracker</c> node feeds it the log's updates and saves <see cref="TrackedId"/>.
/// </summary>
public sealed class QuestTracking
{
    // Active quests, most recently started or tracked first. The tracked quest is always the first.
    private readonly List<string> _recent = new();

    public string? TrackedId => _recent.Count > 0 ? _recent[0] : null;

    /// <summary>Ids in priority order (the tracked quest first); for tests and the journal.</summary>
    public IReadOnlyList<string> Order => _recent;

    public void Clear() => _recent.Clear();

    /// <summary>Follows the log's updates: tracks quests as they start, drops them as they complete.</summary>
    public void Apply(IEnumerable<QuestUpdate> updates)
    {
        foreach (QuestUpdate u in updates)
        {
            switch (u.Kind)
            {
                case QuestUpdateKind.Started:
                    MoveToFront(u.Quest.Id);
                    break;
                case QuestUpdateKind.Completed:
                    _recent.Remove(u.Quest.Id);
                    break;
            }
        }
    }

    /// <summary>Tracks an active quest. False if it isn't active (unknown, not started, completed).</summary>
    public bool Track(QuestLog log, string id)
    {
        if (log.StatusOf(id) != QuestStatus.Active) return false;
        MoveToFront(id);
        return true;
    }

    /// <summary>Tracks the next active quest after the tracked one (log order, wrapping). Returns the new id, or null with none active.</summary>
    public string? Next(QuestLog log)
    {
        List<QuestDef> active = log.Active.ToList();
        if (active.Count == 0) return null;
        int at = active.FindIndex(q => q.Id == TrackedId);
        string next = active[(at + 1) % active.Count].Id;
        MoveToFront(next);
        return next;
    }

    /// <summary>
    /// After a load: tracks <paramref name="saved"/> if it is active, otherwise the first active quest; the others follow
    /// in log order (when they started is not saved).
    /// </summary>
    public void Restore(QuestLog log, string? saved)
    {
        _recent.Clear();
        List<string> active = log.Active.Select(q => q.Id).ToList();
        if (!string.IsNullOrEmpty(saved) && active.Remove(saved)) _recent.Add(saved);
        _recent.AddRange(active);
    }

    private void MoveToFront(string id)
    {
        _recent.Remove(id);
        _recent.Insert(0, id);
    }
}

/// <summary>The objective a tracked quest points at right now.</summary>
public sealed record FocusedObjective(QuestDef Quest, int Index, int Progress, ObjectiveTarget? Target)
{
    public ObjectiveDef Objective => Quest.Objectives[Index];
}

public static class ObjectiveFocus
{
    /// <summary>
    /// The objective to show for a quest: the first unfinished one that has a target, else the first unfinished one
    /// (it gets the HUD line but no marker). Null if every objective is done or there are none.
    /// </summary>
    public static FocusedObjective? Pick(QuestDef quest, QuestLog log, TargetIndex? index)
    {
        FocusedObjective? first = null;
        for (int i = 0; i < quest.Objectives.Count; i++)
        {
            ObjectiveDef o = quest.Objectives[i];
            int p = log.ProgressOf(quest.Id, i);
            if (p >= o.Required) continue;
            ObjectiveTarget? t = index != null ? ObjectiveTargets.Resolve(o, index) : null;
            var f = new FocusedObjective(quest, i, p, t);
            if (t != null) return f;
            first ??= f;
        }
        return first;
    }

    /// <summary>The HUD line: "Quest title: Defeat the bandits 1/3".</summary>
    public static string Line(FocusedObjective f) => $"{f.Quest.Title}: {QuestText.Line(f.Objective, f.Progress)}";
}
