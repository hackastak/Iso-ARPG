using System;

namespace Game.Core.Camp;

/// <summary>Words for the camp (engine-free so they can be tested).</summary>
public static class CampText
{
    /// <summary>"Campfire set up. Press H near it to rest and save." (the old camp, if any, was moved).</summary>
    public static string Placed(string campName, string restKey, bool moved)
        => $"{campName} {(moved ? "moved here" : "set up")}. Press {restKey} near it to rest and save.";

    /// <summary>The line after pressing the rest key near a camp.</summary>
    public static string Rested(RestResult r, string campName) => r.Kind switch
    {
        RestKind.Rested => $"Rested at the {campName.ToLowerInvariant()}: +{Math.Round(r.Heal)} health" +
                           (r.HungerCost > 0f ? $", -{Math.Round(r.HungerCost)} hunger" : "") + ". Game saved",
        RestKind.SavedOnly when r.CooldownLeft > 0f => $"Not rested yet ({Math.Ceiling(r.CooldownLeft)} s). Game saved",
        RestKind.SavedOnly => "Already well rested. Game saved",
        _ => "",
    };

    /// <summary>Shown once when you walk up to a camp.</summary>
    public static string NearHint(string campName, string restKey) => $"{campName}: {restKey} to rest and save, C to cook";

    public static string Blocked(PlaceBlock block) => block switch
    {
        PlaceBlock.Dead => "Can't set up camp while dead",
        PlaceBlock.Travelling => "Can't set up camp while travelling",
        PlaceBlock.Conversation => "Can't set up camp during a conversation",
        _ => "",
    };
}
