using Godot;

namespace Game.Data;

/// <summary>
/// What the credits screen shows (resources/credits/credits.tres). Edit this file, not code, to change the credits. It is kept in
/// step with the repo's CREDITS.md by a test (every link in CREDITS.md's asset tables must be here, and every link here must be in
/// CREDITS.md; the Gridwright credit line is required). See docs/game-shell.md.
/// </summary>
[GlobalClass]
public partial class CreditsData : Resource
{
    public const string DefaultPath = "res://resources/credits/credits.tres";

    [Export] public string Title { get; set; } = "Credits";
    [Export] public Godot.Collections.Array<CreditSectionData> Sections { get; set; } = new();
    /// <summary>Shown under the last section.</summary>
    [Export] public string Footer { get; set; } = "";
}
