using System;
using System.Collections.Generic;
using Game.Core.Combat;
using Game.Core.Events;
using Game.Core.Items;
using Game.Core.Survival;
using Game.Data;
using Game.Nodes.UI;
using Godot;

namespace Game.Nodes.Items;

/// <summary>
/// The player's bag and worn gear: a Core <see cref="Inventory"/> + <see cref="Equipment"/> resolved through the
/// <see cref="ItemDatabase"/>. Lives as a child of the Player ("Inventory"). Picks up the nearest
/// <see cref="ItemPickup"/> on Interact, and does use / equip / unequip / drop for the inventory UI.
/// The Player listens to <see cref="Equipment"/> changes to recompute its stats.
/// </summary>
public partial class PlayerInventory : Node
{
    /// <summary>Every item in the game; needed for saving/loading. Default: resources/items/item_database.tres.</summary>
    [Export] public ItemDatabase? Database { get; set; }
    [Export(PropertyHint.Range, "1,120,1")] public int SlotCount { get; set; } = 24;
    /// <summary>Ground distance (px) within which a pickup can be taken.</summary>
    [Export(PropertyHint.Range, "8,200,1")] public float PickupRange { get; set; } = 44f;
    /// <summary>Put in the bag at the start (list an item several times for several).</summary>
    [Export] public Godot.Collections.Array<ItemData> StartingItems { get; set; } = new();
    /// <summary>Worn at the start.</summary>
    [Export] public Godot.Collections.Array<ItemData> StartingEquipment { get; set; } = new();

    public Inventory Items { get; private set; } = null!;
    public Equipment Equipment { get; private set; } = null!;
    public ItemCatalog Catalog { get; private set; } = null!;

    /// <summary>Raised after the bag or the gear changes (UI refresh).</summary>
    public event Action? Changed;

    private readonly Dictionary<string, ItemData> _byId = new(StringComparer.Ordinal);
    private ItemPickup? _highlighted;
    private bool _initialized;

    private Player? PlayerNode => GetParent() as Player;

    public override void _Ready() => EnsureInitialized();

    /// <summary>Builds the catalog and fills the starting items. Safe to call more than once (e.g. from the Player's _Ready).</summary>
    public void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        if (Database != null)
        {
            (ItemCatalog catalog, Dictionary<string, ItemData> byId) = Database.Build();
            Catalog = catalog;
            foreach (KeyValuePair<string, ItemData> kv in byId) _byId[kv.Key] = kv.Value;
        }
        else
        {
            Catalog = new ItemCatalog();
            GD.PushWarning("PlayerInventory: no ItemDatabase assigned; items can still be picked up but not loaded from saves.");
        }

        Items = new Inventory(Mathf.Max(1, SlotCount), Catalog);
        Equipment = new Equipment(Catalog);
        Items.Changed += () => Changed?.Invoke();
        Equipment.Changed += () => Changed?.Invoke();

        foreach (ItemData? d in StartingEquipment)
            if (Register(d) is { } id && Catalog.Get(id).IsEquipment) Equipment.Equip(id);
        foreach (ItemData? d in StartingItems)
            if (Register(d) is { } id) Items.Add(id, 1);
    }

    /// <summary>The resource for an item id (for icons/colours), or null.</summary>
    public ItemData? Find(string? id) => id != null && _byId.TryGetValue(id, out ItemData? d) ? d : null;

    public override void _PhysicsProcess(double delta)
    {
        ItemPickup? nearest = PlayerNode is { IsDead: false } p ? FindNearest(p.GlobalPosition) : null;
        if (nearest == _highlighted) return;
        if (_highlighted != null && IsInstanceValid(_highlighted)) _highlighted.SetHighlighted(false);
        _highlighted = nearest;
        _highlighted?.SetHighlighted(true);
    }

    /// <summary>True if Interact (E) would pick something up now. Doors yield to pickups: E takes the item first.</summary>
    public bool HasPickupInReach => PlayerNode is { IsDead: false } p && FindNearest(p.GlobalPosition) != null;

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputSetup.Interact) || PlayerNode is not { IsDead: false }) return;
        if (TryPickupNearest()) GetViewport().SetInputAsHandled();
    }

    /// <summary>Takes the nearest pickup in range (as much as fits). True if anything was taken.</summary>
    public bool TryPickupNearest()
    {
        if (PlayerNode is not { } player) return false;
        return TryPickup(FindNearest(player.GlobalPosition));
    }

    /// <summary>Takes this pickup if it is still on the ground and within reach of the player (as much as fits). True if anything was taken.</summary>
    public bool TryPickup(ItemPickup? p)
    {
        if (p?.Item == null || p.IsQueuedForDeletion() || !p.IsInGroup(ItemPickup.Group)) return false;
        if (PlayerNode is not { } player) return false;
        Vector2 d = p.GlobalPosition - player.GlobalPosition;
        if (new Vector2(d.X, d.Y * 2f).Length() > PickupRange) return false;
        string? id = Register(p.Item);
        if (id == null) return false;

        int left = Items.Add(id, p.Count, p.Roll);
        int taken = p.Count - left;
        if (taken <= 0)
        {
            Hud.Message("Inventory full");
            return false;
        }
        string tier = p.Roll != null && LootRulesData.SharedRules.RarityOf(p.Roll) is { } r ? $" ({r.Name})" : "";
        Hud.Message(taken > 1 ? $"Picked up {p.Item.DisplayName} x{taken}{tier}" : $"Picked up {p.Item.DisplayName}{tier}");
        GameEvents.Publish(new ItemPickedUp(id, taken));
        if (left > 0) p.SetCount(left);
        else
        {
            p.RemoveFromGroup(ItemPickup.Group);
            p.QueueFree();
            if (_highlighted == p) _highlighted = null;
        }
        return true;
    }

    /// <summary>Right-click in the bag: equip equipment, eat/drink consumables.</summary>
    public void UseSlot(int slot)
    {
        if (Items[slot] is not { } stack || !Catalog.TryGet(stack.ItemId, out ItemDef def)) return;
        if (def.IsPlaceable)
        {
            // A camp kit: set it up at the player's feet; the kit is only used up when that worked.
            if (PlayerNode?.Camp is not { } camp) Hud.Message("Can't set that up here");
            else if (camp.TryPlace(def.PlacesStation)) ItemActions.UsePlaceable(Items, slot);
            return;
        }
        if (def.IsEquipment)
        {
            ItemActions.EquipFromInventory(Items, slot, Equipment);
            return;
        }
        if (def.IsConsumable)
        {
            Player? player = PlayerNode;
            if (player?.Health is not { } health || player.IsDead) return;
            // Eating must do something: it heals and/or feeds, and is refused (nothing used up) only when both would be wasted.
            var hunger = player.Hunger;
            FoodUse use = FoodRules.Evaluate(def, health.Current, health.Max, hunger?.Current, hunger?.Max);
            if (!use.Allowed)
            {
                Hud.Message(use.Refusal);
                return;
            }
            if (ItemActions.Consume(Items, slot) is { } used)
            {
                float healed = health.Heal(used.HealAmount);
                float fed = hunger?.Restore(used.HungerRestore) ?? 0f;
                Hud.Message(HungerText.Eaten(used.Name, healed, fed));
            }
            return;
        }
        Hud.Message($"{def.Name}: nothing to do with it yet");
    }

    /// <summary>Equips the item in a bag slot (used when it is dropped onto an equipment slot).</summary>
    public bool EquipFromSlot(int slot) => ItemActions.EquipFromInventory(Items, slot, Equipment);

    public void Unequip(EquipSlot slot)
    {
        if (Equipment.Get(slot) == null) return;
        if (!ItemActions.UnequipToInventory(Equipment, slot, Items)) Hud.Message("Inventory full");
    }

    /// <summary>Drops a whole bag slot on the ground at the player's feet.</summary>
    public void DropSlot(int slot)
    {
        if (PlayerNode is not { } player || player.GetParent() is not { } level) return;
        if (Items[slot] is not { } stack || Find(stack.ItemId) is not { } data) return;
        Items.TakeAt(slot);
        Vector2 offset = new Vector2(GD.Randf() * 24f - 12f, 10f + GD.Randf() * 6f);
        ItemPickup.Spawn(level, data, stack.Count, player.GlobalPosition + offset, stack.Roll);
    }

    private ItemPickup? FindNearest(Vector2 feet)
    {
        ItemPickup? best = null;
        float bestDist = PickupRange;
        foreach (Node n in GetTree().GetNodesInGroup(ItemPickup.Group))
        {
            if (n is not ItemPickup p || p.IsQueuedForDeletion()) continue;
            Vector2 d = p.GlobalPosition - feet;
            float ground = new Vector2(d.X, d.Y * 2f).Length(); // undo the 2:1 squash
            if (ground <= bestDist)
            {
                bestDist = ground;
                best = p;
            }
        }
        return best;
    }

    /// <summary>Makes sure an item from a pickup/loot table is in the catalog (warns if it is missing from the database).</summary>
    private string? Register(ItemData? data)
    {
        if (data == null) return null;
        string id = data.ResolvedId;
        if (_byId.ContainsKey(id)) return id;
        try
        {
            Catalog.Add(data.ToDef());
            _byId[id] = data;
            GD.PushWarning($"PlayerInventory: item '{id}' ({data.ResourcePath}) is not in the ItemDatabase; add it so saves can restore it.");
            return id;
        }
        catch (ArgumentException e)
        {
            GD.PushError($"PlayerInventory: {e.Message}");
            return null;
        }
    }
}
