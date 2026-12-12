using Game.Core.Audio;
using Game.Core.Camp;
using Game.Core.Events;
using Game.Core.Items;
using Game.Data;
using Game.Nodes.Audio;
using Game.Nodes.Crafting;
using Game.Nodes.Dialogues;
using Game.Nodes.UI;
using Godot;

namespace Game.Nodes.Camp;

/// <summary>
/// The player's camp actions (child "Camp" of the Player): setting up a camp from a kit item (called by
/// <c>PlayerInventory.UseSlot</c>) and resting at one with the rest key (H). Thin adapter over the Core
/// <see cref="CampRules"/>: it asks the level to place the camp, heals the player and spends hunger as the rules say, keeps the
/// rest cooldown, shows the messages and saves the game (resting always saves). Nothing here works during a conversation, while
/// dead or while travelling. See docs/camp.md.
/// </summary>
public partial class CampController : Node
{
    /// <summary>Shown in messages; the rest action is bound to this key (InputSetup.Rest).</summary>
    public static string RestKeyName => Game.Nodes.Shell.KeyLabels.OfAction(InputSetup.Rest);
    /// <summary>Seconds before the "walked up to a camp" hint can show again.</summary>
    private const float HintEvery = 6f;

    /// <summary>The numbers and look. Default: resources/survival/camp.tres (the Player scene assigns it).</summary>
    [Export] public CampData? Data { get; set; }

    /// <summary>Seconds until the next rest heals again (resting still saves meanwhile).</summary>
    public float CooldownLeft { get; private set; }

    private CampSettings? _settings;
    private bool _wasNear;
    private float _hintWait;

    public CampSettings Settings => _settings ??= Data?.ToSettings() ?? new CampSettings();
    public string CampName => Data is { DisplayName.Length: > 0 } d ? d.DisplayName : "Campfire";

    private Player? PlayerNode => GetParent() as Player;

    public override void _Ready()
    {
        InputSetup.EnsureDefaults();
        Data ??= CampData.Shared;
        if (Data == null) GD.PushWarning($"CampController: no CampData ({CampData.DefaultPath} is missing); using built-in defaults.");
    }

    public override void _PhysicsProcess(double delta)
    {
        CooldownLeft = CampRules.TickCooldown(CooldownLeft, (float)delta);
        _hintWait = Mathf.Max(0f, _hintWait - (float)delta);
        if (PlayerNode is not { IsDead: false } p) return;
        bool near = IsNearCamp(p) && !ConversationOpen();
        if (near && !_wasNear && _hintWait <= 0f)
        {
            Hud.Message(CampText.NearHint(CampName, RestKeyName));
            _hintWait = HintEvery;
        }
        _wasNear = near;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputSetup.Rest) || ConversationOpen()) return;
        if (TryRest()) GetViewport().SetInputAsHandled();
    }

    /// <summary>True if the player's feet are within a camp's radius (any station with the camp's station id counts).</summary>
    public bool IsNearCamp() => PlayerNode is { } p && IsNearCamp(p);

    private bool IsNearCamp(Player p) => CraftingStation.NearbyIds(GetTree(), p.GlobalPosition).Contains(Settings.StationId);

    private bool ConversationOpen()
        => GetTree().GetFirstNodeInGroup(DialogueController.Group) is DialogueController { IsOpen: true };

    private LevelBuilder? Level => GetTree().CurrentScene as LevelBuilder ?? PlayerNode?.GetParent() as LevelBuilder;

    /// <summary>
    /// Sets up a camp at the player's feet, if <paramref name="stationId"/> is the camp's station and nothing blocks it. The
    /// caller (the bag) uses up the kit when this returns true. A camp set up while another exists moves it (up to
    /// <see cref="CampSettings.MaxCamps"/>).
    /// </summary>
    public bool TryPlace(string stationId)
    {
        if (PlayerNode is not { } player || Level is not { } level) return false;
        if (stationId != Settings.StationId)
        {
            Hud.Message("Can't set that up here");
            return false;
        }
        PlaceBlock block = CampRules.CheckPlace(player.IsDead, level.IsTravelling, ConversationOpen());
        if (block != PlaceBlock.None)
        {
            Hud.Message(CampText.Blocked(block));
            return false;
        }
        bool moved = level.State.Camps.Count >= Settings.MaxCamps;
        if (!level.PlaceCamp(player.GlobalPosition, Data ?? new CampData()))
        {
            Hud.Message("Can't set up camp here");
            return false;
        }
        GameEvents.Publish(new CampPlaced(level.CurrentArea?.Id ?? ""));
        AudioDirector.Play(CueIds.CraftItem);
        Hud.Message(CampText.Placed(CampName, RestKeyName, moved));
        return true;
    }

    /// <summary>
    /// Rests at a nearby camp: heals and spends hunger as <see cref="CampRules.Rest"/> says, then saves. True if the player
    /// was near a camp (the key press was used); false (with a hint) when there is none or the player can't act.
    /// </summary>
    public bool TryRest()
    {
        if (PlayerNode is not { IsDead: false, InputLocked: false } player || player.Health is not { } health) return false;
        if (ConversationOpen()) return false;
        var hunger = player.Hunger;
        RestResult r = CampRules.Rest(Settings, IsNearCamp(player), health.Current, health.Max, hunger?.Current ?? 0f, CooldownLeft);
        if (r.Kind == RestKind.NotNearCamp)
        {
            Hud.Message($"No {CampName.ToLowerInvariant()} nearby (set one up from a kit in your bag)");
            return false;
        }
        float healed = 0f;
        if (r.Kind == RestKind.Rested)
        {
            healed = health.Heal(r.Heal);
            hunger?.Drain(r.HungerCost);
            if (r.StartCooldown) CooldownLeft = Settings.RestCooldownSeconds;
        }
        AudioDirector.Play(r.Kind == RestKind.Rested ? CueIds.QuestComplete : CueIds.UiClick);
        GameEvents.Publish(new RestedAtCamp(Level?.CurrentArea?.Id ?? "", healed));
        if (GetTree().GetFirstNodeInGroup(SaveGame.Group) is SaveGame save) save.Save(CampText.Rested(r, CampName));
        else Hud.Message(CampText.Rested(r, CampName).Replace(". Game saved", ""));
        return true;
    }
}
