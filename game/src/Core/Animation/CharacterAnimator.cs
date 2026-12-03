using System;
using Game.Core.Combat;

namespace Game.Core.Animation;

/// <summary>What a character is doing this frame, as far as its sprite is concerned.</summary>
/// <param name="Dead">Plays "death" once and holds the last frame.</param>
/// <param name="Hurt">Plays "hurt" once (from the start when it begins) and holds its last frame while still true.</param>
/// <param name="AttackPhase">Attack timeline phase; anything but None shows "attack" (see <see cref="AttackFrames"/>).</param>
/// <param name="AttackProgress">0..1 progress through the current attack phase.</param>
/// <param name="Speed">Movement speed in perceived px/s (screen speed with vertical movement un-squashed).</param>
public readonly record struct CharacterPose(bool Dead, bool Hurt, AttackPhase AttackPhase, float AttackProgress, float Speed);

/// <summary>An animation name and a 0-based frame in it.</summary>
public readonly record struct AnimFrame(string Animation, int Frame);

/// <summary>
/// Maps an attack's startup / active / recovery onto the attack animation so the sheet's hit frame is on screen
/// while the hitbox is live: frames before the hit frame are spread over startup, the hit frame shows for the whole
/// active window, the frames after it are spread over recovery. Timing stays with the AttackTimeline (gameplay).
/// </summary>
public static class AttackFrames
{
    /// <param name="hitFrame">1-based hit frame from the sheet JSON (attack.hit_frames[0]); 0 or out of range = middle.</param>
    public static int FrameAt(AttackPhase phase, float progress, int frameCount, int hitFrame)
    {
        if (frameCount <= 1) return 0;
        int hit = hitFrame >= 1 && hitFrame <= frameCount ? hitFrame - 1 : frameCount / 2;
        float t = Math.Clamp(progress, 0f, 1f);
        switch (phase)
        {
            case AttackPhase.Startup:
                return hit == 0 ? 0 : Math.Min(hit - 1, (int)(t * hit));
            case AttackPhase.Active:
                return hit;
            case AttackPhase.Recovery:
            {
                int after = frameCount - 1 - hit;
                return after <= 0 ? hit : hit + 1 + Math.Min(after - 1, (int)(t * after));
            }
            default:
                return 0;
        }
    }
}

/// <summary>
/// Picks the animation and frame for a Gridwright character from its <see cref="CharacterPose"/>, engine-free.
/// Priority: death, attack, hurt, then idle / walk / run by speed. Walk and run play faster or slower with the
/// speed (clamped to <see cref="MinPlaybackScale"/>..<see cref="MaxPlaybackScale"/>) to limit foot sliding.
/// </summary>
public sealed class CharacterAnimator
{
    public const string Idle = "idle", Walk = "walk", Run = "run", Attack = "attack", Hurt = "hurt", Death = "death";

    private readonly CharacterSheet _sheet;
    private string _current = "";
    private float _time;

    public CharacterAnimator(CharacterSheet sheet) => _sheet = sheet ?? throw new ArgumentNullException(nameof(sheet));

    /// <summary>Below this speed (perceived px/s) the character idles.</summary>
    public float MoveThreshold { get; set; } = 8f;

    /// <summary>At or above this speed the run cycle is used instead of walk. Default: halfway between the two.</summary>
    public float RunThreshold { get; set; } = -1f;

    public float MinPlaybackScale { get; set; } = 0.5f;
    public float MaxPlaybackScale { get; set; } = 2f;

    public string Current => _current;

    /// <summary>Forces the next update to start its animation from frame 0 (e.g. a second hit while already hurt).</summary>
    public void Restart()
    {
        _current = "";
        _time = 0f;
    }

    public AnimFrame Update(float dt, CharacterPose pose)
    {
        if (pose.Dead && _sheet.Has(Death)) return Once(Death, dt);

        if (pose.AttackPhase != AttackPhase.None && _sheet.Get(Attack) is { } attack)
        {
            Switch(Attack);
            return new AnimFrame(Attack, AttackFrames.FrameAt(pose.AttackPhase, pose.AttackProgress, attack.Frames, attack.FirstHitFrame));
        }

        if (pose.Hurt && _sheet.Has(Hurt)) return Once(Hurt, dt);

        if (pose.Speed >= MoveThreshold)
        {
            float runAt = RunThreshold >= 0f ? RunThreshold : 0.5f * (_sheet.WalkSpeed + _sheet.RunSpeed);
            string cycle = pose.Speed >= runAt && _sheet.Has(Run) ? Run : Walk;
            if (_sheet.Has(cycle))
            {
                float natural = cycle == Run ? _sheet.RunSpeed : _sheet.WalkSpeed;
                float scale = natural > 0f ? Math.Clamp(pose.Speed / natural, MinPlaybackScale, MaxPlaybackScale) : 1f;
                return Loop(cycle, dt * scale);
            }
        }
        return Loop(_sheet.Has(Idle) ? Idle : Walk, dt);
    }

    private void Switch(string name)
    {
        if (_current == name) return;
        _current = name;
        _time = 0f;
    }

    private AnimFrame Loop(string name, float dt)
    {
        Switch(name);
        if (_sheet.Get(name) is not { } a) return new AnimFrame(name, 0);
        _time += dt;
        int f = a.Fps > 0f ? (int)(_time * a.Fps) : 0;
        if (a.Frames > 0 && a.Duration > 0f && _time >= a.Duration) _time %= a.Duration;
        return new AnimFrame(name, a.Frames > 0 ? f % a.Frames : 0);
    }

    private AnimFrame Once(string name, float dt)
    {
        Switch(name);
        SheetAnimation a = _sheet.Get(name)!;
        _time += dt;
        int f = a.Fps > 0f ? (int)(_time * a.Fps) : 0;
        return new AnimFrame(name, Math.Clamp(f, 0, Math.Max(0, a.Frames - 1)));
    }
}
