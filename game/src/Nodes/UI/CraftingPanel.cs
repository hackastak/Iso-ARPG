using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core.Audio;
using Game.Core.Crafting;
using Game.Core.Events;
using Game.Core.Items;
using Game.Data;
using Game.Nodes.Audio;
using Game.Nodes.Crafting;
using Game.Nodes.Items;
using Godot;

namespace Game.Nodes.UI;

/// <summary>
/// Crafting window (toggle with C, close with Esc), built in code like the inventory and journal and docked on the
/// left. Lists every unlocked recipe from <see cref="RecipeLibraryData.Shared"/> with its inputs as have/need counts
/// (red when short), greyed out when it can't be crafted right now, and a Craft button (Shift+click, or the "All"
/// button, crafts as many as the bag allows). Stations: recipes with a StationId need a
/// <see cref="CraftingStation"/> of that id near the player; the window shows which are near. The rules are Core
/// <see cref="CraftingRules"/>; this only draws them and applies the player's clicks. See docs/crafting.md.
/// </summary>
public partial class CraftingPanel : PanelContainer
{
    private const float Width = 330f;
    private const float PollSeconds = 0.25f;
    private static readonly Color Gold = new(1f, 0.85f, 0.55f);
    private static readonly Color Dim = new(0.75f, 0.72f, 0.66f);
    private static readonly Color Have = new(0.6f, 0.9f, 0.6f);
    private static readonly Color Short = new(0.95f, 0.5f, 0.45f);

    public Player? Player { get; set; }

    private PlayerInventory? _inv;
    private RecipeBook _book = new();
    private VBoxContainer? _list;
    private Label? _stationLabel;
    private HashSet<string> _stations = new(StringComparer.Ordinal);
    private double _poll;

    public override void _Ready()
    {
        InputSetup.EnsureDefaults();
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        _inv = Player?.Inventory;
        if (_inv == null)
        {
            GD.PushWarning("CraftingPanel: the player has no PlayerInventory; the window stays empty.");
            return;
        }
        _inv.EnsureInitialized();
        _book = RecipeLibraryData.Shared?.Build(_inv.Catalog) ?? new RecipeBook();
        Build();
        _inv.Changed += OnInventoryChanged;
        Refresh();
    }

    public override void _ExitTree()
    {
        if (_inv != null) _inv.Changed -= OnInventoryChanged;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        bool toggle = @event.IsActionPressed(InputSetup.Crafting);
        if (!toggle && !(Visible && @event.IsActionPressed("ui_cancel"))) return;
        GetViewport().SetInputAsHandled();
        bool wasOpen = Visible;
        Visible = toggle && !Visible;
        if (Visible != wasOpen) AudioDirector.Play(Visible ? CueIds.InventoryOpen : CueIds.InventoryClose);
        if (Visible)
        {
            _poll = 0;
            Refresh();
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible || _inv == null) return;
        _poll -= delta;
        if (_poll > 0) return;
        _poll = PollSeconds;
        // Walking up to or away from a station changes what can be crafted.
        HashSet<string> now = NearbyStations();
        if (!now.SetEquals(_stations)) Refresh();
    }

    private void OnInventoryChanged()
    {
        if (Visible) Refresh();
    }

    private HashSet<string> NearbyStations()
        => Player == null || !IsInstanceValid(Player) ? new HashSet<string>(StringComparer.Ordinal)
            : CraftingStation.NearbyIds(GetTree(), Player.GlobalPosition);

    private void Build()
    {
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
        col.AddChild(MakeLabel("Crafting", 18, Gold));
        _stationLabel = MakeLabel("", 11, Dim);
        col.AddChild(_stationLabel);
        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(Width, 340),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        col.AddChild(scroll);
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_list);
        col.AddChild(MakeLabel("C / Esc to close   Shift+click Craft = craft all you can", 10, Dim));
    }

    private void Refresh()
    {
        if (_list == null || _inv == null) return;
        _stations = NearbyStations();
        if (_stationLabel != null)
            _stationLabel.Text = _stations.Count == 0
                ? "No crafting station nearby"
                : "Near: " + string.Join(", ", _stations.OrderBy(s => s, StringComparer.Ordinal).Select(CraftingText.StationName));

        foreach (Node n in _list.GetChildren())
        {
            _list.RemoveChild(n);
            n.QueueFree();
        }
        List<RecipeStatus> statuses = CraftingRules.Evaluate(_book.All, _inv.Items, _stations);
        if (statuses.Count == 0)
        {
            _list.AddChild(MakeLabel("No recipes yet.", 13, Dim));
            return;
        }
        foreach (RecipeStatus s in statuses) _list.AddChild(RecipeCard(s));
    }

    private Control RecipeCard(RecipeStatus s)
    {
        RecipeDef r = s.Recipe;
        bool can = s.CanCraft;
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Pass, TooltipText = Tooltip(r) };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.1f, 0.09f, 0.08f, 0.95f),
            BorderColor = can ? new Color(0.55f, 0.45f, 0.3f) : new Color(0.3f, 0.26f, 0.22f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 6, ContentMarginBottom = 6,
        });
        // Not craftable right now: the whole card is dimmed (the red counts still show what is missing).
        card.Modulate = can ? Colors.White : new Color(1f, 1f, 1f, 0.6f);

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 2);
        card.AddChild(col);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 4);
        col.AddChild(head);
        Label title = MakeLabel(CraftingText.Output(r.Name, r.Output.Count), 14, can ? Colors.White : Dim);
        title.CustomMinimumSize = new Vector2(Width - 190, 0);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        head.AddChild(MakeButton("Craft", can, "Shift+click crafts as many as you can", () => Craft(r, Input.IsKeyPressed(Key.Shift))));
        head.AddChild(MakeButton(s.MaxCount > 1 ? $"All x{s.MaxCount}" : "All", s.MaxCount > 1, "Craft as many as the materials and bag space allow", () => Craft(r, true)));

        foreach (IngredientStatus i in s.Ingredients)
            col.AddChild(MakeLabel("  " + CraftingText.Ingredient(ItemName(i.ItemId), i), 12, i.Enough ? Have : Short));
        if (r.NeedsStation)
        {
            bool near = _stations.Contains(r.StationId!);
            col.AddChild(MakeLabel($"  Station: {CraftingText.StationName(r.StationId)}" + (near ? " (near)" : " (not near)"), 12, near ? Have : Short));
        }
        // Say why when it isn't the obvious "you lack materials" (which the red counts already show).
        if (s.Result is CraftResult.NoRoom or CraftResult.Invalid)
            col.AddChild(MakeLabel("  " + CraftingText.Reason(s.Result, r), 11, Short));
        return card;
    }

    private void Craft(RecipeDef recipe, bool all)
    {
        if (_inv == null || Player is { IsDead: true }) return;
        _stations = NearbyStations();
        int times = all ? Math.Max(1, CraftingRules.MaxCraftable(recipe, _inv.Items, _stations)) : 1;
        CraftResult result = CraftingRules.Craft(recipe, _inv.Items, _stations, times);
        if (result != CraftResult.Ok)
        {
            Hud.Message(CraftingText.Reason(result, recipe));
            Refresh();
            return;
        }
        int total = recipe.Output.Count * times;
        Hud.Message(CraftingText.Crafted(ItemName(recipe.Output.ItemId), total));
        AudioDirector.Play(CueIds.CraftItem);
        GameEvents.Publish(new ItemCrafted(recipe.Id, recipe.Output.ItemId, total));
        // The bag's Changed event already refreshed the list.
    }

    private string ItemName(string id) => _inv != null && _inv.Catalog.TryGet(id, out ItemDef def) ? def.Name : id;

    /// <summary>Hover text of a recipe: what the output does (as in the bag) and the recipe's own description.</summary>
    private string Tooltip(RecipeDef r)
    {
        var lines = new List<string>();
        if (_inv != null && _inv.Catalog.TryGet(r.Output.ItemId, out ItemDef def))
            lines.AddRange(ItemText.Lines(def, r.Output.Count, null, LootRulesData.SharedRules));
        if (!string.IsNullOrWhiteSpace(r.Description)) lines.Add(r.Description.Trim());
        return string.Join("\n", lines);
    }

    private static Button MakeButton(string text, bool enabled, string tooltip, Action onPressed)
    {
        var b = new Button
        {
            Text = text,
            Disabled = !enabled,
            FocusMode = FocusModeEnum.None, // Space is the attack key: a focused button would press on it
            CustomMinimumSize = new Vector2(text.Length > 5 ? 72 : 56, 0),
            TooltipText = tooltip,
        };
        b.Pressed += onPressed;
        return b;
    }

    private static Label MakeLabel(string text, int size, Color color) => new()
    {
        Text = text,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        CustomMinimumSize = new Vector2(Width - 40, 0),
        MouseFilter = MouseFilterEnum.Ignore,
        LabelSettings = new LabelSettings { FontSize = size, FontColor = color, OutlineSize = 2, OutlineColor = Colors.Black },
    };
}
