using Godot;

namespace Game.Data;

/// <summary>One line of the credits: the text, an optional link (shown as a clickable link) and an optional small note under it (the licence).</summary>
[GlobalClass]
public partial class CreditLineData : Resource
{
    [Export] public string Text { get; set; } = "";
    /// <summary>Opened in the browser when the line is clicked. Empty = plain text.</summary>
    [Export] public string Url { get; set; } = "";
    /// <summary>A dim line under the text (for example the licence).</summary>
    [Export] public string Note { get; set; } = "";
}
