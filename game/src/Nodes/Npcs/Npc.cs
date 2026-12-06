using Game.Core;
using Game.Core.Combat;
using Game.Core.Animation;
using Game.Data;
using Game.Nodes.Visual;
using Godot;

namespace Game.Nodes.Npcs;

/// <summary>
/// A non-hostile character standing in an area (scenes/npcs/Npc.tscn), spawned by the <see cref="LevelBuilder"/> from an
/// area's <see cref="NpcPlacementData"/>. A static body on the world layer (blocks the player and enemies like a prop, can't
/// be hit), a direct child of the y-sorted level with its origin at the feet, drawn with a <see cref="CharacterSprite"/> from
/// <see cref="NpcData.Sprite"/> (idle, facing <see cref="FacingIndex"/>). Shows its name over its head, and
/// "[E] Talk to ..." while the <see cref="Dialogue.DialogueController"/> says E would talk to it.
/// </summary>
public partial class Npc : StaticBody2D
{
    public const string Group = "npcs";

    [Export] public NpcData? Data { get; set; }

    /// <summary>Area it stands in (set by the level).</summary>
    public string AreaId { get; private set; } = "";

    /// <summary>0 E, 1 SE, 2 S, 3 SW, 4 W, 5 NW, 6 N, 7 NE.</summary>
    public int FacingIndex { get; private set; } = 3;

    private int _homeFacing = 3;
    private CharacterSprite? _sprite;
    private Label? _label;
    private bool _highlighted;

    /// <summary>Called by the level before the node enters the tree.</summary>
    public void Configure(NpcData data, string areaId, int facing)
    {
        Data = data;
        AreaId = areaId;
        FacingIndex = _homeFacing = Mathf.Clamp(facing, 0, 7);
    }

    public override void _Ready()
    {
        AddToGroup(Group);
        _sprite = GetNodeOrNull<CharacterSprite>("Visual/Character");
        if (Data?.Sprite != null && _sprite != null)
        {
            _sprite.Setup(Data.Sprite);
            _sprite.SetTint(Data.Tint);
        }
        float head = _sprite?.HeadHeight ?? 68f;
        _label = new Label
        {
            ZIndex = 20,
            HorizontalAlignment = HorizontalAlignment.Center,
            Position = new Vector2(-100, -head - 22),
            Size = new Vector2(200, 20),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings { FontSize = 12, OutlineSize = 4, OutlineColor = new Color(0, 0, 0, 0.9f) },
        };
        AddChild(_label);
        Refresh();
    }

    public override void _Process(double delta) =>
        _sprite?.Display((float)delta, new CharacterPose(false, false, AttackPhase.None, 0f, 0f), FacingIndex);

    public string DisplayName => string.IsNullOrWhiteSpace(Data?.DisplayName) ? (Data?.Id ?? "?") : Data!.DisplayName;

    public void SetHighlighted(bool on)
    {
        if (_highlighted == on) return;
        _highlighted = on;
        Refresh();
    }

    /// <summary>Turns to look at a point (screen/global position), e.g. the player when a conversation starts.</summary>
    public void FaceToward(Vector2 globalPoint)
    {
        Vector2 d = globalPoint - GlobalPosition;
        if (d.LengthSquared() < 1f) return;
        FacingIndex = IsoMath.DirectionIndex(new System.Numerics.Vector2(d.X, d.Y), FacingIndex);
    }

    public void ResetFacing() => FacingIndex = _homeFacing;

    private void Refresh()
    {
        if (_label == null) return;
        _label.Text = _highlighted ? $"[E] Talk to {DisplayName}" : DisplayName;
        _label.Modulate = _highlighted ? Colors.White : new Color(1, 1, 1, 0.7f);
    }
}
