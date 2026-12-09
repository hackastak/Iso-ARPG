using System;
using Game.Core.Camp;
using Godot;

namespace Game.Data;

/// <summary>
/// The camp's tunable numbers and look (resources/survival/camp.tres, set on the Player's "Camp" node). Every value is a FIRST
/// GUESS to be tuned by feel. A camp is a crafting station of <see cref="StationId"/> that the player sets up from a kit item
/// (<c>ItemData.PlacesStation</c>), rests at to heal and save, and cooks at. The logic is in Core (<c>CampRules</c>);
/// see docs/camp.md. Setting-agnostic: swap the name and the prop for a tent, a forge, a bedroll.
/// </summary>
[GlobalClass]
public partial class CampData : Resource
{
    public const string DefaultPath = "res://resources/survival/camp.tres";

    [ExportGroup("Station")]
    /// <summary>The crafting station id of a camp. Recipes with this StationId are made at a camp, and a kit whose
    /// <c>PlacesStation</c> equals it sets one up.</summary>
    [Export] public string StationId { get; set; } = CampSettings.DefaultStationId;
    /// <summary>Shown in messages and on the crafting window ("Near: Campfire" comes from the station id).</summary>
    [Export] public string DisplayName { get; set; } = "Campfire";
    /// <summary>Ground px within which crafting and resting at a camp work.</summary>
    [Export(PropertyHint.Range, "16,400,1,or_greater")] public float StationRadius { get; set; } = CampSettings.DefaultStationRadius;
    /// <summary>What a placed camp looks like (an animated Gridwright prop). It has no collision, so it never traps the player.</summary>
    [Export] public PropData? Prop { get; set; }
    /// <summary>How many camps can exist at once; setting up one more removes the oldest (1 = the camp moves).</summary>
    [Export(PropertyHint.Range, "1,10,1,or_greater")] public int MaxCamps { get; set; } = 1;

    [ExportGroup("Resting")]
    /// <summary>Fraction of maximum health one rest restores (1 = all).</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float RestHealFraction { get; set; } = 1f;
    /// <summary>Hunger spent by a rest that heals (never more than you have, so resting can't starve you).</summary>
    [Export(PropertyHint.Range, "0,100,1,or_greater")] public float RestHungerCost { get; set; } = 15f;
    /// <summary>Seconds before the next rest heals again. Resting always saves, even during the wait.</summary>
    [Export(PropertyHint.Range, "0,600,1,or_greater")] public float RestCooldownSeconds { get; set; } = 30f;

    private static CampData? _shared;
    private static bool _sharedLoaded;

    /// <summary>The shipped settings (loaded once from <see cref="DefaultPath"/>), or null if the file is missing.</summary>
    public static CampData? Shared
    {
        get
        {
            if (_sharedLoaded) return _shared;
            _sharedLoaded = true;
            _shared = ResourceLoader.Exists(DefaultPath) ? GD.Load<CampData>(DefaultPath) : null;
            return _shared;
        }
    }

    /// <summary>The Core settings. Values that don't make sense (a negative cost, no station id, ...) are reported and replaced by
    /// the defaults, so a bad edit can't crash the game.</summary>
    public CampSettings ToSettings()
    {
        try
        {
            return new CampSettings(StationId, StationRadius, RestHealFraction, RestHungerCost, RestCooldownSeconds, MaxCamps);
        }
        catch (ArgumentException e)
        {
            GD.PushError($"CampData {ResourcePath}: {e.Message} Using the default settings instead.");
            return new CampSettings();
        }
    }
}
