using System;
using Game.Core.Audio;
using Game.Core.Combat;
using Game.Core.Events;
using Game.Core.Survival;
using Game.Data;
using Game.Nodes.Audio;
using Game.Nodes.Combat;
using Game.Nodes.Dialogues;
using Game.Nodes.UI;
using Godot;

namespace Game.Nodes.Survival;

/// <summary>
/// The player's hunger meter as a node (child "Hunger" of the Player). Thin adapter over the Core
/// <see cref="HungerState"/>: it feeds it time, applies the starvation damage it reports to the player's
/// <see cref="Health"/> (unblockable, see <see cref="Health.TakeUnblockableDamage"/>), shows the warnings, plays the cues,
/// publishes <see cref="HungerLevelChanged"/> and applies the optional well-fed stat bonus. The HUD bar listens to
/// <see cref="Changed"/>. The meter doesn't drain while the player is dead or a conversation is open (the world is paused then; see
/// <c>GamePause</c>). See docs/hunger.md.
/// </summary>
public partial class HungerController : Node
{
    /// <summary>The stat source name the well-fed bonus is applied under.</summary>
    public const string BonusSource = "hunger";

    /// <summary>The numbers. Default: resources/survival/hunger.tres (the Player scene assigns it).</summary>
    [Export] public HungerData? Data { get; set; }

    [ExportGroup("Debug keys")]
    /// <summary>In debug builds (the editor, "Run"): F6 lowers hunger by <see cref="DebugStep"/>, Shift+F6 empties it, F7 refills it.
    /// Handy for seeing the warnings and starvation without waiting. Off in exported release builds.</summary>
    [Export] public bool DebugKeys { get; set; } = true;
    [Export(PropertyHint.Range, "1,100,1")] public float DebugStep { get; set; } = 25f;

    /// <summary>Raised when the shown value changes (whole-number steps) or the level does: current, max, level.</summary>
    public event Action<float, float, HungerLevel>? Changed;

    /// <summary>True if the last damage the player took was starvation (the HUD says "You starved").</summary>
    public bool DiedOfStarvation { get; private set; }

    private HungerState? _state;
    public HungerState State => _state ??= new HungerState((Data ?? HungerData.Shared)?.ToSettings());

    public float Current => State.Current;
    public float Max => State.Max;
    public HungerLevel Level => State.Level;

    private Player? PlayerNode => GetParent() as Player;
    private int _shownValue = int.MinValue;
    private bool _bonusOn;

    public override void _Ready()
    {
        Data ??= HungerData.Shared;
        if (Data == null) GD.PushWarning($"HungerController: no HungerData ({HungerData.DefaultPath} is missing); using built-in defaults.");
        ApplyBonus();
        Notify();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (PlayerNode is not { IsDead: false }) return;
        bool paused = ConversationOpen(); // the world is paused for conversations too, so this is a second guard
        HungerTick t = State.Tick((float)delta, paused);
        if (t.LevelChanged) OnLevelChanged(t.Previous, t.Level);
        if (t.Damage > 0f) Starve(t.Damage);
        Notify();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!DebugKeys || !OS.IsDebugBuild() || @event is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (ConversationOpen()) return; // like the windows: nothing behind the dialogue box
        if (key.PhysicalKeycode == Key.F6) SetWithEffects(key.ShiftPressed ? 0f : State.Current - DebugStep);
        else if (key.PhysicalKeycode == Key.F7) SetWithEffects(State.Max);
        else return;
        GetViewport().SetInputAsHandled();
    }

    private bool ConversationOpen()
        => GetTree().GetFirstNodeInGroup(DialogueController.Group) is DialogueController { IsOpen: true };

    /// <summary>Spends hunger (resting at a camp): lowers the meter, clamped at empty, with the usual level warnings. Never kills by itself.</summary>
    public void Drain(float amount)
    {
        if (amount > 0f) SetWithEffects(State.Current - amount);
    }

    /// <summary>Eats: adds hunger (clamped) and shows level changes. Returns the amount actually added.</summary>
    public float Restore(float amount)
    {
        HungerLevel before = State.Level;
        float added = State.Restore(amount);
        if (added > 0f)
        {
            if (State.Level != before) OnLevelChanged(before, State.Level);
            Notify();
        }
        return added;
    }

    /// <summary>Sets the meter from a save (a fraction 0..1), quietly: no warnings or events, and no stale starvation timer.</summary>
    public void RestoreFraction(float fraction)
    {
        State.SetFraction(Game.Core.Save.SaveSerializer.RepairHungerFraction(fraction));
        DiedOfStarvation = false;
        ApplyBonus();
        Notify();
    }

    private void SetWithEffects(float value)
    {
        HungerLevel before = State.Level;
        State.Set(value);
        if (State.Level != before) OnLevelChanged(before, State.Level);
        Notify();
    }

    private void Starve(float damage)
    {
        if (PlayerNode is not { } player || player.Health is not { } health) return;
        DiedOfStarvation = true; // set first: the player's Died signal fires inside the call
        DamageResult r = health.TakeUnblockableDamage(damage);
        if (!r.Died) DiedOfStarvation = false;
        if (!r.Applied) return;
        player.Hurtbox?.Flash();
        AudioDirector.PlayAt(CueIds.PlayerHurt, player.GlobalPosition);
    }

    private void OnLevelChanged(HungerLevel previous, HungerLevel level)
    {
        ApplyBonus();
        GameEvents.Publish(new HungerLevelChanged(previous, level));
        if (level > previous)
        {
            string warning = HungerText.Warning(level);
            if (level == HungerLevel.Peckish) Hud.Message(warning);
            else if (level >= HungerLevel.Hungry)
            {
                Hud.Toast(warning);
                Hud.Message(warning);
                // Existing cues (no new assets): a soft pluck for Hungry, the player's hurt sound for Starving.
                AudioDirector.Play(level == HungerLevel.Starving ? CueIds.PlayerHurt : CueIds.QuestProgress);
            }
        }
        else if (HungerText.Relief(previous, level) is { Length: > 0 } relief) Hud.Message(relief);
    }

    /// <summary>Applies or removes the well-fed stat bonus (only touches the stats when it changes).</summary>
    private void ApplyBonus()
    {
        if (PlayerNode is not { } player) return;
        bool want = State.Level == HungerLevel.WellFed && Data != null && Data.WellFedBonus.Count > 0;
        if (want == _bonusOn) return;
        _bonusOn = want;
        player.Stats.SetSource(BonusSource, want ? Data!.BonusModifiers() : null);
    }

    private void Notify()
    {
        int shown = Mathf.CeilToInt(State.Current) * 8 + (int)State.Level;
        if (shown == _shownValue) return;
        _shownValue = shown;
        Changed?.Invoke(State.Current, State.Max, State.Level);
    }
}
