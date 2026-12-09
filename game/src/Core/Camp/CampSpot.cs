namespace Game.Core.Camp;

/// <summary>A placed camp: the area it is in and its position in that area's own pixel coordinates (what saves store).</summary>
public readonly record struct CampSpot(string AreaId, float X, float Y);
