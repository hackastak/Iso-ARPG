using System.Collections.Generic;
using System.Text;
using Game.Core.Audio;
using Game.Core.Items;
using Game.Core.Stats;
using Game.Data;
using Game.Nodes.Audio;
using Game.Nodes.Items;
using Godot;

namespace Game.Nodes.UI;

/// <summary>
/// Inventory and equipment window (toggle with I, close with Esc), built in code like the rest of the HUD.
/// Left: equipment slots. Right: the bag grid. Below: final stats and details of the hovered/selected item.
/// Mouse: left-click picks an item up / puts it down (move, merge or swap; onto an equipment slot = equip),
/// right-click uses it (equip / eat) or unequips, Shift + left-click drops the stack on the ground.
/// The game keeps running while it is open (Diablo-style); clicks on the window never reach the attack input.
/// The window is a fixed <see cref="WindowSize"/>: the item details (name, kind, effects, affixes, description) sit in a
/// fixed-height <see cref="ScrollContainer"/>, so a long description scrolls inside it and never resizes the window or
/// moves the slot grid (a growing window used to slide the hovered icon out from under the mouse, which ended the hover,
/// shrank the window and looped). The details keep showing the last hovered or selected item when the mouse leaves it.
/// </summary>
public partial class InventoryPanel : PanelContainer
{
    private static readonly EquipSlot[] EquipOrder =
        { EquipSlot.Head, EquipSlot.Body, EquipSlot.Hands, EquipSlot.Feet, EquipSlot.MainHand, EquipSlot.OffHand };

    /// <summary>The window's fixed size in pixels (it never grows or shrinks with its content).</summary>
    public static readonly Vector2 WindowSize = new(440, 380);
    /// <summary>Fixed size of the item details area (name line plus the scrolling text).</summary>
    public static readonly Vector2 DetailsSize = new(264, 124);

    public Player? Player { get; set; }

    private PlayerInventory? _inv;
    private readonly List<ItemSlotView> _bag = new();
    private readonly Dictionary<EquipSlot, ItemSlotView> _equip = new();
    private Label? _stats;
    private Label? _detailsName;
    private Label? _details;
    private int _selected = -1;
    private ItemSlotView? _hovered;
    private ScrollContainer? _detailsScroll;
    // The item the details last showed, kept while nothing is hovered or selected so the text doesn't blink away.
    private string? _lastId;
    private int _lastCount;
    private ItemRoll? _lastRoll;

    public override void _Ready()
    {
        InputSetup.EnsureDefaults();
        Visible = false;
        _inv = Player?.Inventory;
        if (_inv == null)
        {
            GD.PushWarning("InventoryPanel: the player has no PlayerInventory; the window stays empty.");
            return;
        }
        _inv.EnsureInitialized();
        Build(_inv.Items.Size);
        _inv.Changed += Refresh;
        if (Player != null) Player.Stats.Changed += RefreshStats;
        if (Player?.Health != null) Player.Health.HealthChanged += OnHealthChanged;
        Refresh();
    }

    private void OnHealthChanged(float current, float max)
    {
        if (Visible) RefreshStats();
    }

    public override void _ExitTree()
    {
        if (_inv != null) _inv.Changed -= Refresh;
        if (Player != null) Player.Stats.Changed -= RefreshStats;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputSetup.Inventory) || (Visible && @event.IsActionPressed("ui_cancel")))
        {
            GetViewport().SetInputAsHandled();
            bool wasOpen = Visible;
            Visible = !Visible && @event.IsActionPressed(InputSetup.Inventory);
            if (Visible != wasOpen) AudioDirector.Play(Visible ? CueIds.InventoryOpen : CueIds.InventoryClose);
            _selected = -1;
            _hovered = null;
            _lastId = null;
            Refresh();
        }
    }

    private void Build(int slots)
    {
        // Fixed size: the panel is exactly this big whatever is hovered or selected (children can't enlarge it:
        // the details are in a fixed-height scroll area, and every other text is clipped or short).
        CustomMinimumSize = WindowSize;
        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.045f, 0.04f, 0.92f),
            BorderColor = new Color(0.45f, 0.36f, 0.25f),
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 10, ContentMarginBottom = 10,
        });

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        AddChild(col);
        col.AddChild(MakeLabel("Inventory", 18, new Color(1f, 0.85f, 0.55f)));

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        col.AddChild(row);

        // Equipment: two columns of three.
        var equip = new GridContainer { Columns = 2 };
        equip.AddThemeConstantOverride("h_separation", 4);
        equip.AddThemeConstantOverride("v_separation", 4);
        row.AddChild(equip);
        foreach (EquipSlot s in EquipOrder)
        {
            var v = new ItemSlotView { EquipSlot = s, EmptyText = ItemText.SlotName(s) };
            v.Clicked += OnClicked;
            v.HoverChanged += OnHover;
            equip.AddChild(v);
            _equip[s] = v;
        }

        var bag = new GridContainer { Columns = 6 };
        bag.AddThemeConstantOverride("h_separation", 4);
        bag.AddThemeConstantOverride("v_separation", 4);
        row.AddChild(bag);
        for (int i = 0; i < slots; i++)
        {
            var v = new ItemSlotView { Index = i };
            v.Clicked += OnClicked;
            v.HoverChanged += OnHover;
            bag.AddChild(v);
            _bag.Add(v);
        }

        var info = new HBoxContainer();
        info.AddThemeConstantOverride("separation", 16);
        col.AddChild(info);
        _stats = MakeLabel("", 12, Colors.White);
        _stats.CustomMinimumSize = new Vector2(140, 0);
        _stats.ClipText = true; // a long stat line is cut off, never widens the window
        info.AddChild(_stats);
        // Item details: the name on its own line in the rarity colour, then kind, effects, affixes, description.
        var detailsCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        detailsCol.AddThemeConstantOverride("separation", 0);
        info.AddChild(detailsCol);
        _detailsName = MakeLabel("", 13, Colors.White);
        _detailsName.ClipText = true;              // a long name is cut off with "...", never widens the window
        _detailsName.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _detailsName.CustomMinimumSize = new Vector2(DetailsSize.X, 0);
        _detailsName.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        detailsCol.AddChild(_detailsName);

        // The text under the name: a fixed-height scroll area. Longer text (long descriptions, a Rare item with four
        // affixes) scrolls inside it with the wheel; the scroll area's own minimum size is its fixed size.
        _detailsScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(DetailsSize.X, DetailsSize.Y - 20),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Reserve, // room for the bar is always kept, so text never reflows
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Pass,
        };
        detailsCol.AddChild(_detailsScroll);
        _details = MakeLabel("", 12, new Color(0.9f, 0.88f, 0.8f));
        _details.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _details.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _detailsScroll.AddChild(_details);

        col.AddChild(MakeLabel("LMB: pick up / place / equip    RMB: use, equip, unequip    Shift+LMB: drop    I / Esc: close",
            10, new Color(1, 1, 1, 0.55f)));
    }

    private static Label MakeLabel(string text, int size, Color color) => new()
    {
        Text = text,
        MouseFilter = MouseFilterEnum.Ignore,
        LabelSettings = new LabelSettings { FontSize = size, FontColor = color, OutlineSize = 2, OutlineColor = Colors.Black },
    };

    private void OnClicked(ItemSlotView view, InputEventMouseButton mb)
    {
        if (_inv == null) return;
        bool right = mb.ButtonIndex == MouseButton.Right;

        if (view.Index >= 0)
        {
            int i = view.Index;
            if (right)
            {
                _selected = -1;
                _inv.UseSlot(i);
            }
            else if (mb.ShiftPressed)
            {
                _selected = -1;
                _inv.DropSlot(i);
            }
            else if (_selected < 0)
            {
                if (_inv.Items[i] != null) _selected = i;
            }
            else
            {
                if (_selected != i) _inv.Items.Move(_selected, i);
                _selected = -1;
            }
        }
        else if (right || _selected < 0)
        {
            _selected = -1;
            _inv.Unequip(view.EquipSlot); // right-click, or left-click with nothing held: take it off
        }
        else
        {
            // Placing a held bag item on an equipment slot equips it if it belongs there.
            if (_inv.Items[_selected] is { } s && _inv.Catalog.TryGet(s.ItemId, out ItemDef def) && def.IsEquipment && def.Slot == view.EquipSlot)
                _inv.EquipFromSlot(_selected);
            else
                Hud.Message($"That doesn't go in {ItemText.SlotName(view.EquipSlot)}");
            _selected = -1;
        }
        Refresh();
    }

    private void OnHover(ItemSlotView view, bool on)
    {
        if (on) _hovered = view;
        else if (_hovered == view) _hovered = null;
        RefreshDetails();
    }

    private void Refresh()
    {
        if (_inv == null) return;
        if (_selected >= 0 && _inv.Items[_selected] == null) _selected = -1;
        for (int i = 0; i < _bag.Count; i++)
        {
            ItemStack? s = _inv.Items[i];
            _bag[i].SetContent(s?.ItemId, _inv.Find(s?.ItemId), s?.Count ?? 0, i == _selected, s?.Roll);
        }
        foreach ((EquipSlot slot, ItemSlotView v) in _equip)
        {
            ItemStack? e = _inv.Equipment.GetStack(slot);
            v.SetContent(e?.ItemId, _inv.Find(e?.ItemId), e == null ? 0 : 1, false, e?.Roll);
        }
        RefreshStats();
        RefreshDetails();
    }

    private void RefreshStats()
    {
        if (_stats == null || Player == null) return;
        StatBlock st = Player.Stats;
        float armor = st.Get(StatId.Armor);
        int reduction = Mathf.RoundToInt((1f - Game.Core.Combat.DamageCalc.ArmorMultiplier(armor)) * 100f);
        var sb = new StringBuilder();
        sb.AppendLine($"Health  {Mathf.CeilToInt(Player.Health?.Current ?? 0)} / {StatText.Value(StatId.MaxHealth, st.Get(StatId.MaxHealth))}");
        sb.AppendLine($"Damage  {StatText.Number(Player.AttackDamage)} per swing");
        sb.AppendLine($"Armor   {StatText.Number(armor)} (-{reduction}% damage)");
        sb.Append($"Speed   {StatText.Value(StatId.MoveSpeed, st.Get(StatId.MoveSpeed))}");
        _stats.Text = sb.ToString();
    }

    private void RefreshDetails()
    {
        if (_details == null || _detailsName == null || _inv == null) return;
        string? id = _hovered?.ItemId;
        int count = _hovered?.Count ?? 0;
        ItemRoll? roll = _hovered?.Roll;
        if (id == null && _selected >= 0 && _inv.Items[_selected] is { } sel)
        {
            id = sel.ItemId;
            count = sel.Count;
            roll = sel.Roll;
        }
        if (id != null && _inv.Catalog.TryGet(id, out _))
        {
            _lastId = id;
            _lastCount = count;
            _lastRoll = roll;
        }
        else if (_lastId != null)
        {
            // Nothing hovered or selected: keep showing the last item instead of collapsing the text.
            id = _lastId;
            count = _lastCount;
            roll = _lastRoll;
        }
        if (id != null && _inv.Catalog.TryGet(id, out ItemDef def))
        {
            List<string> lines = ItemText.Lines(def, count, roll, LootRulesData.SharedRules);
            _detailsName.Text = lines[0];
            _detailsName.LabelSettings.FontColor = LootRulesData.NameColorOf(roll);
            string text = string.Join("\n", lines.GetRange(1, lines.Count - 1));
            if (text != _details.Text)
            {
                _details.Text = text;
                _detailsScroll?.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, 0);
            }
        }
        else
        {
            _detailsName.Text = "";
            _details.Text = "Hover an item to see what it does.";
        }
    }
}
