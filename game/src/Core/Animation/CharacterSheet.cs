using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;

namespace Game.Core.Animation;

/// <summary>One animation of a character sheet: one PNG with a row per direction and <see cref="Frames"/> columns.</summary>
public sealed record SheetAnimation(string Name, string Image, int Frames, float Fps, bool Loop, IReadOnlyList<int> HitFrames)
{
    /// <summary>Seconds to play once at the sheet's fps.</summary>
    public float Duration => Fps > 0f ? Frames / Fps : 0f;

    /// <summary>First hit frame, 1-based as in the JSON, or 0 if the animation has none.</summary>
    public int FirstHitFrame => HitFrames.Count > 0 ? HitFrames[0] : 0;
}

/// <summary>
/// A Gridwright Isometric Characters sheet description (Sheets/&lt;k&gt;x/&lt;name&gt;/&lt;name&gt;.json), engine-free.
/// Frames are <see cref="CellWidth"/> x <see cref="CellHeight"/>; <see cref="Anchor"/> is the feet point inside a
/// frame; every image has one row per direction, in <see cref="Rows"/> order (s, sw, w, nw, n, ne, e, se).
/// </summary>
public sealed class CharacterSheet
{
    /// <summary>Gridwright's row order. "s" faces the viewer (down the screen), then clockwise on screen.</summary>
    public static readonly string[] DefaultRows = { "s", "sw", "w", "nw", "n", "ne", "e", "se" };

    /// <summary>Direction names for our facing index (<see cref="IsoMath.DirectionIndex"/>: 0 E, then clockwise).</summary>
    public static readonly string[] FacingNames = { "e", "se", "s", "sw", "w", "nw", "n", "ne" };

    public string Character { get; private init; } = "";
    public int Scale { get; private init; } = 1;
    public int CellWidth { get; private init; }
    public int CellHeight { get; private init; }
    public Vector2 Anchor { get; private init; }
    public IReadOnlyList<string> Rows { get; private init; } = DefaultRows;
    public IReadOnlyDictionary<string, SheetAnimation> Animations { get; private init; } = new Dictionary<string, SheetAnimation>();

    /// <summary>
    /// Ground speed of the walk / run cycle in "perceived" px/s (horizontal screen speed, i.e. vertical movement
    /// un-squashed, the same convention as the player's Speed), so the feet don't slide at this speed. 0 if unknown.
    /// </summary>
    public float WalkSpeed { get; private init; }
    public float RunSpeed { get; private init; }

    public bool Has(string animation) => Animations.ContainsKey(animation);

    public SheetAnimation? Get(string animation) => Animations.TryGetValue(animation, out var a) ? a : null;

    /// <summary>Sheet row for our facing index (0 E, 1 SE, 2 S ... 7 NE). Unknown names fall back to row 0.</summary>
    public int RowForFacing(int facingIndex)
    {
        string name = FacingNames[((facingIndex % 8) + 8) % 8];
        for (int i = 0; i < Rows.Count; i++)
            if (Rows[i] == name) return i;
        return 0;
    }

    /// <summary>Parses a character JSON. Throws <see cref="FormatException"/> if required fields are missing.</summary>
    public static CharacterSheet Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            JsonElement cell = root.GetProperty("cell");
            JsonElement anchor = root.GetProperty("anchor");
            var rows = new List<string>();
            if (root.TryGetProperty("rows", out JsonElement r))
                foreach (JsonElement e in r.EnumerateArray()) rows.Add(e.GetString() ?? "");
            if (rows.Count == 0) rows.AddRange(DefaultRows);

            var anims = new Dictionary<string, SheetAnimation>();
            foreach (JsonProperty p in root.GetProperty("animations").EnumerateObject())
            {
                JsonElement a = p.Value;
                var hits = new List<int>();
                if (a.TryGetProperty("hit_frames", out JsonElement h))
                    foreach (JsonElement e in h.EnumerateArray()) hits.Add(e.GetInt32());
                anims[p.Name] = new SheetAnimation(
                    p.Name,
                    a.GetProperty("image").GetString() ?? "",
                    a.GetProperty("frames").GetInt32(),
                    a.TryGetProperty("fps", out JsonElement fps) ? fps.GetSingle() : 10f,
                    a.TryGetProperty("loop", out JsonElement loop) && loop.GetBoolean(),
                    hits);
            }

            return new CharacterSheet
            {
                Character = root.TryGetProperty("character", out JsonElement c) ? c.GetString() ?? "" : "",
                Scale = root.TryGetProperty("scale", out JsonElement s) ? s.GetInt32() : 1,
                CellWidth = cell[0].GetInt32(),
                CellHeight = cell[1].GetInt32(),
                Anchor = new Vector2(anchor[0].GetSingle(), anchor[1].GetSingle()),
                Rows = rows,
                Animations = anims,
                WalkSpeed = CycleSpeed(root, "walk", anims),
                RunSpeed = CycleSpeed(root, "run", anims),
            };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new FormatException($"Not a Gridwright character sheet JSON: {ex.Message}", ex);
        }
    }

    /// <summary>Perceived px/s of a locomotion cycle: the largest per-direction step (vertical un-squashed) x fps.</summary>
    private static float CycleSpeed(JsonElement root, string anim, Dictionary<string, SheetAnimation> anims)
    {
        if (!anims.TryGetValue(anim, out SheetAnimation? a)) return 0f;
        if (!root.TryGetProperty("ground_speed_px_per_frame", out JsonElement gs) || !gs.TryGetProperty(anim, out JsonElement dirs))
            return 0f;
        float best = 0f;
        foreach (JsonProperty d in dirs.EnumerateObject())
        {
            var step = new Vector2(d.Value[0].GetSingle(), d.Value[1].GetSingle());
            best = MathF.Max(best, IsoMath.GroundToPerceived(step).Length());
        }
        return best * a.Fps;
    }
}
