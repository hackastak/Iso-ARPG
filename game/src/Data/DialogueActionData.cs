using Game.Core.Dialogue;
using Godot;

namespace Game.Data;

/// <summary>Something a dialogue node (when shown) or choice (when picked) does (a sub-resource). See docs/dialogue.md.</summary>
[GlobalClass]
public partial class DialogueActionData : Resource
{
    [Export] public ActionKind Kind { get; set; } = ActionKind.SetFlag;
    /// <summary>Quest id (StartQuest), item id (GiveItem / TakeItem) or flag name (SetFlag / ClearFlag).</summary>
    [Export] public string Target { get; set; } = "";
    /// <summary>GiveItem / TakeItem: how many.</summary>
    [Export(PropertyHint.Range, "1,999,1")] public int Count { get; set; } = 1;

    public ActionDef ToCore() => new(Kind, Target.Trim(), Count);
}
