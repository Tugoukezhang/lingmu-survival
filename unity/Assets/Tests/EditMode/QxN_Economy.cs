// 12-13 (QX-N, numbers/story): Drive the production transactions, including overnight cash, real opponents and first-win experience.
using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Core;
using Lingmu.Rules;
using NUnit.Framework;

public class QxN_Economy
{
    // 12-13 (QX-N, numbers/story): A solo starter takes two encounters per trip. Use the same wild levels and launch seeds as the scene. 建议
    static void Encounters(GameState s, IslandMap map)
    {
        var pool = GameData.Pets.Select(p => p.id).ToArray();
        int fought = 0;
        for (int i = 0; i < map.pets.Count && fought < 2; i++)
        {
            var w = map.pets[i];
            if (Math.Abs(w.tx - map.airship.tx) + Math.Abs(w.ty - map.airship.ty) < 4.5f) continue;
            int level = PetMath.WildLevel(s.day, new Mulberry32((long)map.seed * 31 + i).Next);
            var foes = Battle.MakeWildGroup(w.species, level, map.seed, i, s.day, pool);
            var party = s.party.Select(s.Pet).ToList();
            if (!Battle.CanStart(party)) break;
            foreach (var foe in foes) Growth.DexSee(s, foe.species);
            var battle = Battle.Create(party, foes, s.inventory, () => .5);
            var g = Gale.Create(battle, Gale.Seed(foes[0].uid, s.day));
            Gale.QuickCalm(g);
            for (int shot = 0; shot < 30 && battle.over == null && !Gale.AllCalm(g); shot++)
            {
                Gale.Shoot(g, g.Foe.body.p - g.me.p, 1);
                if (battle.over == null && !Gale.AllCalm(g)) Gale.WildActs(g);
            }
            if (!Gale.LetGo(g) && battle.over == null) Gale.Flee(g);
            Battle.Finish(s, battle, w.id);
            fought++;
        }
    }

    // 12-13 (QX-N, numbers/story): Reserve the first stone for actual evolution. A direct drop also counts.
    static bool Evolve(GameState s)
    {
        var p = s.pets[0];
        var stone = GameData.Species(p.species).evolution.stone;
        // 12-13 (QX-N, numbers/story): Check the stone we banked on departure before spending another set of shards.
        if (Inventory.CountOf(s.inventory, stone) == 0 && s.storage != null && Inventory.CountOf(s.storage, stone) > 0)
            Assert.IsTrue(Explore.Withdraw(s, stone, Crafting.BagSlots(s)).ok);
        if (Inventory.CountOf(s.inventory, stone) == 0)
        {
            var forge = GameData.PetRecipes.First(r => r.@out == stone);
            if (Crafting.CanCraft(s, forge.id).ok) Assert.IsTrue(Crafting.Craft(s, forge.id).ok);
        }
        return Growth.TryEvolve(s, p.uid).ok;
    }

    // 12-13 (QX-N, numbers/story): Vary save seeds and all three starter choices. Keep right-censored players in both quantiles. 建议
    [Test] public void StarterWindow()
    {
        var days = new List<int>();
        foreach (var species in GameData.Starters)
        {
            var sample = new List<int>();
            for (int i = 0; i < 32; i++)
            {
                var s = SaveRules.NewGameState(1, 20261108 + i, species);
                var p = s.pets[0];
                while (s.day <= 12)
                {
                    Travel.Depart(s, "new");
                    var map = IslandGen.Generate(s.expedition.seed);
                    foreach (var bush in map.resources.Where(r => r.type == "bush").Take(1))
                        Crafting.GatherAt(s, bush.id, bush.type);
                    var chest = map.chests.FirstOrDefault(c => !c.bonus);
                    if (chest != null) Camp.OpenChest(s, chest.id);
                    Encounters(s, map);
                    Travel.ReturnHome(s);
                    Explore.DepositAll(s, id => id == "item_berry" || id == GameData.Species(species).evolution.stone);
                    if (Inventory.CountOf(s.inventory, "item_berry") == 0) Assert.IsTrue(Town.Buy(s, "item_berry").ok);
                    Assert.IsTrue(PetCare.Feed(s, p.uid, "item_berry").ok);
                    PetCare.PetPet(s, p.uid);
                    if (Evolve(s)) break;
                    Settlement.Run(s);
                }
                sample.Add(s.day);
            }
            days.AddRange(sample);
            Print(species, sample);
        }
        Print("all", days);
        Assert.That(Quantile(days, .5), Is.InRange(6, 9));
        Assert.That(Quantile(days, .9), Is.LessThanOrEqualTo(9));
    }

    // 12-13 (QX-N, numbers/story): Nearest-rank percentiles, reporting misses instead of discarding them. 建议
    static int Quantile(List<int> values, double q) => values.OrderBy(x => x).ElementAt((int)Math.Ceiling(q * values.Count) - 1);
    static void Print(string species, List<int> days) => Console.WriteLine($"{species} n={days.Count} p50={Quantile(days,.5)} p90={Quantile(days,.9)} " +
        string.Join(" ", days.GroupBy(x => x).OrderBy(g => g.Key).Select(g => (g.Key > 12 ? "miss" : "D" + g.Key) + "=" + g.Count())));

    // 12-13 (QX-N, numbers/story): Four successful casts at each shore. Open bottles immediately and ship fish only after meals. 建议
    static void Fish(GameState s)
    {
        Fishing.NewDay(s);
        for (int i = 0; i < 4; i++)
        {
            var catchResult = Fishing.Catch(s, s.player.area, ++s.fishingAttempts);
            Assert.IsNull(catchResult.error);
            if (catchResult.item == "item_bottle") Fishing.OpenBottle(s);
        }
    }

    // 12-13 (QX-N, numbers/story): Pin two achievable jobs from the live daily pool. A single starter cannot finish the third. 建议
    static void TwoJobs(GameState s)
    {
        var daily = Daily.Ensure(s);
        daily.tasks = Daily.Pool.Where(x => x.id is "gather" or "craft" or "pet")
            .Select(x => new DailyTask { id = x.id, stat = x.stat, n = x.n, text = x.text }).ToList();
    }

    // 12-13 (QX-N, numbers/story): Only resources generated on this island. Carry supplies home, never count a sale on deposit. 建议
    static void Trip(GameState s)
    {
        Explore.DepositAll(s, id => GameData.Item(id).tool || id == "item_fish_roast");
        Assert.IsTrue(Travel.Depart(s, "new").ok);
        var map = IslandGen.Generate(s.expedition.seed);
        void Gather(string type, int limit)
        {
            foreach (var r in map.resources.Where(x => x.type == type && !x.rare && !s.expedition.changes.collected.Contains(x.id)).Take(limit))
                Assert.IsTrue(Crafting.GatherAt(s, r.id, type).ok, "D" + s.day + " " + type);
        }
        if (s.day == 1)
        {
            Gather("tree", 6); Gather("rock", 5);
            Assert.IsTrue(Crafting.Craft(s, "axe").ok && Crafting.Craft(s, "pickaxe").ok);
        }
        Gather("tree", 6); Gather("rock", 6); Gather("grass", 3); Gather("bush", 2); Gather("crystal", 2);
        var chest = map.chests.First(c => !c.bonus);
        Assert.IsTrue(Camp.OpenChest(s, chest.id).ok, "chest " + s.day);
        // 12-13 (QX-N, numbers/story): The default first island has no grass; never inject a free rod. Cast as soon as it can be made.
        if (Inventory.CountOf(s.inventory, "item_rod") == 0) Crafting.Craft(s, "rod");
        if (Inventory.CountOf(s.inventory, "item_rod") > 0) Fish(s);
        Encounters(s, map);
        if (s.day == 4 || s.day == 9)
        {
            Travel.PassTime(s, GameTime.NightStart - s.clock);
            foreach (var tile in Night.WickTiles(s, map, (x, y) => map.walk[y][x] && !map.water[y][x]).ToArray())
                Assert.IsTrue(Night.PickUpWick(s, tile, Crafting.BagSlots(s)));
        }
        Assert.IsTrue(Travel.ReturnHome(s).ok);
        if (Inventory.CountOf(s.inventory, "item_rod") > 0) Fish(s);
    }

    // 12-13 (QX-N, numbers/story): Each discretionary goal must actually be affordable, paid and placed; balances are before sleep. 建议
    [TestCase(20261108), TestCase(20261109)]
    public void TwentyOneDays(int seed) => RunDays(seed, true);

    // 12-13 (QX-N, numbers/story): Same trips and farm, without optional room purchases or paid snacks. 建议
    [Test] public void SaverComparison() => RunDays(20261108, false);
    // 12-13 (QX-N, numbers/story): Counterfactual uses the same income, planting and seed schedule, with no pipes. 建议
    [TestCase(20261108, true), TestCase(20261109, true), TestCase(20261108, false)]
    public void NoIrrigation(int seed, bool extras) => RunDays(seed, extras, false);

    // 12-13 (QX-N, numbers/story): Buy the same furniture before the N3 workbench and comfort controls are available. 建议
    [TestCase(20261108), TestCase(20261109)]
    public void BeforePages(int seed) => RunDays(seed, true, true, false);

    // 12-13 (QX-N, numbers/story): Use the S08 circle and actual daily multiplier. Only the lead-up to a fully calm boss is skipped. 建议
    static void FinishTower(GameState s)
    {
        var party = s.party.Select(s.Pet).ToList();
        var boss = Gale.BossPet(party.Max(p => p.level));
        var b = Battle.Create(party, new List<PetInstance> { boss }, s.inventory, () => .5);
        var g = Gale.CreateBoss(b, s.day);
        var circle = Enumerable.Range(0, 17).Select(i => new GV((float)Math.Cos(Math.PI * i / 8), (float)Math.Sin(Math.PI * i / 8))).ToList();
        g.fog.Clear(); g.Foe.calm = Gale.CalmMax;
        bool first = s.flags.firstWinDay != s.day;
        int cash = s.clover;
        var shard = Growth.Shard(s.pets[0].species);
        int Stored() => s.storage == null ? 0 : Inventory.CountOf(s.storage, shard);
        int before = Stored();
        Assert.IsTrue(Gale.CloseCircle(g, g.Foe, circle, default, .5f));
        Assert.IsFalse(Gale.CloseCircle(g, g.Foe, circle, default, .5f));
        var result = Battle.Finish(s, b);
        Assert.AreEqual(first, result.firstWin);
        Assert.AreEqual(PetMath.ExpForKO(boss.level) * (first ? PetMath.FirstWinExpMult : 1), result.exp.Single().amount);
        Assert.IsTrue(Lighthouse.Complete(s, result.result, out _));
        Assert.IsFalse(Lighthouse.Complete(s, result.result, out _));
        Assert.AreEqual(first ? 4 : 3, Stored() - before);
        Assert.AreEqual(cash + Lighthouse.RewardClover, s.clover);
    }

    // 12-13 (QX-N, numbers/story): Both daily first-win states must pay exactly once on the same victory. 建议
    [TestCase(true), TestCase(false)]
    public void TowerPayout(bool first)
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        Travel.GoTown(s);
        s.world.bridge = s.world.lighthouseLit = true;
        s.world.lighthouseStep = Lighthouse.StepCount;
        if (!first) { s.flags.firstWinDay = s.day; Guide.Stats(s)["winShardDay"] = s.day; }
        FinishTower(s);
    }

    // 12-13 (QX-N, numbers/story): Check production menu gates, stale quotes, the copper row, save/load and the final section. 建议
    [Test] public void PipePurchaseAndWater()
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        Travel.GoTown(s);
        s.world.expanded = true;
        s.toolUps = new List<string> { "can" };
        Assert.IsFalse(Irrigation.Offered(s));
        // 12-13 (QX-N, numbers/story): A valid lit lighthouse save includes every completed repair step.
        s.world.bridge = s.world.lighthouseLit = s.world.lighthouseBossDone = true;
        s.world.lighthouseStep = Lighthouse.StepCount;
        int quote = Irrigation.Price(0);
        s.clover = quote - 1;
        Assert.AreEqual("clover", Irrigation.Buy(s, 0).reason);
        Assert.AreEqual(quote - 1, s.clover);
        s.clover++;
        Assert.IsTrue(Irrigation.Buy(s, 0).ok);
        Assert.AreEqual(0, s.clover);
        s.clover = 10000;
        Assert.IsFalse(Irrigation.Buy(s, 0).ok);
        Assert.AreEqual(10000, s.clover);
        Travel.LeaveTown(s);
        Assert.IsFalse(Irrigation.Buy(s, 1).ok);
        Inventory.AddItem(s.inventory, "item_seed_carrot", 8);
        for (int i = 0; i < 8; i++)
        {
            string key = Farm.PlotKey(i % Farm.FarmW, i / Farm.FarmW);
            Assert.IsTrue(Farm.Till(s, key).ok);
            Assert.IsTrue(Farm.Plant(s, key, "item_seed_carrot").ok);
            if (i < 3) Assert.IsTrue(Farm.Water(s, key).ok);
        }
        Assert.AreEqual(0, Irrigation.Run(s, 0));
        Assert.AreEqual(3, Irrigation.Run(s, 3));
        Assert.AreEqual(6, s.farm.plots.Values.Count(p => p.watered));
        var restored = SaveCodec.Decode(SaveCodec.Encode(s));
        Assert.IsTrue(restored.ok, restored.detail);
        s = restored.state;
        Assert.AreEqual(1, Irrigation.Level(s));
        Assert.AreEqual(0, Irrigation.Run(s, 1));
        Farm.GrowCrops(s);
        s.day++;
        Assert.IsTrue(Farm.Water(s, Farm.PlotKey(0, 0)).ok);
        Assert.AreEqual(5, Irrigation.Run(s, 1));
        Travel.GoTown(s);
        for (int i = 1; i < Irrigation.Sections; i++) Assert.IsTrue(Irrigation.Buy(s, i).ok);
        Assert.IsFalse(Irrigation.Buy(s, Irrigation.Sections).ok);
        Assert.IsFalse(Irrigation.Offered(s));
    }

    // 12-13 (QX-N, numbers/story): Test the HUD's selected area and actual spot keys across travel, save, reply and noon turn-around. 建议
    [Test] public void StoryPointers()
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        void Expect(string area, string place)
        {
            var goal = Goals.Pick(s, null);
            Assert.AreEqual(area, goal.area);
            Assert.AreEqual(place, goal.place);
        }
        Travel.GoTown(s);
        Assert.IsTrue(Town.Accept(s, "ali_wood").ok);
        Expect("home", "dock");
        Travel.LeaveTown(s);
        Expect("home", "dock");
        // 12-13 (QX-N, numbers/story): The exact HUD gate is one-shot even on the edge of the approach.
        Assert.IsTrue(Goals.CanObserve(s, "ali_wood", "dock", Town.QuestRadius));
        Assert.IsNotNull(Town.Look(s, "ali_wood", "dock", Town.QuestRadius));
        Assert.IsFalse(Goals.CanObserve(s, "ali_wood", "dock", Town.QuestRadius));
        var restored = SaveCodec.Decode(SaveCodec.Encode(s));
        Assert.IsTrue(restored.ok, restored.detail);
        s = restored.state;
        Expect("town", "npc:ali");
        Travel.GoTown(s);
        Assert.IsTrue(Town.Complete(s, "ali_wood").ok);
        Assert.IsTrue(Town.Accept(s, "lumi_shadecat").ok);
        s.clock = 19 * 60;
        Expect("town", "north");
        Assert.IsNotNull(Town.Look(s, "lumi_shadecat", "north", Town.QuestRadius));
        Expect("town", "npc:lumi");
        Assert.IsTrue(Town.Complete(s, "lumi_shadecat").ok);
        s.town.quests["granny_carrot"] = "done";
        s.town.friend["granny"] = 40;
        Assert.IsTrue(Town.Accept(s, "granny_fish").ok);
        Expect("town", "npc:granny");
        Assert.IsTrue(Town.Reply(s, "granny_fish", "pet").ok);
        s.town.friend["ali"] = 40;
        Assert.IsTrue(Town.Accept(s, "ali_bag").ok);
        Guide.Stats(s)["aliWalkOut"] = 1;
        Expect("town", "fountain");
        Guide.Stats(s).Remove("aliWalkOut");
        Expect("town", "north");
        s = SaveRules.NewGameState(1, starter: "fox");
        s.town.quests["ali_wood"] = "active";
        Assert.AreEqual("工坊的木料", Goals.QuestTitle(s, GameData.Quest("ali_wood")));
        Assert.IsFalse(Goals.All(s).Any(g => g.id == "town:ali_wood"));
        // 12-13 (QX-N, numbers/story): Both legacy orders survive a visit to their new lookouts. 建议
        Assert.IsFalse(Goals.CanObserve(s, "ali_wood", "dock", 0));
        s.town.quests["lumi_shadecat"] = "active";
        Travel.GoTown(s); s.clock = 19 * 60;
        Assert.IsFalse(Goals.CanObserve(s, "lumi_shadecat", "north", 0));
    }

    static void RunDays(int seed, bool extras, bool irrigation = true, bool pages = true)
    {
        var s = SaveRules.NewGameState(1, seed, "fox");
        // 12-13 (QX-N, numbers/story): Account for Granny's welcome pieces and earlier comfort from the first sleep.
        Cottage.Welcome(s);
        int Have(string id) => Inventory.CountOf(s.inventory, id);
        void Take(string id) => Explore.Withdraw(s, id, Crafting.BagSlots(s));
        void Sell(string id) { if (Have(id) > 0) Assert.IsTrue(Farm.Ship(s, id, Have(id)).ok); }
        void Check(Res r, string action) => Assert.IsTrue(r.ok, $"D{s.day} {action}: {r.reason} cash {s.clover}");
        var furnishings = new[] { "chair", "table", "lamp", "rug", "plant", "shelf" };
        // 12-13 (QX-N, numbers/story): Keep later harvests and uncollected box proceeds out of today's wallet.
        int paid = 0, evolvedDay = 0, pumpkins = 0;
        Console.WriteLine($"Seed {seed} extras={extras} pipes={irrigation} pages={pages} day | open | old box | cash in | spend | close | pending box | level | bond | goal");
        // 12-13 (QX-N, numbers/story): Follow the same wallet through the next crop cycle. 建议
        for (int d = 1; d <= 21; d++)
        {
            int open = s.clover - paid, spend = 0;
            var purchases = new List<string>();
            void Buy(string name, Res result)
            {
                Check(result, name);
                purchases.Add(name);
            }
            TwoJobs(s);
            Trip(s);
            // 12-13 (QX-N, numbers/story): Never label a missing fishing day as four catches. The first seed lacks grass on its opening island. 建议
            int expected = seed == 20261108 && d == 1 ? 0 : 4;
            Assert.AreEqual(expected, s.homeCatches, "home D" + d);
            Assert.AreEqual(expected, s.expeditionCatches, "island D" + d);
            Explore.DepositAll(s, id => GameData.Item(id).tool || id is "item_fish" or "item_fish_gold" or "item_fish_roast" or "item_evo_fire");
            Take("item_wood"); Take("item_fish_roast");
            if (s.clock < 19 * 60) Travel.PassTime(s, 19 * 60 - s.clock);
            while (s.player.hunger <= 70 && Have("item_fish") > 0)
            {
                Check(Crafting.Craft(s, "fish_roast"), "cook");
                Assert.IsTrue(Survival.Eat(s, "item_fish_roast").ok);
            }
            if (d == 9) for (int n = 0; n < 2; n++) Check(Crafting.Craft(s, "fish_roast"), "lamp");
            Sell("item_fish"); Sell("item_fish_gold");
            Take("item_carrot"); Take("item_seed_carrot");
            for (int i = 0; i < 6; i++)
            {
                string key = Farm.PlotKey(i, 0);
                if (Farm.Ripe(Farm.PlotOf(s, key))) Check(Farm.Harvest(s, key), "harvest");
            }
            // 12-13 (QX-N, numbers/story): Fetch building supplies before leaving home.
            Take("item_stone"); Take("item_crystal"); Take("item_cloth"); Take("item_foxwick");
            Check(Travel.GoTown(s), "town");
            if (d == 2)
            {
                Check(Town.Accept(s, "ali_wood"), "accept");
                Check(Town.Accept(s, "granny_carrot"), "accept");
                Check(Town.Accept(s, "lumi_shadecat"), "accept");
                Assert.IsNotNull(Town.Look(s, "lumi_shadecat", "north", 1));
                Check(Town.Complete(s, "lumi_shadecat"), "lumi");
            }
            if (d == 3) Check(Town.Complete(s, "ali_wood"), "ali");
            if (d == 4) Check(Town.Complete(s, "granny_carrot"), "soup");
            if (s.world.bridge) Progress.ClaimBridgeGift(s);
            int before = s.clover;
            if (d == 2) Buy("book", Town.Buy(s, Town.Stock(s).First(x => GameData.Item(x.id).book != null).id));
            if (d == 3) Buy("can", ToolUpgrades.Buy(s, "can"));
            if (d == 4) Buy("bridge", Progress.RepairBridge(s));
            if (d == 5) Buy("hoe", ToolUpgrades.Buy(s, "hoe"));
            // 12-13 (QX-N, numbers/story): The comparison keeps both copper upgrades and the same bridge date. 建议
            if (extras && d >= 6 && d <= 11) Buy(furnishings[d - 6], Town.Buy(s, "item_furn_" + furnishings[d - 6]));
            // 12-13 (QX-N, numbers/story): Keep the original twelve days, then invest one section per visit with a replant reserve. 建议
            int level = Irrigation.Level(s);
            if (irrigation && d > 12 && Irrigation.Offered(s) && s.clover >= 800 + Irrigation.Price(level))
                Buy("pipe" + (level + 1), Irrigation.Buy(s, level));
            spend += before - s.clover;
            if (d == 9)
            {
                foreach (var step in Lighthouse.Text.repair_steps)
                    Assert.IsTrue(Lighthouse.TryDeliver(s, out var message), step.title + message);
                // 12-13 (QX-N, numbers/story): Include S08 experience in the following islands without a second victory payment.
                Assert.IsTrue(Lighthouse.CanStart(s));
                FinishTower(s);
            }
            Check(Travel.LeaveTown(s), "home");
            if (d == 2) Assert.IsNotNull(Town.Look(s, "ali_wood", "dock", 1));
            // 12-13 (QX-N, numbers/story): A saving player uses only the welcome furnishings. 建议
            if (extras && d >= 6 && d <= 11) Check(House.Place(s, "item_furn_" + furnishings[d - 6], (d - 6) * 2, d == 11 ? 5 : 4), "place");
            before = s.clover;
            // 12-13 (QX-N, numbers/story): Plant half the second field each day, paying shop prices. No crop is sold ahead of harvest. 建议
            if (d == 8 || d == 9)
            {
                Take("item_seed_pumpkin");
                // 12-13 (QX-N, numbers/story): Use the existing expansion and seed counters independently before the kit UI lands.
                if (d == 8) Buy("expansion", Progress.BuyExpansion(s));
                Buy("pumpkins", Farm.BuySeed(s, "pumpkin", Progress.ExpansionSeeds));
                for (int i = 0; i < Progress.ExpansionSeeds; i++)
                {
                    string key = Farm.PlotKey(6 + i % 6, (d - 8) * 2 + i / 6);
                    Check(Farm.Till(s, key), "till"); Check(Farm.Plant(s, key, "item_seed_pumpkin"), "plant");
                }
            }
            // 12-13 (QX-N, numbers/story): Replant harvested pumpkins at retail. Only overnight settlement can pay the box.
            var ripe = s.farm.plots.Where(kv => kv.Value.crop == "pumpkin" && Farm.Ripe(kv.Value)).Select(kv => kv.Key).ToArray();
            if (ripe.Length > 0)
            {
                Take("item_seed_pumpkin");
                int seeds = ripe.Length - Have("item_seed_pumpkin");
                if (seeds > 0) Buy("replant", Farm.BuySeed(s, "pumpkin", seeds));
                foreach (var key in ripe)
                {
                    Check(Farm.Harvest(s, key), "pumpkin");
                    Check(Farm.Plant(s, key, "item_seed_pumpkin"), "replant");
                    pumpkins++;
                }
                Sell("item_pumpkin");
            }
            if (d == 1 || d % 3 == 1)
            {
                if (Have("item_seed_carrot") < 6) Buy("carrots", Farm.BuySeed(s, "carrot", 6 - Have("item_seed_carrot")));
                for (int i = 0; i < 6; i++)
                {
                    string key = Farm.PlotKey(i, 0);
                    if (d == 1) Check(Farm.Till(s, key), "till");
                    Check(Farm.Plant(s, key, "item_seed_carrot"), "plant");
                }
            }
            foreach (string key in s.farm.plots.Keys.ToArray())
                // 12-13 (QX-N, numbers/story): Pipes must save actions without changing growth, earnings or daily rewards. 建议
                if (Farm.PlotAction(s, key) == "water")
                {
                    Check(Farm.Water(s, key), "water");
                    Irrigation.Run(s, 1);
                }
            if (d >= 4) Sell("item_carrot");
            var p = s.pets[0];
            // 12-13 (QX-N, numbers/story): Keep one daily feed in both routes. 建议
            if (extras && pages && d >= 4)
            {
                Buy("treat", Crafting.Craft(s, "treat_fire"));
                Check(PetCare.Feed(s, p.uid, "item_treat_fire"), "treat");
            }
            else { Take("item_berry"); Check(PetCare.Feed(s, p.uid, "item_berry"), "feed"); }
            PetCare.PetPet(s, p.uid);
            // 12-13 (QX-N, numbers/story): Record successful evolution, not simply reaching a level threshold.
            if (!p.evolved && Evolve(s)) evolvedDay = d;
            // 12-13 (QX-N, numbers/story): Once planting is paid for, commission at most one fitted corner while keeping a reserve. 建议
            if (pages && s.world.expanded && s.clover >= Progress.ExpandCost.clover + Comfort.FitPrice)
                foreach (var set in Comfort.Sets)
                    if (Comfort.Paired(s, set.id) && !Comfort.Fitted(s, set.id)) { Buy(set.id, Comfort.Fit(s, set.id)); break; }
            spend += before - s.clover;
            Assert.AreEqual(2, Daily.Check(s).done.Count, "daily " + d);
            // 12-25 (Claude): the presents of the beginner steps count as income
            Guide.Check(s);
            int box = Farm.ShippingValue(s);
            Console.WriteLine($"{d} | {open} | {paid} | {s.clover - open - paid + spend} | {spend} | {s.clover} | {box} | {p.level} | {p.affection} | {string.Join("+", purchases)}");
            // 12-13 (QX-N, numbers/story): Report surplus on the comparison route without requiring these purchases. 建议
            if (extras && pages && d >= 4) Assert.IsNotEmpty(purchases);
            // 12-13 (QX-N, numbers/story): Keep the original checkpoint before continuing the test. 建议
            if (d == 12 && extras && pages) Assert.That(s.clover, Is.InRange(300, 800));
            if (d == 21) break;
            var report = Settlement.Run(s);
            Weather.AfterSettlement(s, report);
            Comfort.AfterSleep(s);
            paid = box;
        }
        // 12-13 (QX-N, numbers/story): Verify the whole second field was sold, with no credit for the next harvest.
        Assert.IsTrue(s.pets[0].evolved);
        Assert.AreEqual(Farm.FarmW * Farm.FarmH, pumpkins);
        // 12-13 (QX-N, numbers/story): End with roughly one to three expansion-and-seed budgets on hand, excluding pending shipments. 建议
        if (irrigation) Assert.That(s.clover, Is.InRange(800, 2400));
        else Assert.AreEqual(0, Irrigation.Level(s));
        Console.WriteLine($"evolved D{evolvedDay}, box included {s.clover + Farm.ShippingValue(s)}");
    }
}
