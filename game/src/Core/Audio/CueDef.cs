using System;
using System.Collections.Generic;

namespace Game.Core.Audio;

/// <summary>
/// A sound cue, engine-free (the streams themselves stay in the Godot resource; the cue only knows how many there are).
/// Each play picks one stream at random (never the same twice in a row), a volume within ±<see cref="VolumeVarianceDb"/>
/// of <see cref="VolumeDb"/> and a pitch in <see cref="PitchMin"/>..<see cref="PitchMax"/>. <see cref="Cooldown"/> seconds
/// must pass between plays and at most <see cref="MaxVoices"/> (0 = unlimited) may sound at once.
/// </summary>
public sealed record CueDef(
    string Id,
    int StreamCount,
    float VolumeDb = 0f,
    float VolumeVarianceDb = 0f,
    float PitchMin = 1f,
    float PitchMax = 1f,
    float Cooldown = 0f,
    int MaxVoices = 4,
    CueBus Bus = CueBus.Sfx,
    bool Positional = true,
    float MaxDistance = 900f);

/// <summary>One accepted play request: which stream, how loud (dB) and how fast.</summary>
public readonly record struct CuePlay(int StreamIndex, float VolumeDb, float PitchScale);

/// <summary>
/// Decides whether a cue may play now and how: cooldown, voice limit, stream pick and variance. Pure logic with an
/// injected clock and random source, so it is tested without the engine. The adapter calls <see cref="Request"/>,
/// plays the result and calls <see cref="Release"/> when that voice has finished.
/// </summary>
public sealed class CueScheduler
{
    private sealed class State
    {
        public double LastPlayed = double.NegativeInfinity;
        public int Active;
        public int LastIndex = -1;
    }

    private readonly Dictionary<string, State> _states = new();

    public int ActiveVoices(string cueId) => _states.TryGetValue(cueId, out State? s) ? s.Active : 0;

    /// <summary>Null if the cue is cooling down, out of voices or has no streams; otherwise the play to start (a voice is counted).</summary>
    public CuePlay? Request(CueDef cue, double now, Random rng)
    {
        ArgumentNullException.ThrowIfNull(cue);
        ArgumentNullException.ThrowIfNull(rng);
        if (cue.StreamCount <= 0) return null;
        State s = StateOf(cue.Id);
        if (cue.Cooldown > 0f && now - s.LastPlayed < cue.Cooldown) return null;
        if (cue.MaxVoices > 0 && s.Active >= cue.MaxVoices) return null;

        int index = PickStream(cue.StreamCount, s.LastIndex, rng);
        float variance = cue.VolumeVarianceDb > 0f ? (float)(rng.NextDouble() * 2.0 - 1.0) * cue.VolumeVarianceDb : 0f;
        float lo = MathF.Min(cue.PitchMin, cue.PitchMax), hi = MathF.Max(cue.PitchMin, cue.PitchMax);
        float pitch = lo + (float)rng.NextDouble() * (hi - lo);

        s.LastIndex = index;
        s.LastPlayed = now;
        s.Active++;
        return new CuePlay(index, cue.VolumeDb + variance, MathF.Max(0.01f, pitch));
    }

    /// <summary>A voice of the cue finished (or was dropped).</summary>
    public void Release(string cueId)
    {
        if (_states.TryGetValue(cueId, out State? s) && s.Active > 0) s.Active--;
    }

    public void Reset() => _states.Clear();

    /// <summary>Random index in 0..count-1 that differs from <paramref name="last"/> when there is more than one.</summary>
    public static int PickStream(int count, int last, Random rng)
    {
        if (count <= 1) return 0;
        if (last < 0 || last >= count) return rng.Next(count);
        int i = rng.Next(count - 1);
        return i >= last ? i + 1 : i;
    }

    private State StateOf(string id)
    {
        if (!_states.TryGetValue(id, out State? s)) _states[id] = s = new State();
        return s;
    }
}

/// <summary>Checks cue definitions (used by the audio director at start-up, the tests and mirrored by check_scenes.py).</summary>
public static class CueValidation
{
    public static List<string> Validate(IEnumerable<CueDef> cues)
    {
        var errors = new List<string>();
        var seen = new HashSet<string>();
        foreach (CueDef c in cues)
        {
            string who = string.IsNullOrEmpty(c.Id) ? "(a cue with no id)" : $"cue '{c.Id}'";
            if (string.IsNullOrWhiteSpace(c.Id)) errors.Add("a cue has no id");
            else if (!seen.Add(c.Id)) errors.Add($"{who}: the id is used twice");
            if (c.StreamCount < 1) errors.Add($"{who}: no audio streams");
            if (c.PitchMin <= 0f || c.PitchMax <= 0f) errors.Add($"{who}: pitch must be above 0");
            if (c.PitchMin > c.PitchMax) errors.Add($"{who}: PitchMin is above PitchMax");
            if (c.VolumeVarianceDb < 0f) errors.Add($"{who}: volume variance is negative");
            if (c.Cooldown < 0f) errors.Add($"{who}: cooldown is negative");
            if (c.MaxVoices < 0) errors.Add($"{who}: max voices is negative");
            if (c.MaxDistance <= 0f) errors.Add($"{who}: max distance must be above 0");
        }
        return errors;
    }

    /// <summary>Ids from <paramref name="required"/> that <paramref name="defined"/> lacks.</summary>
    public static List<string> Missing(IEnumerable<string> defined, IEnumerable<string> required)
    {
        var have = new HashSet<string>(defined);
        var missing = new List<string>();
        foreach (string id in required)
            if (!have.Contains(id)) missing.Add(id);
        return missing;
    }
}
