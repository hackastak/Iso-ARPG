using Game.Core.Dialogue;
using Godot;

namespace Game.Data;

/// <summary>A requirement on a dialogue node or choice (a sub-resource). See docs/dialogue.md.</summary>
[GlobalClass]
public partial class DialogueConditionData : Resource
{
    [Export] public ConditionKind Kind { get; set; } = ConditionKind.QuestActive;
    /// <summary>Quest id (quest kinds), item id (HasItem) or flag name (FlagSet / FlagNotSet).</summary>
    [Export] public string Target { get; set; } = "";
    /// <summary>HasItem: how many the bag must hold.</summary>
    [Export(PropertyHint.Range, "1,999,1")] public int Count { get; set; } = 1;

    public ConditionDef ToCore() => new(Kind, Target.Trim(), Count);
}
