using System.Collections.Generic;
using Game.Core.Stats;

namespace Game.Core.Survival;

/// <summary>Words for the hunger HUD and messages (engine-free so they can be tested).</summary>
public static class HungerText
{
    public static string LevelName(HungerLevel level) => level switch
    {
        HungerLevel.WellFed => "Well fed",
        HungerLevel.Fed => "Fed",
        HungerLevel.Peckish => "Peckish",
        HungerLevel.Hungry => "Hungry",
        HungerLevel.Starving => "Starving",
        _ => "",
    };

    /// <summary>The message shown when the level gets worse; empty for levels that need none (nothing is said for Fed or WellFed).</summary>
    public static string Warning(HungerLevel level) => level switch
    {
        HungerLevel.Peckish => "You're getting peckish",
        HungerLevel.Hungry => "You're hungry: eat something soon",
        HungerLevel.Starving => "You're starving! You are losing health. Eat now",
        _ => "",
    };

    /// <summary>Message shown when the level gets better (only for climbing out of starvation).</summary>
    public static string Relief(HungerLevel previous, HungerLevel level) =>
        previous == HungerLevel.Starving && level != HungerLevel.Starving ? "You are no longer starving" : "";

    /// <summary>"Hunger 62 / 100" (whole numbers, rounded up so an almost-empty bar doesn't say 0).</summary>
    public static string Meter(float current, float max) => $"{(int)System.MathF.Ceiling(current)} / {(int)System.MathF.Ceiling(max)}";

    /// <summary>What eating did: "Ate Bread (+20 health, +30 hunger)". Zero parts are left out.</summary>
    public static string Eaten(string itemName, float healed, float fed)
    {
        var parts = new List<string>();
        if (healed > 0f) parts.Add($"+{StatText.Number(healed)} health");
        if (fed > 0f) parts.Add($"+{StatText.Number(fed)} hunger");
        return parts.Count == 0 ? $"Ate {itemName}" : $"Ate {itemName} ({string.Join(", ", parts)})";
    }

    /// <summary>Tooltip line for food ("Restores 30 hunger"); empty when the item doesn't feed.</summary>
    public static string TooltipLine(float hungerRestore) => hungerRestore > 0f ? $"Restores {StatText.Number(hungerRestore)} hunger" : "";
}
