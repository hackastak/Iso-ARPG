using Game.Core.Combat;
using Godot;

namespace Game.Nodes.Combat;

/// <summary>
/// Hit points as a node. Wraps <see cref="HealthState"/> and turns results into signals. A <see cref="Hurtbox"/>
/// sends damage here; HUDs and owners listen to the signals.
/// </summary>
public partial class Health : Node
{
    [Signal] public delegate void DamagedEventHandler(float amount, float current, float max);
    [Signal] public delegate void HealthChangedEventHandler(float current, float max);
    [Signal] public delegate void DiedEventHandler();

    [Export(PropertyHint.Range, "1,10000,1,or_greater")] public float MaxHealth { get; set; } = 100f;

    /// <summary>Seconds of invulnerability after a non-lethal hit (0 = none).</summary>
    [Export(PropertyHint.Range, "0,3,0.01")] public float InvulnerabilityTime { get; set; } = 0f;

    private HealthState? _state;
    public HealthState State => _state ??= new HealthState(Mathf.Max(1f, MaxHealth));

    public float Current => State.Current;
    public float Max => State.Max;
    public bool IsDead => State.IsDead;

    public override void _Ready() => EmitSignal(SignalName.HealthChanged, Current, Max);

    public override void _PhysicsProcess(double delta) => State.Tick((float)delta);

    /// <summary>Sets a new maximum and refills (used when an EnemyData is applied).</summary>
    public void Configure(float maxHealth)
    {
        MaxHealth = Mathf.Max(1f, maxHealth);
        State.Reset(MaxHealth);
        EmitSignal(SignalName.HealthChanged, Current, Max);
    }

    /// <summary>Changes the maximum without a refill (equipment): see <see cref="HealthState.SetMax"/>.</summary>
    public void SetMax(float maxHealth)
    {
        MaxHealth = Mathf.Max(1f, maxHealth);
        if (Mathf.IsEqualApprox(MaxHealth, Max)) return;
        State.SetMax(MaxHealth);
        EmitSignal(SignalName.HealthChanged, Current, Max);
    }

    /// <summary>Sets current health (loading a save), clamped to 1..Max.</summary>
    public void SetCurrent(float value)
    {
        State.SetCurrent(value);
        EmitSignal(SignalName.HealthChanged, Current, Max);
    }

    public DamageResult TakeDamage(float amount)
    {
        DamageResult r = State.ApplyDamage(amount, InvulnerabilityTime);
        if (!r.Applied) return r;
        EmitSignal(SignalName.Damaged, r.Amount, Current, Max);
        EmitSignal(SignalName.HealthChanged, Current, Max);
        if (r.Died) EmitSignal(SignalName.Died);
        return r;
    }

    /// <summary>Damage that ignores invulnerability frames (see <see cref="HealthState.ApplyUnblockableDamage"/>); used by starvation. Same signals as <see cref="TakeDamage"/>.</summary>
    public DamageResult TakeUnblockableDamage(float amount)
    {
        DamageResult r = State.ApplyUnblockableDamage(amount);
        if (!r.Applied) return r;
        EmitSignal(SignalName.Damaged, r.Amount, Current, Max);
        EmitSignal(SignalName.HealthChanged, Current, Max);
        if (r.Died) EmitSignal(SignalName.Died);
        return r;
    }

    public float Heal(float amount)
    {
        float healed = State.Heal(amount);
        if (healed > 0f) EmitSignal(SignalName.HealthChanged, Current, Max);
        return healed;
    }
}
