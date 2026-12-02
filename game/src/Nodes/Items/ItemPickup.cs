using Game.Data;
using Godot;

namespace Game.Nodes.Items;

/// <summary>
/// An item lying on the ground (scenes/items/ItemPickup.tscn). No physics: the player's <see cref="PlayerInventory"/>
/// finds the nearest one in the "pickups" group, highlights it, and takes it on Interact (E).
/// Placeholder look: a coloured gem from <see cref="ItemData.IconColor"/> with a floating name label.
/// </summary>
public partial class ItemPickup : Node2D
{
    public const string Group = "pickups";
    public const string ScenePath = "res://scenes/items/ItemPickup.tscn";

    [Export] public ItemData? Item { get; set; }
    [Export(PropertyHint.Range, "1,999,1")] public int Count { get; set; } = 1;
    /// <summary>Gem bob height in pixels.</summary>
    [Export(PropertyHint.Range, "0,16,0.5")] public float BobHeight { get; set; } = 3f;

    private Polygon2D? _gem;
    private Label? _label;
    private bool _highlighted;
    private float _time;

    private static PackedScene? _scene;

    /// <summary>Instances the pickup scene under <paramref name="parent"/> (deferred, safe during physics callbacks).</summary>
    public static ItemPickup? Spawn(Node parent, ItemData item, int count, Vector2 globalPosition)
    {
        _scene ??= GD.Load<PackedScene>(ScenePath);
        if (_scene?.Instantiate() is not ItemPickup p)
        {
            GD.PushError($"ItemPickup: cannot instance {ScenePath}.");
            return null;
        }
        p.Item = item;
        p.Count = Mathf.Max(1, count);
        p.Position = globalPosition; // parent is the level (at the origin), like enemies and pillars
        parent.CallDeferred(Node.MethodName.AddChild, p);
        return p;
    }

    public override void _Ready()
    {
        AddToGroup(Group);
        _gem = GetNodeOrNull<Polygon2D>("Gem");
        _label = GetNodeOrNull<Label>("Label");
        _time = (float)GD.RandRange(0.0, 6.0);
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (_gem == null) return;
        _time += (float)delta;
        _gem.Position = new Vector2(0, -6f - BobHeight * (0.5f + 0.5f * Mathf.Sin(_time * 3f)));
    }

    public void SetHighlighted(bool on)
    {
        if (_highlighted == on) return;
        _highlighted = on;
        Refresh();
    }

    /// <summary>Changes the stack size (after a partial pickup) and updates the label.</summary>
    public void SetCount(int count)
    {
        Count = Mathf.Max(1, count);
        Refresh();
    }

    private void Refresh()
    {
        if (_gem != null && Item != null) _gem.Color = Item.IconColor;
        if (_label == null) return;
        string name = Item?.DisplayName ?? "?";
        string text = Count > 1 ? $"{name} x{Count}" : name;
        _label.Text = _highlighted ? $"[E] {text}" : text;
        _label.Modulate = _highlighted ? Colors.White : new Color(1, 1, 1, 0.65f);
    }
}
