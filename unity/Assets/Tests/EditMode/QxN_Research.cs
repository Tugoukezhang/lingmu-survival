// 12-13 (QX-N, numbers/story): Verify actual yields, repeat protection and input prices rather than a parallel balance model.
using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Rules;
using NUnit.Framework;

public class QxN_Research
{
    // 12-13 (QX-N, numbers/story): Pick dates from the real forecast and board the same airship as a normal player. 建议
    static GameState AtWind(string id)
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        while (s.day < 100 && ExpeditionWind.Today(s).id != id) s.day++;
        Assert.AreEqual(id, ExpeditionWind.Today(s).id);
        Travel.Depart(s, "new");
        Assert.AreEqual(id, ExpeditionWind.Today(SaveCodec.Decode(SaveCodec.Encode(s)).state).id);
        return s;
    }

    // 12-13 (QX-N, numbers/story): A reload or second island cannot reset the daily rock or drift windfall. 建议
    [Test] public void SixWinds()
    {
        Assert.AreEqual(6, GameData.Winds.Count);
        var s = AtWind("wind_crystal");
        Assert.IsFalse(Crafting.Preview(s, "rock").gains.ContainsKey("item_crystal"));
        Inventory.AddItem(s.inventory, "item_pickaxe");
        Assert.AreEqual(2, Crafting.Preview(s, "rock").gains["item_crystal"]);
        Assert.AreEqual(2, Crafting.GatherAt(s, "r1", "rock").gains["item_crystal"]);
        Travel.ReturnHome(s); Travel.Depart(s, "new");
        Assert.IsFalse(Crafting.GatherAt(s, "r1", "rock").gains.ContainsKey("item_crystal"));
        s = AtWind("wind_treasure");
        var inventory = s.inventory;
        s.inventory = GameData.Items.Keys.Where(k => k != "item_bigbag" && k != "item_cloth").Take(Inventory.BagSlots)
            .Select(k => new ItemStack(k, 1)).ToList();
        Assert.AreEqual("full", Camp.OpenChest(s, "c0").reason);
        s.inventory = inventory;
        Assert.AreEqual(40, Camp.OpenChest(s, "c0").loot.clover);
        Assert.AreEqual(20, Camp.OpenChest(s, "c1").loot.clover);
        s = AtWind("wind_berry");
        Assert.AreEqual(3, Crafting.GatherAt(s, "r1", "bush").gains["item_berry"]);
        Assert.AreEqual(3, Crafting.GatherAt(s, "r2", "grass").gains["item_grass"]);
        s = AtWind("wind_tailwind");
        Travel.ReturnHome(s);
        Assert.AreEqual(3, s.pets[0].affection);
        s = AtWind("wind_nap");
        var caught = Battle.AddCaughtPet(s, PetMath.CreateStarter("acorn", 1, "wild"));
        Assert.AreEqual(15, caught.affection);
        s = AtWind("wind_wisp");
        s.clock = GameTime.NightStart;
        var map = IslandGen.Generate(s.expedition.seed);
        var tiles = Night.WickTiles(s, map, (x, y) => map.walk[y][x]);
        Assert.AreEqual(3, tiles.Distinct().Count());
        Assert.IsTrue(Night.PickUpWick(s, tiles[0], Crafting.BagSlots(s)));
        Assert.AreEqual(2, Night.WickTiles(s.Clone(), map, (x, y) => true).Count);
    }

    // 12-13 (QX-N, numbers/story): All six achievements belong to a single species; a miss, plain hit or ambient idle is insufficient. 建议
    [Test] public void DexTasksPayOnce()
    {
        var s = AtWind("wind_berry");
        Growth.Observe(s, "acorn", "walk");
        Growth.ShellBroken(s, "acorn", 0, false);
        Assert.IsFalse(Growth.ClaimResearch(s, "acorn", "dex_nap_spot").ok);
        Assert.IsFalse(Growth.ClaimResearch(s, "acorn", "dex_combo_calm").ok);
        var wild = PetMath.CreateStarter("acorn", 1, "wild");
        var result = Battle.FieldCatch(s, wild, "item_net_grass", "back", 0);
        Assert.IsTrue(result.caught);
        PetCare.Feed(s, result.summary.caught.uid, "item_carrot");
        Growth.Observe(s, "acorn", "eat");
        Growth.ShellBroken(s, "acorn", 1, false);
        Growth.ShellBroken(s, "acorn", 0, true);
        Assert.AreEqual(6, GameData.Tasks.Count);
        foreach (var task in GameData.Tasks)
        {
            Assert.IsFalse(Growth.ClaimResearch(s, "pup", task.id).ok);
            Assert.IsTrue(Growth.ClaimResearch(s, "acorn", task.id).ok, task.id);
            s = SaveCodec.Decode(SaveCodec.Encode(s)).state;
            Assert.IsTrue(Growth.Research(s, "acorn", task.id).claimed);
            Assert.AreEqual("done", Growth.ClaimResearch(s, "acorn", task.id).reason);
        }
        Assert.AreEqual(7, Inventory.CountOf(s.storage, Growth.Shard("acorn")));
        Assert.IsFalse(Growth.ClaimResearch(s, "no", "dex_see").ok);
    }

    // 12-13 (QX-N, numbers/story): First win, bonus chest and boss use independent, once-only keys even with overflow. 建议
    [Test] public void GuaranteedShardSources()
    {
        var s = AtWind("wind_berry");
        var shard = Growth.Shard("fox");
        var loot = Camp.OpenChest(s, "c1", true);
        Assert.AreEqual(1, loot.loot.items[shard]);
        Assert.IsFalse(Camp.OpenChest(s, "c1", true).ok);
        void Finish(string outcome)
        {
            var enemies = new List<PetInstance> { PetMath.CreateStarter("acorn", 1, "wild") };
            var battle = Battle.Create(s.pets, enemies, s.inventory);
            battle.over = outcome;
            Battle.Finish(s, battle);
        }
        Finish("flee");
        Assert.AreEqual(0, Guide.Stat(s, "winShardDay"));
        Finish("win"); s = s.Clone(); Finish("win");
        Assert.AreEqual(1, Inventory.CountOf(s.storage, shard));
        Settlement.Run(s); Finish("win");
        Assert.AreEqual(2, Inventory.CountOf(s.storage, shard));
        Assert.AreEqual("station", Crafting.Craft(s, "shard_fire").reason);
        Travel.ReturnHome(s);
        Assert.IsTrue(Crafting.Craft(s, "shard_fire").ok);
        Assert.AreEqual(0, Inventory.CountOf(s.inventory, shard) + Inventory.CountOf(s.storage, shard));
        Assert.IsFalse(Crafting.Craft(s, "shard_water").ok);
        Assert.AreEqual(Growth.Shard("pup"), Growth.Shard("shark"));
    }

    // 12-13 (QX-N, numbers/story): A paid feed may not silently consume stock through the automatic snack picker. 建议
    [Test] public void TreatsUseStoredMaterialsAtomically()
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        var p = s.pets[0];
        s.storage = new List<ItemStack> { new ItemStack("item_grass", 2) };
        s.clover = 59;
        // 12-13 (QX-N, numbers/story): The quantity selector must not promise a snack that the fee or material check would reject. 建议
        var recipe = GameData.Recipe("treat_fire");
        Assert.AreEqual(2, Crafting.IngredientCount(s, recipe, "item_grass"));
        Assert.AreEqual(0, Crafting.Makeable(s, recipe));
        var before = s.ToJson();
        Assert.IsFalse(Crafting.Craft(s, "treat_fire").ok);
        Assert.AreEqual(before, s.ToJson());
        s.clover++;
        Assert.AreEqual(1, Crafting.Makeable(s, recipe));
        Assert.IsTrue(Crafting.Craft(s, "treat_fire").ok);
        Assert.IsEmpty(s.storage);
        Assert.AreEqual(0, s.clover);
        Inventory.AddItem(s.inventory, "item_treat_water");
        Assert.AreEqual("element", PetCare.Feed(s, p.uid, "item_treat_water").reason);
        Assert.AreEqual(1, Inventory.CountOf(s.inventory, "item_treat_water"));
        Assert.IsFalse(PetCare.IsPetFood("item_treat_fire"));
        var feed = PetCare.Feed(s, p.uid, "item_treat_fire");
        Assert.IsTrue(feed.ok); Assert.AreEqual(10, feed.gain);
        Assert.AreEqual(2 * PetMath.CareExp(SaveRules.StarterLevel), feed.exp);
        Assert.AreEqual("fed", PetCare.Feed(s, p.uid, "item_berry").reason);
        Assert.AreEqual(0, Growth.Research(s, "fox", "dex_fav_feed").count);
    }

    // 12-13 (QX-N, numbers/story): Only active non-welcome pairs count, and a waking bonus cannot be repeated. 建议
    [Test] public void FittedCornersAndCopper()
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        s.clover = 2 * Comfort.FitPrice;
        Cottage.Welcome(s);
        Assert.IsFalse(Comfort.Fit(s, "breakfast").ok);
        int x = 0;
        foreach (string id in new[] { "item_furn_chair", "item_furn_table", "item_furn_shelf" })
        {
            Inventory.AddItem(s.inventory, id);
            Assert.IsTrue(House.Place(s, id, x, 4).ok); x += 2;
        }
        int points = Comfort.Of(s);
        foreach (var set in Comfort.Sets)
        {
            Assert.IsTrue(Comfort.Fit(s, set.id).ok);
            Assert.AreEqual("done", Comfort.Fit(s, set.id).reason);
        }
        Assert.AreEqual(0, s.clover);
        Assert.AreEqual(points + 4, Comfort.Of(s));
        s.player.hunger = 30;
        StringAssert.Contains("共读角", Comfort.AfterSleep(s));
        Assert.AreEqual(50, s.player.hunger);
        Assert.AreEqual(1, s.pets[0].affection);
        Assert.IsNull(Comfort.AfterSleep(s));
        s = SaveCodec.Decode(SaveCodec.Encode(s)).state;
        Assert.IsTrue(House.PickUp(s, House.ItemAt(s, 0, 4)).ok);
        Assert.IsFalse(Comfort.Paired(s, "breakfast"));
        Assert.IsTrue(Comfort.Fitted(s, "breakfast"));
        Assert.AreEqual(2, ToolUpgrades.All.Length);
    }

    // 12-13 (QX-N, numbers/story): No lost seeds or partial debits when land and seed are bought together. 建议
    [Test] public void ExpansionKit()
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        const string seed = "item_seed_pumpkin";
        int slots = Crafting.BagSlots(s);
        s.inventory = GameData.Items.Keys.Where(k => k != "item_bigbag" && k != seed && !Progress.ExpandCost.items.ContainsKey(k))
            .Take(slots - Progress.ExpandCost.items.Count).Select(k => new ItemStack(k, 1)).ToList();
        foreach (var kv in Progress.ExpandCost.items) Inventory.AddItem(s.inventory, kv.Key, kv.Value + 1);
        Assert.AreEqual(760, Progress.ExpansionKitCost.clover);
        s.clover = Progress.ExpansionKitCost.clover - 1;
        Assert.AreEqual("missing", Progress.BuyExpansion(s, true).reason);
        s.clover++;
        string before = s.ToJson();
        Assert.IsTrue(Progress.CheckExpansion(s, false).ok);
        Assert.AreEqual("full", Progress.CheckExpansion(s, true).reason);
        Assert.AreEqual(before, s.ToJson());
        Assert.AreEqual("full", Progress.BuyExpansion(s, true).reason);
        Assert.AreEqual(before, s.ToJson());
        Inventory.RemoveItem(s.inventory, "item_wood", 1);
        Assert.IsTrue(Progress.BuyExpansion(s, true).ok);
        Assert.AreEqual(0, s.clover);
        Assert.AreEqual(12, Inventory.CountOf(s.inventory, seed));
        Assert.AreEqual("done", Progress.BuyExpansion(s).reason);
        Assert.AreEqual(slots, s.inventory.Count);
    }

    // 12-13 (QX-N, numbers/story): The crop basket accepts only its daily crop. Priced food uses the shipping box; utility recipes must explain their use. 建议
    [Test] public void FeedPreviewMatchesCappedReceipt()
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        var pet = s.Pet(s.party[0]);
        pet.level = PetMath.MaxLevel - 1;
        pet.exp = PetMath.ExpToNext(pet.level) - 2;
        pet.affection = PetCare.AffectionMax - 1;
        Inventory.AddItem(s.inventory, "item_treat_fire");
        Assert.AreEqual((1, 2), PetCare.FeedGain(pet, "item_treat_fire"));
        var fed = PetCare.Feed(s, pet.uid, "item_treat_fire");
        Assert.IsTrue(fed.ok);
        Assert.AreEqual((1, 2), (fed.gain, fed.exp));
        Assert.AreEqual((0, 0), PetCare.FeedGain(pet, "item_berry"));
    }

    [Test] public void MixedStorageFreesOneBagSlot()
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        var recipe = GameData.Recipe("shard_fire");
        string shard = Growth.Shard("fox");
        int slots = Crafting.BagSlots(s);
        s.inventory = GameData.Items.Keys.Where(id => id != "item_bigbag" && id != shard && id != recipe.@out)
            .Take(slots).Select(id => new ItemStack(id, 1)).ToList();
        s.storage = new System.Collections.Generic.List<ItemStack> { new ItemStack(shard, 3) };
        string before = s.ToJson();
        Assert.IsFalse(Crafting.FitsRecipe(s, recipe));
        Assert.AreEqual("full", Crafting.Craft(s, recipe.id).reason);
        Assert.AreEqual(before, s.ToJson());
        s.inventory[0] = new ItemStack(shard, 1);
        Assert.IsTrue(Crafting.FitsRecipe(s, recipe));
        Assert.IsTrue(Crafting.Craft(s, recipe.id).ok);
        Assert.AreEqual(1, Inventory.CountOf(s.storage, shard));
        Assert.AreEqual(1, Inventory.CountOf(s.inventory, recipe.@out));
        Assert.AreEqual(slots, s.inventory.Count);
    }

    [Test] public void RecipeValues()
    {
        // 12-13 (QX-N, numbers/story): Even a patient player can sell the ingredients on separate premium days. Read the actual rounded offers. 建议
        var s = SaveRules.NewGameState(1, starter: "fox");
        var offers = new Dictionary<string, int>();
        for (; s.day <= 100 && offers.Count < GameData.Crops.Count; s.day++)
            offers[Errands.BasketCrop(s)] = Errands.BasketPrice(s);
        Assert.AreEqual(GameData.Crops.Count, offers.Count);
        // 12-13 (QX-N, numbers/story): The cooked berry also appears in Granny's errands. Include the two rounded payouts in the table. 建议
        var payouts = new Dictionary<int, int>();
        for (s.day = 2; s.day <= 100 && payouts.Count < 2; s.day++)
        {
            var errand = Errands.Today(s, "granny");
            if (errand.item == "item_berry_roast") payouts[errand.n] = errand.clover;
        }
        Assert.AreEqual(2, payouts.Count);
        Console.WriteLine($"berry errand x1 {payouts[1]} x2 {payouts[2]}");
        foreach (var r in GameData.Recipes.Concat(GameData.PetRecipes))
        {
            var item = GameData.Item(r.@out);
            int cost = r.fee + r.cost.Sum(kv => (Farm.PriceOf(kv.Key) ?? 0) * kv.Value);
            int revenue = (Farm.PriceOf(r.@out) ?? 0) * r.n;
            Console.WriteLine($"{r.id} {cost} -> " + (Farm.Shippable(r.@out) ? revenue.ToString() : item.desc.Replace("\n", " ")));
            // 12-13 (QX-N, numbers/story): Check both types of sale using integer arithmetic. 建议
            if (Farm.Shippable(r.@out))
            {
                int best = r.fee + r.cost.Sum(kv => (offers.TryGetValue(kv.Key, out int price) ? price : Farm.PriceOf(kv.Key) ?? 0) * kv.Value);
                Console.WriteLine($"{r.id} best inputs {best}");
                Assert.GreaterOrEqual(100 * revenue, 115 * Math.Max(cost, best), r.id);
            }
            else Assert.IsTrue(new[] { "进化", "照亮", "捕宠网", "倍率", "睡到", "背包", "收竿", "得到", "舒适度", "喂给" }.Any(item.desc.Contains), r.id);
        }
    }
}
