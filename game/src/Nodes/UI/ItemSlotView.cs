using System;
using Game.Core.Items;
using Game.Data;
using Godot;

namespace Game.Nodes.UI;

/// <summary>
/// One square in the inventory or equipment grid, drawn in code (placeholder art): a coloured gem from
/// <see cref="ItemData.IconColor"/>, the item's short name and the stack count. Rolled (Magic/Rare) items get a border
/// and short name in their rarity colour.
/// </summary>
public partial class ItemSlotView : Control
{
    public event Action<ItemSlotView, InputEventMouseButton>? Clicked;
    public event Action<ItemSlotView, bool>? HoverChanged;

    /// <summary>Bag slot index, or -1 for an equipment slot.</summary>
    public int Index { get; set; } = -1;
    public EquipSlot EquipSlot { get; set; } = EquipSlot.None;
    /// <summary>Text shown faintly when empty (equipment slot name).</summary>
    public string EmptyText { get; set; } = "";

    public ItemData? Item { get; private set; }
    public string? ItemId { get; private set; }
    public int Count { get; private set; }
    /// <summary>Rarity and affixes of the item shown (null = plain).</summary>
    public ItemRoll? Roll { get; private set; }
    public bool Selected { get; private set; }

    private bool _hover;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(44, 44);
        MouseFilter = MouseFilterEnum.Stop;
        MouseEntered += () => SetHover(true);
        MouseExited += () => SetHover(false);
    }

    public void SetContent(string? itemId, ItemData? item, int count, bool selected, ItemRoll? roll = null)
    {
        if (ItemId == itemId && Item == item && Count == count && Selected == selected && Equals(Roll, roll)) return;
        Roll = roll;
        ItemId = itemId;
        Item = item;
        Count = count;
        Selected = selected;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true } mb && mb.ButtonIndex is MouseButton.Left or MouseButton.Right)
        {
            Clicked?.Invoke(this, mb);
            AcceptEvent();
        }
    }

    private void SetHover(bool on)
    {
        _hover = on;
        QueueRedraw();
        HoverChanged?.Invoke(this, on);
    }

    public override void _Draw()
    {
        var rect = new Rect2(Vector2.Zero, Size);
        DrawRect(rect, new Color(0.1f, 0.09f, 0.08f, 0.95f));
        Color rarity = Roll != null ? LootRulesData.NameColorOf(Roll) : Colors.White;
        Color border = Selected ? new Color(1f, 0.82f, 0.3f) : _hover ? new Color(0.85f, 0.8f, 0.7f)
            : Roll != null ? rarity * new Color(1f, 1f, 1f, 0.9f) : new Color(0.38f, 0.32f, 0.26f);
        DrawRect(rect.Grow(-1f), border, false, Selected || Roll != null ? 2f : 1f);

        Font font = ThemeDB.FallbackFont;
        if (ItemId == null)
        {
            if (EmptyText.Length > 0)
                DrawString(font, new Vector2(0, Size.Y * 0.5f + 4f), EmptyText, HorizontalAlignment.Center, Size.X, 10, new Color(1, 1, 1, 0.3f));
            return;
        }

        Vector2 c = new(Size.X * 0.5f, Size.Y * 0.42f);
        float w = Size.X * 0.3f, h = Size.Y * 0.2f;
        DrawColoredPolygon(new[] { c + new Vector2(0, -h), c + new Vector2(w, 0), c + new Vector2(0, h), c + new Vector2(-w, 0) },
            Item?.IconColor ?? new Color(0.6f, 0.6f, 0.6f));
        string label = Item?.Label ?? ItemId;
        DrawString(font, new Vector2(0, Size.Y - 5f), label, HorizontalAlignment.Center, Size.X, 10, rarity);
        if (Count > 1)
            DrawString(font, new Vector2(2, 12), Count.ToString(), HorizontalAlignment.Right, Size.X - 5f, 11, new Color(1f, 0.9f, 0.5f));
    }
}
