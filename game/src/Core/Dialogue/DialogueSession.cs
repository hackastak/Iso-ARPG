using System;
using System.Collections.Generic;
using Game.Core.Quests;

namespace Game.Core.Dialogue;

/// <summary>A choice the player can pick now. <see cref="Index"/> is its position in the node's choice list.</summary>
public sealed record VisibleChoice(int Index, string Text);

/// <summary>
/// Evaluates conditions and applies actions against an <see cref="IDialogueContext"/>.
/// </summary>
public static class DialogueLogic
{
    public static bool Passes(ConditionDef c, IDialogueContext ctx) => c.Kind switch
    {
        ConditionKind.QuestNotStarted => ctx.StatusOfQuest(c.Target) == QuestStatus.NotStarted,
        ConditionKind.QuestActive => ctx.StatusOfQuest(c.Target) == QuestStatus.Active,
        ConditionKind.QuestComplete => ctx.StatusOfQuest(c.Target) == QuestStatus.Completed,
        ConditionKind.HasItem => ctx.ItemCount(c.Target) >= Math.Max(1, c.Count),
        ConditionKind.FlagSet => ctx.HasFlag(c.Target),
        ConditionKind.FlagNotSet => !ctx.HasFlag(c.Target),
        _ => false,
    };

    public static bool AllPass(IReadOnlyList<ConditionDef> conditions, IDialogueContext ctx)
    {
        foreach (ConditionDef c in conditions)
            if (!Passes(c, ctx)) return false;
        return true;
    }

    public static void Apply(ActionDef a, IDialogueContext ctx)
    {
        switch (a.Kind)
        {
            case ActionKind.StartQuest: ctx.StartQuest(a.Target); break;
            case ActionKind.GiveItem: ctx.GiveItem(a.Target, Math.Max(1, a.Count)); break;
            case ActionKind.TakeItem: ctx.TakeItem(a.Target, Math.Max(1, a.Count)); break;
            case ActionKind.SetFlag: ctx.SetFlag(a.Target, true); break;
            case ActionKind.ClearFlag: ctx.SetFlag(a.Target, false); break;
        }
    }

    public static void ApplyAll(IReadOnlyList<ActionDef> actions, IDialogueContext ctx)
    {
        foreach (ActionDef a in actions) Apply(a, ctx);
    }
}

/// <summary>
/// One conversation walking a <see cref="DialogueDef"/>. <see cref="Begin"/> picks the first entry node whose conditions
/// pass; showing a node applies its actions; <see cref="Choose"/> applies a choice's actions and moves on;
/// <see cref="Advance"/> continues a line that has no text choices (taking its first visible "continue" link, or ending).
/// Engine-free: the UI reads <see cref="Speaker"/>, <see cref="Text"/> and <see cref="Choices"/> after every step.
/// </summary>
public sealed class DialogueSession
{
    private readonly DialogueDef _def;
    private readonly IDialogueContext _ctx;
    private ChoiceDef? _continue;

    private DialogueSession(DialogueDef def, IDialogueContext ctx)
    {
        _def = def;
        _ctx = ctx;
    }

    public bool IsOpen { get; private set; }
    public DialogueNodeDef? Node { get; private set; }
    public string Speaker => Node?.Speaker ?? "";
    public string Text => Node?.Text ?? "";

    /// <summary>The text choices to show now (empty for a plain line: advance it).</summary>
    public IReadOnlyList<VisibleChoice> Choices { get; private set; } = Array.Empty<VisibleChoice>();

    /// <summary>The first entry node whose conditions pass, or null (nothing to say).</summary>
    public static DialogueNodeDef? FindEntry(DialogueDef def, IDialogueContext ctx)
    {
        foreach (DialogueNodeDef n in def.Nodes)
            if (n.Entry && DialogueLogic.AllPass(n.Conditions, ctx)) return n;
        return null;
    }

    /// <summary>Starts a conversation, or null if no entry node passes.</summary>
    public static DialogueSession? Begin(DialogueDef def, IDialogueContext ctx)
    {
        ArgumentNullException.ThrowIfNull(def);
        ArgumentNullException.ThrowIfNull(ctx);
        if (FindEntry(def, ctx) is not { } entry) return null;
        var s = new DialogueSession(def, ctx);
        s.Enter(entry);
        return s;
    }

    /// <summary>Picks a visible text choice (an index into <see cref="Choices"/>).</summary>
    public void Choose(int visibleIndex)
    {
        if (!IsOpen || Node == null || visibleIndex < 0 || visibleIndex >= Choices.Count) return;
        ChoiceDef choice = Node.Choices[Choices[visibleIndex].Index];
        Take(choice);
    }

    /// <summary>Continues a line without text choices: its first visible continue link, or the end.</summary>
    public void Advance()
    {
        if (!IsOpen || Choices.Count > 0) return;
        if (_continue != null) Take(_continue);
        else Close();
    }

    public void Close()
    {
        IsOpen = false;
        Node = null;
        Choices = Array.Empty<VisibleChoice>();
        _continue = null;
    }

    private void Take(ChoiceDef choice)
    {
        DialogueLogic.ApplyAll(choice.Actions, _ctx);
        if (string.IsNullOrEmpty(choice.Next) || _def.Find(choice.Next) is not { } next) Close();
        else Enter(next);
    }

    private void Enter(DialogueNodeDef node)
    {
        IsOpen = true;
        Node = node;
        DialogueLogic.ApplyAll(node.Actions, _ctx);
        var text = new List<VisibleChoice>();
        _continue = null;
        for (int i = 0; i < node.Choices.Count; i++)
        {
            ChoiceDef c = node.Choices[i];
            if (!DialogueLogic.AllPass(c.Conditions, _ctx)) continue;
            if (!string.IsNullOrEmpty(c.Next) && _def.Find(c.Next) is { } target && !DialogueLogic.AllPass(target.Conditions, _ctx)) continue;
            if (string.IsNullOrWhiteSpace(c.Text)) _continue ??= c;
            else text.Add(new VisibleChoice(i, c.Text));
        }
        Choices = text;
    }
}
