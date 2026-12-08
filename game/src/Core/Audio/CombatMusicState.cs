using Game.Core.Combat;

namespace Game.Core.Audio;

public enum CombatChange { None, Entered, Exited }

/// <summary>
/// When the combat music should be on. Combat starts once at least one enemy has been aggroed (chasing, attacking or
/// flinching, see <see cref="IsAggroed"/>) continuously for <see cref="EnterDelay"/> seconds, and ends after
/// <see cref="HoldSeconds"/> seconds with no aggroed enemy (a fight that drifts quiet for a moment doesn't flip the music
/// back and forth). Engine-free: the audio director feeds it the aggroed count a few times a second, in real time.
/// </summary>
public sealed class CombatMusicState
{
    /// <summary>Seconds of continuous aggro before combat starts (a blip of an enemy noticing and losing you doesn't count).</summary>
    public float EnterDelay { get; set; } = 0.3f;

    /// <summary>Seconds with no aggroed enemy before combat ends.</summary>
    public float HoldSeconds { get; set; } = 5f;

    public bool InCombat { get; private set; }

    private float _aggro;
    private float _quiet;

    /// <summary>The enemy states that count as aggroed: it has noticed the player and is after them.</summary>
    public static bool IsAggroed(EnemyState state) => state is EnemyState.Chase or EnemyState.Attack or EnemyState.Hurt;

    public CombatChange Tick(float dt, int aggroedCount)
    {
        if (dt < 0f) dt = 0f;
        if (aggroedCount > 0)
        {
            _quiet = 0f;
            if (InCombat) return CombatChange.None;
            _aggro += dt;
            if (_aggro < EnterDelay) return CombatChange.None;
            InCombat = true;
            return CombatChange.Entered;
        }
        _aggro = 0f;
        if (!InCombat) return CombatChange.None;
        _quiet += dt;
        if (_quiet < HoldSeconds) return CombatChange.None;
        InCombat = false;
        _quiet = 0f;
        return CombatChange.Exited;
    }

    /// <summary>
    /// The area changed. If nothing is aggroed any more (a door, a boat trip, a load or restart freed the enemies) combat
    /// ends at once instead of after the hold time; if enemies are still after the player (walking across a seamless join)
    /// nothing changes.
    /// </summary>
    public CombatChange AreaChanged(int aggroedCount)
    {
        _aggro = 0f;
        if (aggroedCount > 0 || !InCombat) return CombatChange.None;
        InCombat = false;
        _quiet = 0f;
        return CombatChange.Exited;
    }

    public void Reset()
    {
        InCombat = false;
        _aggro = 0f;
        _quiet = 0f;
    }
}
