using System.Collections.Generic;
using Game.Core;
using Game.Core.Events;
using Game.Core.Items;
using Game.Core.Tiles;
using Game.Core.World;
using Game.Data;
using Game.Nodes.Items;
using Game.Nodes.UI;
using Godot;

namespace Game.Nodes.Chests;

/// <summary>
/// An openable chest (scenes/chests/Chest.tscn), spawned by the <see cref="LevelBuilder"/> from an area's
/// <see cref="ChestPlacementData"/>. A static body on the world layer (blocks like a prop, can't be hit), a direct child
/// of the y-sorted level with its origin at the cell centre. Uses the Gridwright closed/open chest sprites. Opening is
/// one-shot and remembered on the <see cref="WorldState"/> (save v5): the sprite stays open after a load or after leaving
/// and returning. E is handled by the <see cref="Interaction.InteractDirector"/> ("[E] Open ...").
/// </summary>
public partial class Chest : StaticBody2D
{
    public const string Group = "chests";
    private const int ShadowZ = -5;

    [Export] public ChestData? Data { get; set; }

    public string AreaId { get; private set; } = "";
    public bool IsOpen { get; private set; }
    public string DisplayName => string.IsNullOrWhiteSpace(Data?.DisplayName) ? "Chest" : Data!.DisplayName;
    public float OpenRange => Data?.OpenRange > 0f ? Data.OpenRange : 56f;

    private Sprite2D? _sprite;
    private Sprite2D? _shadow;
    private Label? _label;
    private bool _highlighted;
    private WorldState? _world;
    private Player? _player;

    /// <summary>Called by the level before the node enters the tree.</summary>
    public void Configure(ChestData data, string areaId, WorldState world, bool opened, Player? player)
    {
        Data = data;
        AreaId = areaId;
        _world = world;
        _player = player;
        IsOpen = opened;
    }

    public override void _Ready()
    {
        AddToGroup(Group);
        CollisionLayer = CollisionLayers.World;
        CollisionMask = 0;
        TextureFilter = TextureFilterEnum.Nearest;
        if (GetNodeOrNull<CollisionPolygon2D>("Footprint") == null)
        {
            Vector2[] footprint = new Vector2[MapData.PropFootprint(0, 0).Length];
            System.Numerics.Vector2[] src = MapData.PropFootprint(0, 0);
            for (int i = 0; i < src.Length; i++) footprint[i] = new Vector2(src[i].X, src[i].Y);
            var poly = new CollisionPolygon2D { Name = "Footprint", Polygon = footprint };
            AddChild(poly);
            if (GetNodeOrNull<CollisionShape2D>("CollisionShape2D") is { } old) old.Disabled = true;
        }
        BuildLook();
        _label = new Label
        {
            ZIndex = 20,
            HorizontalAlignment = HorizontalAlignment.Center,
            Position = new Vector2(-100, -44),
            Size = new Vector2(200, 20),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings { FontSize = 12, OutlineSize = 4, OutlineColor = new Color(0, 0, 0, 0.9f) },
        };
        AddChild(_label);
        Refresh();
    }

    public void SetHighlighted(bool on)
    {
        if (_highlighted == on) return;
        _highlighted = on;
        Refresh();
    }

    /// <summary>Opens the chest if it was still closed: marks it on the world state, switches the sprite, grants loot.</summary>
    public bool TryOpen()
    {
        if (Data == null || _world == null || IsOpen) return false;
        if (!ChestRules.TryOpen(_world, AreaId, Data.Id))
        {
            IsOpen = true;
            ApplyLook();
            Refresh();
            return false;
        }
        IsOpen = true;
        ApplyLook();
        Refresh();
        GrantLoot();
        GameEvents.Publish(new ChestOpened(Data.Id, AreaId));
        return true;
    }

    private void GrantLoot()
    {
        if (Data == null) return;
        List<ItemStack> loot = ChestLoot.Contents(Data.ToCore(), GodotRandom.Shared);
        PlayerInventory? inv = _player?.Inventory;
        inv?.EnsureInitialized();
        Node? level = GetParent();
        var taken = new List<string>();
        var leftOnGround = new List<string>();
        for (int i = 0; i < loot.Count; i++)
        {
            ItemStack s = loot[i];
            ItemData? item = inv?.Find(s.ItemId);
            if (item == null && Data.Loot != null && Data.Loot.Build().ById.TryGetValue(s.ItemId, out ItemData? fromTable))
                item = fromTable;
            if (item == null)
                foreach (ItemData? d in Data.Items)
                    if (d != null && d.ResolvedId == s.ItemId) { item = d; break; }
            if (item == null)
            {
                GD.PushWarning($"Chest '{Data.Id}': item '{s.ItemId}' is not in the item database; skipped.");
                continue;
            }
            int left = s.Count;
            if (inv != null && inv.Catalog.TryGet(s.ItemId, out _))
            {
                left = inv.Items.Add(s.ItemId, s.Count);
                int got = s.Count - left;
                if (got > 0)
                {
                    GameEvents.Publish(new ItemPickedUp(s.ItemId, got));
                    taken.Add(got > 1 ? $"{item.DisplayName} x{got}" : item.DisplayName);
                }
            }
            if (left > 0 && level != null)
            {
                ItemPickup.Spawn(level, item, left, GlobalPosition + LootDropper.Scatter(i, loot.Count));
                leftOnGround.Add(left > 1 ? $"{item.DisplayName} x{left}" : item.DisplayName);
            }
        }
        if (taken.Count == 0 && leftOnGround.Count == 0) Hud.Message($"The {DisplayName} is empty");
        else
        {
            if (taken.Count > 0) Hud.Message("Took " + string.Join(", ", taken));
            if (leftOnGround.Count > 0) Hud.Message("The rest falls out: " + string.Join(", ", leftOnGround));
        }
        GD.Print($"Chest: opened '{Data.Id}' in '{AreaId}'.");
    }

    private void BuildLook()
    {
        Vector2 anchor = Data?.Anchor is { } a && a != Vector2.Zero ? a : new Vector2(32, 32);
        Vector2 shadowAnchor = Data?.ShadowAnchor is { } sa && sa != Vector2.Zero ? sa : new Vector2(32, 32);
        Vector2 offset = GridwrightPlacement.SpriteOffset(anchor.ToNumerics(), 1, 1).ToGodot();
        Vector2 shadowOffset = GridwrightPlacement.SpriteOffset(shadowAnchor.ToNumerics(), 1, 1).ToGodot();
        _shadow = new Sprite2D
        {
            Name = "Shadow",
            Centered = false,
            Offset = shadowOffset,
            Modulate = new Color(1, 1, 1, Data?.ShadowOpacity ?? 0.35f),
            ZIndex = ShadowZ,
        };
        AddChild(_shadow);
        _sprite = new Sprite2D { Name = "Sprite", Centered = false, Offset = offset };
        AddChild(_sprite);
        ApplyLook();
    }

    private void ApplyLook()
    {
        if (Data == null) return;
        if (_sprite != null) _sprite.Texture = IsOpen ? Data.OpenSprite ?? Data.ClosedSprite : Data.ClosedSprite;
        if (_shadow != null) _shadow.Texture = IsOpen ? Data.OpenShadow ?? Data.ClosedShadow : Data.ClosedShadow;
    }

    private void Refresh()
    {
        if (_label == null) return;
        if (IsOpen)
        {
            _label.Text = "";
            return;
        }
        _label.Text = _highlighted ? $"[E] Open {DisplayName}" : "";
        _label.Modulate = Colors.White;
    }
}
