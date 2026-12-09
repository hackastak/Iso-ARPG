using System;
using Game.Core.Items;

namespace Game.Core.Survival;

/// <summary>The outcome of trying to eat or drink something: whether it works, what it does, and the message to show.</summary>
/// <param name="Allowed">False = nothing is used up.</param>
/// <param name="Heal">Health that would be restored (already limited to what fits).</param>
/// <param name="Hunger">Hunger that would be restored (already limited to what fits).</param>
public readonly record struct FoodUse(bool Allowed, float Heal, float Hunger, string Refusal);

/// <summary>
/// Decides whether a consumable can be used now. The rule: using it must do something. A food that heals and fills is
/// eaten if EITHER helps (bread at full health still feeds you; a hungry but unhurt player can eat), and refused with
/// a clear message only when both would be wasted. An item with no heal and no hunger effect behaves as before
/// (always usable). Engine-free.
/// </summary>
public static class FoodRules
{
    /// <param name="hungerCurrent">The hunger meter now, or null when there is no hunger system (hunger is then ignored).</param>
    public static FoodUse Evaluate(ItemDef def, float health, float maxHealth, float? hungerCurrent, float? hungerMax)
    {
        ArgumentNullException.ThrowIfNull(def);
        bool hasHunger = hungerCurrent.HasValue && hungerMax.HasValue && hungerMax.Value > 0f;
        bool heals = def.HealAmount > 0f;
        bool feeds = def.HungerRestore > 0f && hasHunger;

        float heal = heals ? Math.Clamp(maxHealth - health, 0f, def.HealAmount) : 0f;
        float hunger = feeds ? Math.Clamp(hungerMax!.Value - hungerCurrent!.Value, 0f, def.HungerRestore) : 0f;

        if (!heals && def.HungerRestore <= 0f) return new FoodUse(true, 0f, 0f, ""); // no effects at all: always usable, as before
        if (!heals && !feeds) return new FoodUse(false, 0f, 0f, "Nothing happens"); // only feeds, but there is no hunger meter
        if (heal > 0f || hunger > 0f) return new FoodUse(true, heal, hunger, "");
        if (heals && feeds) return new FoodUse(false, 0f, 0f, "You're not hungry and already at full health");
        if (feeds) return new FoodUse(false, 0f, 0f, "You're not hungry");
        return new FoodUse(false, 0f, 0f, "Already at full health");
    }
}
