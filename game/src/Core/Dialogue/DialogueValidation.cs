using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core.Dialogue;

/// <summary>Data checks for dialogues (used by the tests and, when the game starts, logged by the DialogueController).</summary>
public static class DialogueValidation
{
    /// <summary>Choices a node can show: the number keys 1..9 pick them.</summary>
    public const int MaxChoices = 9;

    /// <summary>
    /// Errors in the dialogues. The optional lookups check quest ids (conditions, StartQuest) and item ids (conditions,
    /// give/take) against the game's data.
    /// </summary>
    public static List<string> Validate(IReadOnlyList<DialogueDef> dialogues, Func<string, bool>? questExists = null,
        Func<string, bool>? itemExists = null)
    {
        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (DialogueDef d in dialogues)
        {
            if (string.IsNullOrWhiteSpace(d.Id)) { errors.Add("A dialogue has no id."); continue; }
            if (!ids.Add(d.Id)) errors.Add($"Duplicate dialogue id '{d.Id}'.");
            Check(d, errors, questExists, itemExists);
        }
        return errors;
    }

    private static void Check(DialogueDef d, List<string> errors, Func<string, bool>? questExists, Func<string, bool>? itemExists)
    {
        string w = $"dialogue {d.Id}";
        if (d.Nodes.Count == 0) { errors.Add($"{w}: no nodes."); return; }

        var nodeIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (DialogueNodeDef n in d.Nodes)
        {
            if (string.IsNullOrWhiteSpace(n.Id)) errors.Add($"{w}: a node has no id.");
            else if (!nodeIds.Add(n.Id)) errors.Add($"{w}: duplicate node id '{n.Id}'.");
        }

        var entries = d.Nodes.Where(n => n.Entry).ToList();
        if (entries.Count == 0) errors.Add($"{w}: no entry node (mark the node a conversation starts at as Entry).");
        else if (entries[^1].Conditions.Count > 0)
            errors.Add($"{w}: the last entry node '{entries[^1].Id}' has conditions, so the conversation might not start; make it unconditional.");

        var reachable = new HashSet<string>(entries.Select(e => e.Id), StringComparer.Ordinal);
        var queue = new Queue<DialogueNodeDef>(entries);
        while (queue.Count > 0)
            foreach (ChoiceDef c in queue.Dequeue().Choices)
                if (!string.IsNullOrEmpty(c.Next) && d.Find(c.Next) is { } t && reachable.Add(t.Id)) queue.Enqueue(t);

        foreach (DialogueNodeDef n in d.Nodes)
        {
            if (string.IsNullOrWhiteSpace(n.Id)) continue;
            string nw = $"{w} node '{n.Id}'";
            if (string.IsNullOrWhiteSpace(n.Text)) errors.Add($"{nw}: no text.");
            if (!reachable.Contains(n.Id)) errors.Add($"{nw}: unreachable (not an entry and no choice leads to it).");
            CheckConditions(n.Conditions, nw, errors, questExists, itemExists);
            CheckActions(n.Actions, nw, errors, questExists, itemExists);

            if (n.Choices.Count > MaxChoices) errors.Add($"{nw}: {n.Choices.Count} choices (at most {MaxChoices}).");
            int blank = n.Choices.Count(c => string.IsNullOrWhiteSpace(c.Text));
            if (blank > 0 && blank < n.Choices.Count) errors.Add($"{nw}: mixes continue links (empty text) and text choices.");
            for (int i = 0; i < n.Choices.Count; i++)
            {
                ChoiceDef c = n.Choices[i];
                string cw = $"{nw} choice {i + 1}";
                if (!string.IsNullOrEmpty(c.Next) && d.Find(c.Next) == null) errors.Add($"{cw}: leads to unknown node '{c.Next}'.");
                CheckConditions(c.Conditions, cw, errors, questExists, itemExists);
                CheckActions(c.Actions, cw, errors, questExists, itemExists);
            }
        }
    }

    private static void CheckConditions(IReadOnlyList<ConditionDef> list, string w, List<string> errors,
        Func<string, bool>? questExists, Func<string, bool>? itemExists)
    {
        foreach (ConditionDef c in list)
        {
            if (string.IsNullOrWhiteSpace(c.Target)) { errors.Add($"{w}: condition {c.Kind} has no target."); continue; }
            switch (c.Kind)
            {
                case ConditionKind.QuestNotStarted or ConditionKind.QuestActive or ConditionKind.QuestComplete:
                    if (questExists != null && !questExists(c.Target)) errors.Add($"{w}: condition {c.Kind}: quest '{c.Target}' doesn't exist.");
                    break;
                case ConditionKind.HasItem:
                    if (c.Count < 1) errors.Add($"{w}: condition HasItem: count {c.Count} must be at least 1.");
                    if (itemExists != null && !itemExists(c.Target)) errors.Add($"{w}: condition HasItem: item '{c.Target}' doesn't exist.");
                    break;
                case ConditionKind.FlagSet or ConditionKind.FlagNotSet:
                    if (!GameFlags.IsValidName(c.Target)) errors.Add($"{w}: condition {c.Kind}: flag name '{c.Target}' must be letters, digits and underscores.");
                    break;
                default:
                    errors.Add($"{w}: unknown condition kind {(int)c.Kind}."); break;
            }
        }
    }

    private static void CheckActions(IReadOnlyList<ActionDef> list, string w, List<string> errors,
        Func<string, bool>? questExists, Func<string, bool>? itemExists)
    {
        foreach (ActionDef a in list)
        {
            if (string.IsNullOrWhiteSpace(a.Target)) { errors.Add($"{w}: action {a.Kind} has no target."); continue; }
            switch (a.Kind)
            {
                case ActionKind.StartQuest:
                    if (questExists != null && !questExists(a.Target)) errors.Add($"{w}: action StartQuest: quest '{a.Target}' doesn't exist.");
                    break;
                case ActionKind.GiveItem or ActionKind.TakeItem:
                    if (a.Count < 1) errors.Add($"{w}: action {a.Kind}: count {a.Count} must be at least 1.");
                    if (itemExists != null && !itemExists(a.Target)) errors.Add($"{w}: action {a.Kind}: item '{a.Target}' doesn't exist.");
                    break;
                case ActionKind.SetFlag or ActionKind.ClearFlag:
                    if (!GameFlags.IsValidName(a.Target)) errors.Add($"{w}: action {a.Kind}: flag name '{a.Target}' must be letters, digits and underscores.");
                    break;
                default:
                    errors.Add($"{w}: unknown action kind {(int)a.Kind}."); break;
            }
        }
    }
}
