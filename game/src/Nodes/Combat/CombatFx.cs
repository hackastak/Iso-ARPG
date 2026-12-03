using Game.Core.Combat;
using Godot;

namespace Game.Nodes.Combat;

/// <summary>
/// Combat feel for the level: floating damage numbers, hit-stop and camera shake. One per level (TestLevel has a
/// "CombatFx" node); hurtboxes reach it through <see cref="Instance"/>. Hit-stop drops Engine.TimeScale and is
/// always restored, even when hits overlap, the scene reloads or this node leaves the tree.
/// </summary>
public partial class CombatFx : Node2D
{
    public static CombatFx? Instance { get; private set; }

    [Export] public CameraRig? Camera { get; set; }

    [ExportGroup("Hit-stop")]
    [Export] public bool HitStopEnabled { get; set; } = true;
    /// <summary>Engine.TimeScale during a freeze (0.05 = nearly frozen; 0 is allowed).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float HitStopTimeScale { get; set; } = 0.05f;
    /// <summary>Longest single freeze, however many hits overlap.</summary>
    [Export(PropertyHint.Range, "0,0.5,0.005")] public float MaxHitStop { get; set; } = 0.12f;

    [ExportGroup("Shake")]
    [Export] public bool ShakeEnabled { get; set; } = true;
    /// <summary>Multiplier on trauma when the PLAYER is the one hit.</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float PlayerHitShakeMultiplier { get; set; } = 1.5f;

    [ExportGroup("Damage numbers")]
    [Export] public bool DamageNumbersEnabled { get; set; } = true;
    [Export] public Color EnemyDamageColor { get; set; } = new(1f, 0.92f, 0.55f);
    [Export] public Color PlayerDamageColor { get; set; } = new(1f, 0.35f, 0.3f);
    [Export(PropertyHint.Range, "0,200,1")] public float NumberRise { get; set; } = 30f;
    [Export(PropertyHint.Range, "0.1,3,0.05")] public float NumberLifetime { get; set; } = 0.7f;
    [Export(PropertyHint.Range, "6,64,1")] public int NumberFontSize { get; set; } = 14;
    /// <summary>Height above the target's feet where numbers appear.</summary>
    [Export(PropertyHint.Range, "0,200,1")] public float NumberHeight { get; set; } = 76f;

    private HitStopTracker _hitStop = new();
    private ulong _lastTicks;
    private readonly RandomNumberGenerator _rng = new();

    public override void _EnterTree()
    {
        Instance = this;
        ZIndex = 900;
    }

    public override void _ExitTree()
    {
        if (_hitStop.Active) Engine.TimeScale = 1.0;
        _hitStop.Clear();
        if (Instance == this) Instance = null;
    }

    public override void _Ready()
    {
        _hitStop = new HitStopTracker(MaxHitStop);
        _lastTicks = Time.GetTicksUsec();
        _rng.Randomize();
        // A previous scene may have been torn down mid-freeze before this one loaded.
        Engine.TimeScale = 1.0;
    }

    public override void _Process(double delta)
    {
        // Real (unscaled) time, because the game clock is what we are freezing.
        ulong now = Time.GetTicksUsec();
        float realDt = (now - _lastTicks) / 1_000_000f;
        _lastTicks = now;
        if (_hitStop.Tick(realDt)) Engine.TimeScale = 1.0;
    }

    /// <summary>Called by a <see cref="Hurtbox"/> after it applied a hit.</summary>
    public void OnHit(Hurtbox target, HitData hit, DamageResult result)
    {
        bool playerHit = target.Faction == Faction.Player;

        if (DamageNumbersEnabled && target.Body != null)
        {
            var num = DamageNumber.Create(DamageCalc.DisplayValue(result.Amount).ToString(),
                playerHit ? PlayerDamageColor : EnemyDamageColor, NumberRise, NumberLifetime, NumberFontSize);
            num.GlobalPosition = target.Body.GlobalPosition + new Vector2(_rng.RandfRange(-6f, 6f), -NumberHeight);
            AddChild(num);
        }

        if (ShakeEnabled && Camera != null)
            Camera.AddTrauma(hit.ShakeTrauma * (playerHit ? PlayerHitShakeMultiplier : 1f) * (result.Died ? 1.5f : 1f));

        if (HitStopEnabled) RequestHitStop(hit.HitStop * (result.Died ? 1.5f : 1f));
    }

    public void RequestHitStop(float seconds)
    {
        _hitStop.MaxDuration = MaxHitStop;
        _hitStop.Request(seconds);
        if (_hitStop.Active) Engine.TimeScale = HitStopTimeScale;
    }
}
