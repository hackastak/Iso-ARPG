using System;

namespace Game.Core.Audio;

/// <summary>What <see cref="MusicCrossfader.Request"/> did.</summary>
public enum CrossfadeResult
{
    /// <summary>That track is already the current one; nothing changed.</summary>
    Unchanged,
    /// <summary>A new track started fading in (the adapter starts its stream), or, for a null id, everything fades out.</summary>
    Started,
    /// <summary>The track that was fading out is coming back (the adapter keeps its stream playing; no restart).</summary>
    Resumed,
}

/// <summary>
/// Crossfade state for background music: one track fading in (<see cref="Current"/>) while the previous one fades out
/// (<see cref="Previous"/>), with an equal-power curve (sine in, cosine out) so the loudness stays even. Requesting
/// the track that is already playing does nothing (the music carries on across areas that share a track). A request in
/// the middle of a fade keeps the volume it had reached, so there is no pop. Track ids are opaque strings; a null id
/// fades everything out.
/// </summary>
public sealed class MusicCrossfader
{
    private float _curFrom;
    private float _prevFrom;
    private float _t = 1f;
    private float _duration = 0.0001f;

    public string? Current { get; private set; }
    public string? Previous { get; private set; }

    /// <summary>0..1 gain of <see cref="Current"/> (0 when it is null).</summary>
    public float CurrentGain => Current == null ? 0f : _curFrom + (1f - _curFrom) * MathF.Sin(_t * MathF.PI * 0.5f);

    /// <summary>0..1 gain of <see cref="Previous"/> (0 when it is null).</summary>
    public float PreviousGain => Previous == null ? 0f : _prevFrom * MathF.Cos(_t * MathF.PI * 0.5f);

    public bool IsFading => _t < 1f;

    public CrossfadeResult Request(string? trackId, float fadeSeconds)
    {
        if (trackId == Current) return CrossfadeResult.Unchanged;
        float curGain = CurrentGain;
        float resume = trackId != null && trackId == Previous ? PreviousGain : 0f;
        CrossfadeResult result = trackId != null && trackId == Previous ? CrossfadeResult.Resumed : CrossfadeResult.Started;

        Previous = Current;
        _prevFrom = curGain;
        Current = trackId;
        _curFrom = Current == null ? 0f : resume;
        _duration = MathF.Max(0.0001f, fadeSeconds);
        _t = fadeSeconds <= 0f ? 1f : 0f;
        if (_t >= 1f) Finish();
        return result;
    }

    public void Tick(float dt)
    {
        if (_t >= 1f || dt <= 0f) return;
        _t = MathF.Min(1f, _t + dt / _duration);
        if (_t >= 1f) Finish();
    }

    private void Finish()
    {
        _t = 1f;
        _curFrom = 0f; // gain formula at t=1 is 1 for any start
        Previous = null;
    }
}
