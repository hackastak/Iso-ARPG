using System;

namespace Game.Core.Camp;

/// <summary>Why a camp can't be set up right now.</summary>
public enum PlaceBlock
{
    None = 0,
    Dead,
    /// <summary>A door, a swap or a boat trip is mid-fade.</summary>
    Travelling,
    Conversation,
}

/// <summary>What a press of the rest key does.</summary>
public enum RestKind
{
    /// <summary>Not close enough to a camp: nothing happens.</summary>
    NotNearCamp = 0,
    /// <summary>Health was restored (and hunger spent). The game is saved.</summary>
    Rested,
    /// <summary>Nothing to heal (already healthy) or the cooldown is running. The game is still saved.</summary>
    SavedOnly,
}

/// <summary>The outcome of a rest: what to restore and spend. <see cref="Heal"/> and <see cref="HungerCost"/> are 0 unless
/// <see cref="Kind"/> is <see cref="RestKind.Rested"/>. <see cref="Saves"/> is true for both rest kinds.</summary>
public readonly record struct RestResult(RestKind Kind, float Heal, float HungerCost, bool StartCooldown, float CooldownLeft)
{
    public bool Saves => Kind != RestKind.NotNearCamp;
}

/// <summary>Engine-free camp rules (resting and placing). Tests: tests/Game.Core.Tests/CampTests.cs.</summary>
public static class CampRules
{
    /// <summary>None when a camp can be set up now, else the first reason it can't (checked in the enum's order).</summary>
    public static PlaceBlock CheckPlace(bool isDead, bool isTravelling, bool inConversation)
        => isDead ? PlaceBlock.Dead : isTravelling ? PlaceBlock.Travelling : inConversation ? PlaceBlock.Conversation : PlaceBlock.None;

    /// <summary>
    /// Decides a rest. Resting always saves when near a camp. It heals <see cref="CampSettings.RestHealFraction"/> of the
    /// maximum (never past full) and costs <see cref="CampSettings.RestHungerCost"/> hunger (never more than the player has) only
    /// when it heals, and only when the cooldown is not running; otherwise it just saves.
    /// </summary>
    public static RestResult Rest(CampSettings settings, bool nearCamp, float health, float maxHealth, float hunger, float cooldownLeft)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!nearCamp) return new RestResult(RestKind.NotNearCamp, 0f, 0f, false, cooldownLeft);
        float cooldown = float.IsFinite(cooldownLeft) ? MathF.Max(0f, cooldownLeft) : 0f;
        float max = float.IsFinite(maxHealth) ? MathF.Max(0f, maxHealth) : 0f;
        float cur = float.IsFinite(health) ? Math.Clamp(health, 0f, max) : 0f;
        float heal = MathF.Min(max - cur, max * settings.RestHealFraction);
        if (heal <= 0f || cooldown > 0f) return new RestResult(RestKind.SavedOnly, 0f, 0f, false, cooldown);
        float have = float.IsFinite(hunger) ? MathF.Max(0f, hunger) : 0f;
        return new RestResult(RestKind.Rested, heal, MathF.Min(settings.RestHungerCost, have), settings.RestCooldownSeconds > 0f, 0f);
    }

    /// <summary>The cooldown after <paramref name="dt"/> seconds (never below 0).</summary>
    public static float TickCooldown(float left, float dt) => left > 0f && dt > 0f ? MathF.Max(0f, left - dt) : MathF.Max(0f, left);
}
