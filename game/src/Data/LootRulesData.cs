using System;
using System.Collections.Generic;
using Game.Core.Items;
using Godot;

namespace Game.Data;

/// <summary>
/// Rarity tiers and random affixes for equipment drops (resources/loot/loot_rules.tres). Loot tables with RollRarity
/// on use it; the inventory, tooltips and ground labels use it for rarity names and colours. The rolling itself is in
/// Core <see cref="LootRules"/>.
/// </summary>
[GlobalClass]
public partial class LootRulesData : Resource
{
    public const string DefaultPath = "res://resources/loot/loot_rules.tres";

    /// <summary>Tiers, usually Common (0 affixes), Magic, Rare. A plain item shows as the first tier with no affixes.</summary>
    [Export] public Godot.Collections.Array<RarityData> Rarities { get; set; } = new();
    [Export] public Godot.Collections.Array<AffixData> Affixes { get; set; } = new();

    private static LootRulesData? _shared;
    private static bool _sharedLoaded;
    private LootRules? _rules;
    private Dictionary<string, Color>? _colors;

    /// <summary>The game's rules (loaded once from <see cref="DefaultPath"/>), or null if that file is missing.</summary>
    public static LootRulesData? Shared
    {
        get
        {
            if (_sharedLoaded) return _shared;
            _sharedLoaded = true;
            _shared = ResourceLoader.Exists(DefaultPath) ? GD.Load<LootRulesData>(DefaultPath) : null;
            if (_shared == null) GD.PushWarning($"LootRulesData: {DefaultPath} is missing; items drop plain and show without rarity.");
            return _shared;
        }
    }

    /// <summary>The shared rules in Core form (empty if the file is missing).</summary>
    public static LootRules SharedRules => Shared?.Rules ?? LootRules.Empty;

    /// <summary>Name colour for an item instance (plain items use the base tier's colour; white without rules).</summary>
    public static Color NameColorOf(ItemRoll? roll) => Shared?.ColorFor(roll) ?? DefaultColor;

    public static readonly Color DefaultColor = new(0.92f, 0.9f, 0.85f);

    /// <summary>Core rules built from the resources (cached). Bad or duplicate entries are reported and skipped.</summary>
    public LootRules Rules => _rules ??= Build();

    public Color ColorFor(ItemRoll? roll)
    {
        _colors ??= BuildColors();
        RarityDef? tier = Rules.RarityOf(roll);
        return tier != null && _colors.TryGetValue(tier.Id, out Color c) ? c : DefaultColor;
    }

    public LootRules Build()
    {
        var rarities = new List<RarityDef>();
        var affixes = new List<AffixDef>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (RarityData? r in Rarities)
        {
            if (r == null) continue;
            try
            {
                RarityDef def = r.ToDef();
                if (seen.Add(def.Id)) rarities.Add(def);
                else GD.PushWarning($"LootRulesData: duplicate rarity id '{def.Id}' skipped.");
            }
            catch (ArgumentException e) { GD.PushError($"LootRulesData: {r.ResourcePath}: {e.Message}"); }
        }
        seen.Clear();
        foreach (AffixData? a in Affixes)
        {
            if (a == null) continue;
            try
            {
                AffixDef def = a.ToDef();
                if (seen.Add(def.Id)) affixes.Add(def);
                else GD.PushWarning($"LootRulesData: duplicate affix id '{def.Id}' skipped.");
            }
            catch (ArgumentException e) { GD.PushError($"LootRulesData: {a.ResourcePath}: {e.Message}"); }
        }
        return new LootRules(rarities, affixes);
    }

    private Dictionary<string, Color> BuildColors()
    {
        var map = new Dictionary<string, Color>(StringComparer.Ordinal);
        foreach (RarityData? r in Rarities)
            if (r != null) map.TryAdd(r.ResolvedId, r.NameColor);
        return map;
    }
}
