using System;
using System.Collections.Generic;

namespace Game.Core.Quests;

/// <summary>Data checks for quests and chapters (used by the tests and, when the game starts, logged by the QuestTracker).</summary>
public static class QuestValidation
{
    /// <summary>
    /// Errors in the quest book. The optional lookups check ids against the game's data: item ids (CollectItem targets,
    /// rewards), area ids (ReachArea targets, Area filters, StartArea), enemy type ids (KillCount targets), NPC ids (TalkTo targets).
    /// </summary>
    public static List<string> Validate(IReadOnlyList<QuestDef> quests, IReadOnlyList<ChapterDef> chapters,
        Func<string, bool>? itemExists = null, Func<string, bool>? areaExists = null, Func<string, bool>? enemyExists = null, Func<string, bool>? npcExists = null)
    {
        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (QuestDef q in quests)
        {
            if (string.IsNullOrWhiteSpace(q.Id)) { errors.Add("A quest has no id."); continue; }
            string w = $"quest {q.Id}";
            if (!ids.Add(q.Id)) errors.Add($"Duplicate quest id '{q.Id}'.");
            if (string.IsNullOrWhiteSpace(q.Title)) errors.Add($"{w}: no title.");
            if (q.Objectives.Count == 0) errors.Add($"{w}: no objectives.");
            for (int i = 0; i < q.Objectives.Count; i++)
            {
                ObjectiveDef o = q.Objectives[i];
                string ow = $"{w} objective {i + 1} ({o.Kind})";
                if (string.IsNullOrWhiteSpace(o.Target)) { errors.Add($"{ow}: no target."); continue; }
                if (o.Count < 1) errors.Add($"{ow}: count {o.Count} must be at least 1.");
                if (o.Kind == ObjectiveKind.ReachArea && o.Count != 1) errors.Add($"{ow}: count must be 1.");
                if (!string.IsNullOrEmpty(o.Area) && o.Kind is not (ObjectiveKind.KillCount or ObjectiveKind.CollectItem))
                    errors.Add($"{ow}: an area filter only applies to KillCount and CollectItem.");
                if (!string.IsNullOrEmpty(o.Area) && areaExists != null && !areaExists(o.Area))
                    errors.Add($"{ow}: area '{o.Area}' doesn't exist.");
                switch (o.Kind)
                {
                    case ObjectiveKind.KillCount when enemyExists != null && !enemyExists(o.Target):
                        errors.Add($"{ow}: enemy type '{o.Target}' doesn't exist."); break;
                    case ObjectiveKind.ReachArea when areaExists != null && !areaExists(o.Target):
                        errors.Add($"{ow}: area '{o.Target}' doesn't exist."); break;
                    case ObjectiveKind.CollectItem when itemExists != null && !itemExists(o.Target):
                        errors.Add($"{ow}: item '{o.Target}' doesn't exist."); break;
                    case ObjectiveKind.TalkTo when npcExists != null && !npcExists(o.Target):
                        errors.Add($"{ow}: NPC '{o.Target}' doesn't exist."); break;
                }
            }
            foreach (RewardDef r in q.Rewards)
            {
                if (string.IsNullOrWhiteSpace(r.ItemId)) errors.Add($"{w}: a reward has no item.");
                else if (itemExists != null && !itemExists(r.ItemId)) errors.Add($"{w}: reward item '{r.ItemId}' doesn't exist.");
                if (r.Count < 1) errors.Add($"{w}: reward '{r.ItemId}' count {r.Count} must be at least 1.");
            }
            if (q.AutoStart == QuestAutoStart.EnterArea)
            {
                if (string.IsNullOrEmpty(q.StartArea)) errors.Add($"{w}: starts on entering an area but StartArea is empty.");
                else if (areaExists != null && !areaExists(q.StartArea)) errors.Add($"{w}: start area '{q.StartArea}' doesn't exist.");
            }
            else if (!string.IsNullOrEmpty(q.StartArea))
                errors.Add($"{w}: StartArea is set but AutoStart is {q.AutoStart} (only EnterArea uses it).");
        }

        var chapterIds = new HashSet<string>(StringComparer.Ordinal);
        var inChapter = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ChapterDef c in chapters)
        {
            if (string.IsNullOrWhiteSpace(c.Id)) { errors.Add("A chapter has no id."); continue; }
            if (!chapterIds.Add(c.Id)) errors.Add($"Duplicate chapter id '{c.Id}'.");
            if (string.IsNullOrWhiteSpace(c.Title)) errors.Add($"chapter {c.Id}: no title.");
            foreach (string qid in c.QuestIds)
            {
                if (!ids.Contains(qid)) errors.Add($"chapter {c.Id}: quest '{qid}' is not in the quest book.");
                else if (inChapter.TryGetValue(qid, out string? other))
                    errors.Add(other == c.Id ? $"chapter {c.Id}: quest '{qid}' is listed twice."
                                             : $"chapter {c.Id}: quest '{qid}' is also in chapter '{other}'.");
                else inChapter[qid] = c.Id;
            }
        }
        return errors;
    }
}
