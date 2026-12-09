using System;

namespace Game.Core.Camp;

/// <summary>
/// The tunable numbers of the camp (engine-free; the Godot <c>CampData</c> resource builds one). Every default is a first
/// guess to be tuned in play. See docs/camp.md.
/// </summary>
public sealed class CampSettings
{
    public const string DefaultStationId = "campfire";
    public const float DefaultStationRadius = 96f;

    /// <summary>The crafting station a camp acts as ("campfire"); recipes with this StationId are cooked at a camp, and an item that
    /// <c>PlacesStation</c> this id sets one up.</summary>
    public string StationId { get; }
    /// <summary>Ground px within which the camp counts as near (crafting and resting).</summary>
    public float StationRadius { get; }
    /// <summary>Fraction (0..1) of the player's maximum health one rest restores (1 = all of it).</summary>
    public float RestHealFraction { get; }
    /// <summary>Hunger spent by a rest that heals (0 = free). Never more than the player has, so resting can't starve you.</summary>
    public float RestHungerCost { get; }
    /// <summary>Seconds after a healing rest before the next one heals again (resting always saves; 0 = no wait).</summary>
    public float RestCooldownSeconds { get; }
    /// <summary>How many camps can exist at once. Placing one more removes the oldest, so 1 means "the camp moves".</summary>
    public int MaxCamps { get; }

    public CampSettings(
        string stationId = DefaultStationId,
        float stationRadius = DefaultStationRadius,
        float restHealFraction = 1f,
        float restHungerCost = 15f,
        float restCooldownSeconds = 30f,
        int maxCamps = 1)
    {
        if (string.IsNullOrWhiteSpace(stationId) || stationId.Contains(' '))
            throw new ArgumentException("The camp's station id must be set and have no spaces.", nameof(stationId));
        if (!(stationRadius > 0f) || !float.IsFinite(stationRadius))
            throw new ArgumentOutOfRangeException(nameof(stationRadius), "Station radius must be positive.");
        if (!(restHealFraction >= 0f && restHealFraction <= 1f))
            throw new ArgumentOutOfRangeException(nameof(restHealFraction), "Rest heal fraction must be 0..1.");
        if (!(restHungerCost >= 0f) || !float.IsFinite(restHungerCost))
            throw new ArgumentOutOfRangeException(nameof(restHungerCost), "Rest hunger cost must be 0 or more.");
        if (!(restCooldownSeconds >= 0f) || !float.IsFinite(restCooldownSeconds))
            throw new ArgumentOutOfRangeException(nameof(restCooldownSeconds), "Rest cooldown must be 0 or more.");
        if (maxCamps < 1) throw new ArgumentOutOfRangeException(nameof(maxCamps), "At least one camp must be allowed.");
        StationId = stationId.Trim();
        StationRadius = stationRadius;
        RestHealFraction = restHealFraction;
        RestHungerCost = restHungerCost;
        RestCooldownSeconds = restCooldownSeconds;
        MaxCamps = maxCamps;
    }
}
