using Godot;

namespace Game.Data;

/// <summary>A titled group of credit lines.</summary>
[GlobalClass]
public partial class CreditSectionData : Resource
{
    [Export] public string Heading { get; set; } = "";
    [Export] public Godot.Collections.Array<CreditLineData> Lines { get; set; } = new();
}
