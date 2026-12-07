using Game.Core.World;
using Godot;

namespace Game.Data;

/// <summary>
/// A two-way commute between two areas that aren't joined on the map (travel layer 2): a boat between two docks today,
/// a cart between two stops later (same data, another <see cref="Vehicle"/>). Each end is an area plus a map digit
/// (1-9) that is not one of the area's exits: E on that marker travels to the other end, and the player arrives on
/// the other end's marker. Setting-agnostic; listed in <see cref="WorldData.Routes"/>. Sample:
/// resources/world/routes/village_harbor.tres. See docs/phase5-open-world.md (travel layer 2).
/// </summary>
[GlobalClass]
public partial class TravelRouteData : Resource
{
    /// <summary>Stable id (unique among routes).</summary>
    [Export] public string Id { get; set; } = "";

    /// <summary><see cref="AreaData.Id"/> of one end.</summary>
    [ExportGroup("Ends")]
    [Export] public string FromArea { get; set; } = "";
    /// <summary>Map digit 1-9 of the stop in <see cref="FromArea"/> (where E is pressed and where the player arrives).</summary>
    [Export] public string FromMarker { get; set; } = "";
    /// <summary><see cref="AreaData.Id"/> of the other end.</summary>
    [Export] public string ToArea { get; set; } = "";
    /// <summary>Map digit 1-9 of the stop in <see cref="ToArea"/>.</summary>
    [Export] public string ToMarker { get; set; } = "";

    /// <summary>What carries the player; only changes the prompt and card words ("Sail to", "Sailing to...").</summary>
    [ExportGroup("Trip")]
    [Export] public TravelVehicle Vehicle { get; set; } = TravelVehicle.Boat;
    /// <summary>Seconds the travel card is up (fade out, card, fade in), 1-10. It hides the load.</summary>
    [Export(PropertyHint.Range, "1,10,0.1")] public float TravelTime { get; set; } = TravelRoutes.DefaultTime;
    /// <summary>Fare, reserved: not charged yet (0 = free).</summary>
    [Export(PropertyHint.Range, "0,100000,1")] public int Cost { get; set; }

    /// <summary>Cue id played when the trip starts (empty = silent). See docs/audio.md.</summary>
    [ExportGroup("Audio")]
    [Export] public string DepartCue { get; set; } = "travel_depart";
    /// <summary>Cue id played as the trip ends, before the fade back in (empty = silent).</summary>
    [Export] public string ArriveCue { get; set; } = "travel_arrive";

    public TravelRouteDef ToCore() => new(Id,
        new TravelStop(FromArea, FromMarker.Length > 0 ? FromMarker[0] : '\0'),
        new TravelStop(ToArea, ToMarker.Length > 0 ? ToMarker[0] : '\0'),
        Vehicle, TravelTime, Cost);
}
