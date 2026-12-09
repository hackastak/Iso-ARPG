using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core.Stats;
using Game.Core.Survival;
using Godot;

namespace Game.Data;

/// <summary>
/// The hunger system's tunable numbers (resources/survival/hunger.tres, set on the Player's "Hunger" node). Every value
/// is a FIRST GUESS to be tuned by feel: how long a full meter lasts, where the warnings start, how hard starvation
/// bites, and an optional bonus while well fed. The logic is in Core (<see cref="HungerState"/>); see docs/hunger.md.
/// </summary>
[GlobalClass]
public partial class HungerData : Resource
{
    public const string DefaultPath = "res://resources/survival/hunger.tres";

    [ExportGroup("Meter")]
    /// <summary>The meter's size. Food's <c>HungerRestore</c> is measured on this scale.</summary>
    [Export(PropertyHint.Range, "10,1000,1,or_greater")] public float MaxHunger { get; set; } = HungerSettings.DefaultMax;
    /// <summary>Real minutes for a full meter to run empty while playing (not during conversations or while dead).</summary>
    [Export(PropertyHint.Range, "0.5,120,0.5,or_greater")] public float MinutesFullToEmpty { get; set; } = HungerSettings.DefaultMinutesFullToEmpty;

    [ExportGroup("Thresholds (fraction of the meter)")]
    /// <summary>Below this you are Peckish (a small message).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float PeckishBelow { get; set; } = 0.6f;
    /// <summary>Below this you are Hungry (a clear warning). At most PeckishBelow.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float HungryBelow { get; set; } = 0.3f;
    /// <summary>At or above this you are Well fed (and get <see cref="WellFedBonus"/>). Above 1 turns the tier off.</summary>
    [Export(PropertyHint.Range, "0,1.01,0.01")] public float WellFedAtOrAbove { get; set; } = 0.85f;

    [ExportGroup("Starvation (meter empty)")]
    /// <summary>Health lost per tick. Ignores armour and invulnerability frames. Can kill.</summary>
    [Export(PropertyHint.Range, "0,100,0.5,or_greater")] public float StarvationDamage { get; set; } = 2f;
    /// <summary>Seconds between ticks; the first one comes this long after the meter empties.</summary>
    [Export(PropertyHint.Range, "0.5,60,0.5,or_greater")] public float StarvationInterval { get; set; } = 3f;

    [ExportGroup("Well-fed bonus")]
    /// <summary>Stat changes while Well fed (like an item's modifiers). Empty by default: no bonus.</summary>
    [Export] public Godot.Collections.Array<StatModifierData> WellFedBonus { get; set; } = new();

    private static HungerData? _shared;
    private static bool _sharedLoaded;

    /// <summary>The shipped settings (loaded once from <see cref="DefaultPath"/>), or null if the file is missing.</summary>
    public static HungerData? Shared
    {
        get
        {
            if (_sharedLoaded) return _shared;
            _sharedLoaded = true;
            _shared = ResourceLoader.Exists(DefaultPath) ? GD.Load<HungerData>(DefaultPath) : null;
            return _shared;
        }
    }

    /// <summary>
    /// The Core settings. Values that don't make sense together (a Hungry threshold above Peckish, ...) are reported and
    /// replaced by the defaults, so a bad edit can't crash the game.
    /// </summary>
    public HungerSettings ToSettings()
    {
        try
        {
            return new HungerSettings(MaxHunger, MinutesFullToEmpty, PeckishBelow, HungryBelow, WellFedAtOrAbove,
                StarvationDamage, StarvationInterval);
        }
        catch (ArgumentException e)
        {
            GD.PushError($"HungerData {ResourcePath}: {e.Message} Using the default settings instead.");
            return new HungerSettings();
        }
    }

    /// <summary>The well-fed stat changes in Core form (null entries skipped).</summary>
    public List<StatModifier> BonusModifiers() => WellFedBonus.Where(m => m != null).Select(m => m.ToCore()).ToList();
}
