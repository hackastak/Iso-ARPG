using Game.Core.Crafting;
using Game.Core.Events;
using Game.Core.Items;
using Game.Core.Stats;
using Xunit;

namespace Game.Core.Tests;

public class CraftingTests
{
    private static ItemCatalog Catalog() => new(new[]
    {
        new ItemDef("firewood", "Firewood", ItemCategory.Material, maxStack: 20),
        new ItemDef("flint", "Flint", ItemCategory.Material, maxStack: 20),
        new ItemDef("torch", "Torch", ItemCategory.Material, maxStack: 10),
        new ItemDef("kit", "Kit", ItemCategory.Material, maxStack: 5),
        new ItemDef("hatchet", "Hatchet", ItemCategory.Equipment, EquipSlot.MainHand,
            modifiers: new[] { new StatModifier(StatId.Damage, ModifierKind.Flat, 5) }),
    });

    private static readonly RecipeDef Torch = new("torch", "Torch", new[] { new RecipeItem("firewood", 1), new RecipeItem("flint", 1) },
        new RecipeItem("torch", 2));
    private static readonly RecipeDef Kit = new("kit", "Kit", new[] { new RecipeItem("firewood", 3), new RecipeItem("flint", 2) },
        new RecipeItem("kit", 1), stationId: "campfire");
    private static readonly RecipeDef Hatchet = new("hatchet", "Hatchet", new[] { new RecipeItem("firewood", 2), new RecipeItem("flint", 2) },
        new RecipeItem("hatchet", 1));

    private static Inventory Bag(int slots = 6, int wood = 0, int flint = 0)
    {
        var inv = new Inventory(slots, Catalog());
        if (wood > 0) inv.Add("firewood", wood);
        if (flint > 0) inv.Add("flint", flint);
        return inv;
    }

    private static readonly string[] None = System.Array.Empty<string>();

    // --- Check / CanCraft ---------------------------------------------------------------------------------------

    [Fact]
    public void Check_OkWhenInputsAreHeldAndThereIsRoom()
    {
        Inventory inv = Bag(wood: 1, flint: 1);
        Assert.Equal(CraftResult.Ok, CraftingRules.Check(Torch, inv, null));
        Assert.True(CraftingRules.CanCraft(Torch, inv, null));
    }

    [Fact]
    public void Check_MissingInputs_WhenAnyInputIsShort()
    {
        Assert.Equal(CraftResult.MissingInputs, CraftingRules.Check(Torch, Bag(wood: 1), null));
        Assert.Equal(CraftResult.MissingInputs, CraftingRules.Check(Torch, Bag(), null));
        Assert.Equal(CraftResult.MissingInputs, CraftingRules.Check(Torch, Bag(wood: 1, flint: 1), null, times: 2));
    }

    [Fact]
    public void Check_SumsInputsAcrossSlots()
    {
        var inv = Bag();
        inv.Add("firewood", 20);
        inv.Add("firewood", 5); // two slots
        inv.Add("flint", 4);
        Assert.Equal(CraftResult.Ok, CraftingRules.Check(Kit, inv, new[] { "campfire" }, times: 2));
        Assert.Equal(CraftResult.MissingInputs, CraftingRules.Check(Kit, inv, new[] { "campfire" }, times: 3));
    }

    [Fact]
    public void Station_NoStationRecipeWorksAnywhere_StationRecipeNeedsItsId()
    {
        Inventory inv = Bag(wood: 3, flint: 2);
        Assert.Equal(CraftResult.Ok, CraftingRules.Check(Torch, inv, null));
        Assert.Equal(CraftResult.Ok, CraftingRules.Check(Torch, inv, new[] { "campfire" }));
        Assert.Equal(CraftResult.MissingStation, CraftingRules.Check(Kit, inv, null));
        Assert.Equal(CraftResult.MissingStation, CraftingRules.Check(Kit, inv, None));
        Assert.Equal(CraftResult.MissingStation, CraftingRules.Check(Kit, inv, new[] { "anvil" }));
        Assert.Equal(CraftResult.Ok, CraftingRules.Check(Kit, inv, new[] { "anvil", "campfire" }));
    }

    [Fact]
    public void Station_IdMatchIsExact()
        => Assert.Equal(CraftResult.MissingStation, CraftingRules.Check(Kit, Bag(wood: 3, flint: 2), new[] { "Campfire" }));

    [Fact]
    public void Locked_RecipeIsRefusedEvenWithEverything()
    {
        var locked = new RecipeDef("t", "T", Torch.Inputs, Torch.Output, unlocked: false);
        Inventory inv = Bag(wood: 5, flint: 5);
        Assert.Equal(CraftResult.Locked, CraftingRules.Check(locked, inv, null));
        Assert.Equal(CraftResult.Locked, CraftingRules.Craft(locked, inv, null));
        Assert.Equal(0, CraftingRules.MaxCraftable(locked, inv, null));
        Assert.Equal(5, inv.CountOf("firewood"));
    }

    [Fact]
    public void Check_NoRoom_WhenTheOutputWouldNotFit()
    {
        // Two slots, both full of unrelated stacks: nothing consumed frees a slot.
        var inv = new Inventory(3, Catalog());
        inv.Add("firewood", 1);     // slot 0 (the only wood: consuming it frees slot 0!)
        inv.Add("flint", 20);       // slot 1
        inv.Add("kit", 5);          // slot 2
        // Torch consumes the single firewood (frees slot 0), so the 2 torches fit there.
        Assert.Equal(CraftResult.Ok, CraftingRules.Check(Torch, inv, null));

        var full = new Inventory(3, Catalog());
        full.Add("firewood", 20);   // slot 0
        full.Add("flint", 20);      // slot 1
        full.Add("kit", 5);         // slot 2: nothing frees up after one torch craft
        Assert.Equal(CraftResult.NoRoom, CraftingRules.Check(Torch, full, null));
    }

    [Fact]
    public void Check_RoomCountsSlotsTheInputsFree_AndTopsUpExistingStacks()
    {
        var inv = new Inventory(2, Catalog());
        inv.Add("firewood", 1);
        inv.Add("flint", 1);
        // Bag is full (2 slots), but both single-item stacks vanish when crafted.
        Assert.Equal(CraftResult.Ok, CraftingRules.Check(Torch, inv, null));

        var withTorches = new Inventory(3, Catalog());
        withTorches.Add("torch", 9);      // slot 0, room for 1 more
        withTorches.Add("firewood", 5);   // slot 1
        withTorches.Add("flint", 5);      // slot 2, bag is full
        // 2 torches: 1 tops up the stack, 1 needs a new slot, and none is freed (5 firewood, 5 flint remain after)
        Assert.Equal(CraftResult.NoRoom, CraftingRules.Check(Torch, withTorches, null));
    }

    [Fact]
    public void Check_InvalidRecipes()
    {
        Inventory inv = Bag(wood: 5, flint: 5);
        var unknownInput = new RecipeDef("a", "A", new[] { new RecipeItem("mystery", 1) }, new RecipeItem("torch", 1));
        var unknownOutput = new RecipeDef("b", "B", Torch.Inputs, new RecipeItem("mystery", 1));
        var noInputs = new RecipeDef("c", "C", System.Array.Empty<RecipeItem>(), new RecipeItem("torch", 1));
        var zeroOutput = new RecipeDef("d", "D", Torch.Inputs, new RecipeItem("torch", 0));
        var zeroInput = new RecipeDef("e", "E", new[] { new RecipeItem("firewood", 0) }, new RecipeItem("torch", 1));
        foreach (RecipeDef r in new[] { unknownInput, unknownOutput, noInputs, zeroOutput, zeroInput })
        {
            Assert.Equal(CraftResult.Invalid, CraftingRules.Check(r, inv, null));
            Assert.Equal(CraftResult.Invalid, CraftingRules.Craft(r, inv, null));
        }
        Assert.Equal(CraftResult.Invalid, CraftingRules.Check(Torch, inv, null, times: 0));
        Assert.Equal(CraftResult.Invalid, CraftingRules.Check(Torch, inv, null, times: -1));
        Assert.Equal(5, inv.CountOf("firewood"));
    }

    // --- Craft ----------------------------------------------------------------------------------------------------

    [Fact]
    public void Craft_ConsumesInputsAndAddsOutput()
    {
        Inventory inv = Bag(wood: 3, flint: 2);
        Assert.Equal(CraftResult.Ok, CraftingRules.Craft(Torch, inv, null));
        Assert.Equal(2, inv.CountOf("firewood"));
        Assert.Equal(1, inv.CountOf("flint"));
        Assert.Equal(2, inv.CountOf("torch"));
    }

    [Fact]
    public void Craft_Several_IsOneStep()
    {
        Inventory inv = Bag(wood: 5, flint: 5);
        Assert.Equal(CraftResult.Ok, CraftingRules.Craft(Torch, inv, null, times: 4));
        Assert.Equal(1, inv.CountOf("firewood"));
        Assert.Equal(1, inv.CountOf("flint"));
        Assert.Equal(8, inv.CountOf("torch"));
    }

    [Fact]
    public void Craft_RaisesChangedOnce_AndNotAtAllOnFailure()
    {
        Inventory inv = Bag(wood: 5, flint: 5);
        int changes = 0;
        inv.Changed += () => changes++;
        Assert.Equal(CraftResult.Ok, CraftingRules.Craft(Torch, inv, null, times: 3));
        Assert.Equal(1, changes);
        Assert.Equal(CraftResult.MissingInputs, CraftingRules.Craft(Torch, inv, null, times: 50));
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Craft_Failure_LeavesNoPartialState()
    {
        // Full bag, nothing freed: inputs must NOT be consumed when the output has nowhere to go.
        var inv = new Inventory(3, Catalog());
        inv.Add("firewood", 20);
        inv.Add("flint", 20);
        inv.Add("kit", 5);
        ItemStack?[] before = Snapshot(inv);
        Assert.Equal(CraftResult.NoRoom, CraftingRules.Craft(Torch, inv, null));
        Assert.Equal(before, Snapshot(inv));

        Inventory few = Bag(wood: 1, flint: 5);
        before = Snapshot(few);
        Assert.Equal(CraftResult.MissingInputs, CraftingRules.Craft(Torch, few, null, times: 2));
        Assert.Equal(CraftResult.MissingStation, CraftingRules.Craft(Kit, Bag(wood: 9, flint: 9), None));
        Assert.Equal(before, Snapshot(few));
    }

    [Fact]
    public void Craft_ConsumesFromTheLastSlotsFirst_LikeRemove()
    {
        var inv = new Inventory(4, Catalog());
        inv.Add("firewood", 20);
        inv.Add("firewood", 3);
        inv.Add("flint", 1);
        Assert.Equal(CraftResult.Ok, CraftingRules.Craft(Torch, inv, null));
        Assert.Equal(new ItemStack("firewood", 20), inv[0]);
        Assert.Equal(new ItemStack("firewood", 2), inv[1]);
    }

    [Fact]
    public void Craft_Equipment_IsAPlainUnrolledItem()
    {
        Inventory inv = Bag(wood: 2, flint: 2);
        Assert.Equal(CraftResult.Ok, CraftingRules.Craft(Hatchet, inv, null));
        ItemStack made = Assert.Single(Items(inv), s => s.ItemId == "hatchet");
        Assert.Equal(1, made.Count);
        Assert.Null(made.Roll); // Common: no rarity roll, no affixes
    }

    [Fact]
    public void Craft_ThatFreesItsOwnSlot_WorksInAFullBag()
    {
        var inv = new Inventory(2, Catalog());
        inv.Add("firewood", 2);
        inv.Add("flint", 2);
        Assert.Equal(CraftResult.Ok, CraftingRules.Craft(Hatchet, inv, null));
        Assert.Equal(new ItemStack("hatchet", 1), Assert.Single(Items(inv)));
    }

    // --- MaxCraftable ---------------------------------------------------------------------------------------------

    [Fact]
    public void MaxCraftable_IsLimitedByTheScarcestInput()
    {
        Assert.Equal(4, CraftingRules.MaxCraftable(Torch, Bag(wood: 10, flint: 4), null));
        Assert.Equal(1, CraftingRules.MaxCraftable(Hatchet, Bag(wood: 3, flint: 3), null)); // 3 / 2 = 1
        Assert.Equal(2, CraftingRules.MaxCraftable(Kit, Bag(wood: 7, flint: 9), new[] { "campfire" })); // 7 / 3 = 2
    }

    [Fact]
    public void MaxCraftable_IsZeroWithoutTheStationOrInputs()
    {
        Assert.Equal(0, CraftingRules.MaxCraftable(Kit, Bag(wood: 9, flint: 9), null));
        Assert.Equal(0, CraftingRules.MaxCraftable(Torch, Bag(wood: 1), null));
    }

    [Fact]
    public void MaxCraftable_IsLimitedByRoom()
    {
        // 3 slots: 20 wood, 20 flint, 1 free. The inputs allow 10 hatchets, but each hatchet takes a whole slot and the
        // wood and flint stacks stay in the bag until they are used up: k hatchets need k + 2 slots, so only 1 fits.
        var inv = new Inventory(3, Catalog());
        inv.Add("firewood", 20);
        inv.Add("flint", 20);
        Assert.Equal(1, CraftingRules.MaxCraftable(Hatchet, inv, null));
        Assert.Equal(CraftResult.NoRoom, CraftingRules.Check(Hatchet, inv, null, times: 2));
        Assert.Equal(CraftResult.Ok, CraftingRules.Craft(Hatchet, inv, null, 1));
        Assert.Equal(1, inv.CountOf("hatchet"));
    }

    [Fact]
    public void MaxCraftable_ForEquipmentInATightBag_IsExact()
    {
        var inv = new Inventory(4, Catalog());
        inv.Add("firewood", 8);   // slot 0
        inv.Add("flint", 8);      // slot 1  (2 free slots)
        // k hatchets need k slots plus the leftover wood and flint stacks: k = 4 uses everything up (4 slots, fits), while
        // k = 3 leaves 2 wood and 2 flint (3 + 2 = 5 slots, does not). The search finds the 4.
        Assert.Equal(CraftResult.NoRoom, CraftingRules.Check(Hatchet, inv, null, 3));
        Assert.Equal(4, CraftingRules.MaxCraftable(Hatchet, inv, null));
        Assert.Equal(CraftResult.Ok, CraftingRules.Craft(Hatchet, inv, null, 4));
        Assert.Equal(4, inv.CountOf("hatchet"));
        Assert.Equal(0, inv.CountOf("firewood"));
    }

    [Fact]
    public void MaxCraftable_CapsAtTheBatchLimit()
    {
        var big = new Inventory(500, Catalog());
        var cheap = new RecipeDef("x", "X", new[] { new RecipeItem("firewood", 1) }, new RecipeItem("torch", 1));
        for (int i = 0; i < 400; i++) big.Add("firewood", 20);
        Assert.True(CraftingRules.MaxCraftable(cheap, big, null) <= CraftingRules.MaxBatch);
    }

    // --- Evaluate / Available ---------------------------------------------------------------------------------------

    [Fact]
    public void Evaluate_ListsUnlockedRecipesWithHaveAndNeed_AndKeepsTheOrder()
    {
        var hidden = new RecipeDef("hidden", "Hidden", Torch.Inputs, Torch.Output, unlocked: false);
        Inventory inv = Bag(wood: 3, flint: 1);
        List<RecipeStatus> list = CraftingRules.Evaluate(new[] { Torch, hidden, Kit, Hatchet }, inv, null);
        Assert.Equal(new[] { "torch", "kit", "hatchet" }, list.Select(s => s.Recipe.Id).ToArray());
        Assert.Equal(CraftResult.Ok, list[0].Result);
        Assert.Equal(1, list[0].MaxCount);
        Assert.Equal(CraftResult.MissingStation, list[1].Result);
        Assert.False(list[1].CanCraft);
        Assert.Equal(CraftResult.MissingInputs, list[2].Result);
        Assert.Equal(new[] { new IngredientStatus("firewood", 2, 3), new IngredientStatus("flint", 2, 1) }, list[2].Ingredients.ToArray());
        Assert.True(list[2].Ingredients[0].Enough);
        Assert.False(list[2].Ingredients[1].Enough);
    }

    [Fact]
    public void Available_DependsOnInventoryAndNearbyStations()
    {
        RecipeDef[] all = { Torch, Kit, Hatchet };
        Inventory inv = Bag(wood: 3, flint: 2);
        Assert.Equal(new[] { "torch", "hatchet" }, CraftingRules.Available(all, inv, null).Select(r => r.Id).ToArray());
        Assert.Equal(new[] { "torch", "kit", "hatchet" }, CraftingRules.Available(all, inv, new[] { "campfire" }).Select(r => r.Id).ToArray());
        Assert.Empty(CraftingRules.Available(all, Bag(), new[] { "campfire" }));
    }

    // --- RecipeBook / validation / text ------------------------------------------------------------------------------

    [Fact]
    public void RecipeBook_KeepsOrder_RejectsDuplicateIds()
    {
        var book = new RecipeBook(new[] { Torch, Kit });
        Assert.Equal(new[] { "torch", "kit" }, book.All.Select(r => r.Id).ToArray());
        Assert.True(book.TryGet("kit", out RecipeDef kit));
        Assert.Same(Kit, kit);
        Assert.False(book.TryGet("nope", out _));
        Assert.Throws<ArgumentException>(() => book.Add(Torch));
        Assert.Throws<ArgumentException>(() => new RecipeDef(" ", "x", Torch.Inputs, Torch.Output));
    }

    [Fact]
    public void RecipeDef_NormalisesStationAndName()
    {
        var r = new RecipeDef("id", "", Torch.Inputs, Torch.Output, stationId: "  ");
        Assert.Null(r.StationId);
        Assert.False(r.NeedsStation);
        Assert.Equal("id", r.Name);
        Assert.True(r.Unlocked);
        Assert.True(new RecipeDef("k", "K", Torch.Inputs, Torch.Output, stationId: " campfire ").NeedsStation);
    }

    [Fact]
    public void Validation_ReportsEveryKindOfProblem()
    {
        ItemCatalog c = Catalog();
        Assert.Empty(RecipeValidation.Validate(new[] { Torch, Kit, Hatchet }, c));
        var bad = new RecipeDef("bad", "", new[] { new RecipeItem("mystery", 1), new RecipeItem("firewood", 0), new RecipeItem("firewood", 1) },
            new RecipeItem("ghost", 0), stationId: "camp fire");
        string all = string.Join("\n", RecipeValidation.Validate(new[] { Torch, Torch, bad }, c));
        Assert.Contains("Duplicate recipe id 'torch'", all);
        Assert.Contains("input item 'mystery' doesn't exist", all);
        Assert.Contains("input 'firewood' count 0", all);
        Assert.Contains("'firewood' is listed twice", all);
        Assert.Contains("output item 'ghost' doesn't exist", all);
        Assert.Contains("output count 0", all);
        Assert.Contains("station id 'camp fire'", all);
        Assert.Contains("no inputs", string.Join("\n", RecipeValidation.Check(new RecipeDef("e", "E", System.Array.Empty<RecipeItem>(), Torch.Output), c)));
    }

    [Theory]
    [InlineData("campfire", "Campfire")]
    [InlineData("stone_oven", "Stone oven")]
    [InlineData("  anvil ", "Anvil")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Text_StationName(string? id, string expected) => Assert.Equal(expected, CraftingText.StationName(id));

    [Fact]
    public void Text_LinesAndReasons()
    {
        Assert.Equal("Firewood 1/2", CraftingText.Ingredient("Firewood", new IngredientStatus("firewood", 2, 1)));
        Assert.Equal("Torch", CraftingText.Output("Torch", 1));
        Assert.Equal("Torch x2", CraftingText.Output("Torch", 2));
        Assert.Equal("Crafted Torch x6", CraftingText.Crafted("Torch", 6));
        Assert.Equal("", CraftingText.Reason(CraftResult.Ok, Torch));
        Assert.Equal("Needs a nearby campfire", CraftingText.Reason(CraftResult.MissingStation, Kit));
        Assert.Equal("Bag is full", CraftingText.Reason(CraftResult.NoRoom, Torch));
        Assert.Equal("Missing materials", CraftingText.Reason(CraftResult.MissingInputs, Torch));
    }

    // --- Inventory helpers used by crafting ------------------------------------------------------------------------

    [Fact]
    public void Inventory_CloneIsIndependent_AndCopySlotsFromRaisesChangedOnce()
    {
        Inventory inv = Bag(wood: 5);
        Inventory copy = inv.Clone();
        copy.Remove("firewood", 5);
        Assert.Equal(5, inv.CountOf("firewood"));
        int changes = 0;
        inv.Changed += () => changes++;
        inv.CopySlotsFrom(copy);
        Assert.Equal(0, inv.CountOf("firewood"));
        Assert.Equal(1, changes);
        Assert.Throws<ArgumentException>(() => inv.CopySlotsFrom(new Inventory(2, Catalog())));
    }

    [Fact]
    public void ItemCrafted_IsAnEventThatIsNotAPickup()
    {
        var bus = new EventBus();
        var crafted = new List<ItemCrafted>();
        int pickups = 0;
        bus.Subscribe<ItemCrafted>(crafted.Add);
        bus.Subscribe<ItemPickedUp>(_ => pickups++);
        bus.Publish(new ItemCrafted("torch", "torch", 2));
        Assert.Equal(new ItemCrafted("torch", "torch", 2), Assert.Single(crafted));
        Assert.Equal(0, pickups);
    }

    private static ItemStack?[] Snapshot(Inventory inv) => Enumerable.Range(0, inv.Size).Select(i => inv[i]).ToArray();
    private static List<ItemStack> Items(Inventory inv) => Snapshot(inv).Where(s => s != null).Select(s => s!.Value).ToList();
}

public class StationProximityTests
{
    [Fact]
    public void GroundDistance_UndoesTheIsoSquash()
    {
        Assert.Equal(100f, StationProximity.GroundDistance(0, 0, 100, 0), 3);
        Assert.Equal(100f, StationProximity.GroundDistance(0, 0, 0, 50), 3);   // 50 px down is 100 on the ground
        Assert.Equal(100f, StationProximity.GroundDistance(10, 10, 10, -40), 3);
    }

    [Fact]
    public void Near_ReturnsStationsWithinTheirOwnRadius()
    {
        var spots = new[]
        {
            new StationSpot("campfire", 100, 100, 96),
            new StationSpot("anvil", 400, 100, 50),
            new StationSpot("", 100, 100, 999),
        };
        Assert.Equal(new[] { "campfire" }, StationProximity.Near(100, 100, spots).ToArray());
        Assert.Equal(new[] { "campfire" }, StationProximity.Near(190, 100, spots).ToArray());       // 90 px away
        Assert.Empty(StationProximity.Near(200, 100, spots));                                       // 100 px away: outside 96
        Assert.Equal(new[] { "anvil" }, StationProximity.Near(430, 100, spots).ToArray());
        Assert.Empty(StationProximity.Near(100, 160, spots));                                       // 60 px down = 120 ground px
        Assert.Equal(new[] { "campfire" }, StationProximity.Near(100, 140, spots).ToArray());       // 40 px down = 80 ground px
    }

    [Fact]
    public void Near_HandlesNoStationsAndSeveralOfTheSameId()
    {
        Assert.Empty(StationProximity.Near(0, 0, System.Array.Empty<StationSpot>()));
        var two = new[] { new StationSpot("campfire", 0, 0, 10), new StationSpot("campfire", 500, 0, 10) };
        Assert.Single(StationProximity.Near(500, 0, two));
    }

    [Fact]
    public void Near_FeedsCraftingRules()
    {
        var kit = new RecipeDef("kit", "Kit", new[] { new RecipeItem("firewood", 1) }, new RecipeItem("firewood", 1), stationId: "campfire");
        var inv = new Inventory(3, new ItemCatalog(new[] { new ItemDef("firewood", "Firewood", maxStack: 20) }));
        inv.Add("firewood", 2);
        var spots = new[] { new StationSpot("campfire", 0, 0, 96) };
        Assert.Equal(CraftResult.MissingStation, CraftingRules.Check(kit, inv, StationProximity.Near(500, 0, spots)));
        Assert.Equal(CraftResult.Ok, CraftingRules.Check(kit, inv, StationProximity.Near(50, 0, spots)));
    }
}
