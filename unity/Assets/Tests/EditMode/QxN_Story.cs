// 12-13 (QX-N, numbers/story): Exercise the same v5 data and transaction entry points as the town and the next UI pass.
using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Rules;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class QxN_Story
{
    // 12-13 (QX-N, numbers/story): All checkpoints round-trip through the real codec.
    static GameState Start() => SaveRules.NewGameState(1, starter: "fox");
    static GameState Reload(GameState s)
    {
        var load = SaveCodec.Decode(SaveCodec.Encode(s));
        Assert.IsTrue(load.ok, load.detail);
        Assert.AreEqual(5, load.state.version);
        return load.state;
    }
    static JObject Rows(string name) => JObject.Parse(Resources.Load<TextAsset>("Data/" + name).text);
    static Mailbox.Letter[] Mail => Rows("letters")["letters"].ToObject<Mailbox.Letter[]>();

    // 12-13 (QX-N, numbers/story): Reading morning mail must not eat the later same-day return event.
    [Test] public void FirstSailReturnAndPrologue()
    {
        var s = Start();
        var letters = Mail;
        Assert.IsTrue(Travel.FirstSail(s));
        Assert.IsNull(Travel.Depart(s, "last").glimpse);
        StringAssert.DoesNotContain("半页", Mailbox.Read(s, letters));
        Assert.AreEqual(2, Travel.Depart(s, "new").glimpse.Length);
        Assert.IsTrue(Travel.ReturnHome(s).ok);
        int before = Inventory.CountOf(s.inventory, "item_berry");
        s = Reload(s);
        StringAssert.Contains("后半页", Mailbox.Read(s, letters));
        Assert.AreEqual(before + 2, Inventory.CountOf(s.inventory, "item_berry"));
        Assert.IsNull(Mailbox.Read(Reload(s), letters));
        Assert.IsNull(Travel.Depart(s, "last").glimpse);
        Travel.ReturnHome(s); Travel.GoTown(s);
        Assert.IsFalse(Town.PrologueDue(s));
        Settlement.Run(s);
        Assert.IsTrue(Town.PrologueDue(s));
        Assert.AreEqual(4, Lighthouse.Text.day2_town_prologue.Length);
        Guide.Bump(s, "prologue");
        Assert.IsFalse(Town.PrologueDue(Reload(s)));
    }

    // 12-13 (QX-N, numbers/story): Keep both event letters and their parcels on missed mornings and full bags. 建议
    // 2026-12-23 (Claude): the residents notice what the player did, once for each time, and not more than twice a day.
    [Test] public void 居民看见玩家做过的事_每件只说一次()
    {
        var s = Start(); s.day = 5; s.player.hunger = 20; s.world.bridge = true;
        var hungry = TownMoments.Say(s, "granny"); StringAssert.Contains("吃", hungry);
        var bridge = TownMoments.Say(s, "granny"); Assert.IsNotNull(bridge); Assert.AreNotEqual(hungry, bridge);
        s.player.hp = 10; Assert.IsNull(TownMoments.Say(s, "granny"), "一天最多两句");
        StringAssert.Contains("睡", TownMoments.Say(s, "ali"));
        s.player.hp = s.player.hunger = 100; s = Reload(s); s.day = 6;
        Assert.IsNull(TownMoments.Say(s, "granny"), "说过的桥不再说");
        s.day = 11; Assert.IsNotNull(TownMoments.Say(s, "granny"), "几天没来");
        Assert.IsNull(TownMoments.Memory(s, "lumi"));
        Town.Of(s).friend["lumi"] = 45; Assert.AreEqual(3, TownMoments.Memory(s, "lumi").Length); Assert.IsNull(TownMoments.Memory(s, "lumi"));
        Town.Of(s).friend["lumi"] = 85; Assert.AreEqual(3, TownMoments.Memory(s, "lumi").Length);
    }

    [Test] public void MorningMailAndEcho()
    {
        var s = Start();
        var letters = Mail;
        var hints = letters.Where(l => l.beforeLight && l.minDay <= 7).ToArray();
        CollectionAssert.AreEqual(new[] { 5, 6, 7 }, hints.Select(l => l.minDay));
        s.day = 9; s.world.bridge = s.world.lighthouseLit = true; s.world.lighthouseStep = 3;
        Assert.IsTrue(Lighthouse.Complete(s, "win", out _));
        Assert.IsFalse(Lighthouse.Complete(s, "win", out _));
        Assert.AreEqual(3, Inventory.CountOf(s.storage, Growth.Shard("fox")));
        Assert.IsFalse(Town.PrologueDue(s));
        Assert.IsFalse(Mailbox.Read(s, letters).Contains("沙丘也"));
        s = Reload(s); Settlement.Run(s);
        var first = Town.Greeting(s, "lumi", "");
        Assert.IsNotEmpty(first);
        s.inventory = GameData.Items.Keys.Where(k => !k.StartsWith("item_seed_") && k != "item_bigbag")
            .Take(Crafting.BagSlots(s)).Select(k => new ItemStack(k, 1)).ToList();
        var msg = Mailbox.Read(s, letters);
        StringAssert.Contains("合影", msg); StringAssert.Contains("沙丘也", msg);
        Assert.AreEqual(2, s.mailGifts.Count);
        Assert.IsNull(Mailbox.Read(Reload(s), letters));
        s = Reload(s); Settlement.Run(s);
        Assert.AreNotEqual(first, Town.Greeting(s, "lumi", ""));
        s.inventory.Clear();
        var rest = Mailbox.Read(s, hints.Concat(letters.Where(l => l.trigger != null)).ToArray());
        Assert.IsFalse(rest.Contains("合影") || rest.Contains("沙丘也") || hints.Any(l => rest.Contains(l.text)));
        foreach (var gift in new[] { "item_seed_starwheat", "item_seed_sunflower" })
            Assert.AreEqual(2, Inventory.CountOf(s.inventory, gift));
        Assert.IsEmpty(s.mailGifts);
        Assert.AreEqual(2, Lighthouse.Text.granny_night_sea_watch.Length);
        Assert.AreEqual(2, Lighthouse.Text.lumi_guardian_perch_sketch.Length);
    }

    // 12-13 (QX-N, numbers/story): Crossing the shore at night and passing Lumi by day are independent, persistent events. 建议
    [Test] public void EchoDistanceAndParty()
    {
        var s = Start();
        s.world.bridge = s.world.lighthouseLit = true;
        s.world.lighthouseStep = Lighthouse.StepCount;
        Assert.IsTrue(Lighthouse.Complete(s, "win", out _));
        Travel.GoTown(s);
        Assert.IsNull(Town.EchoScene(s, 0, 0, 0));
        s.day++; s.clock = GameTime.DayStart;
        Assert.IsNull(Town.EchoScene(s, 1, 3.01f, 4));
        var uid = s.party[0]; s.party.Clear();
        Assert.IsNull(Town.EchoScene(s, 1, 0, 0));
        s.party.Add(uid);
        Assert.AreEqual("sketch", Town.EchoScene(s, 4, 3, 4));
        Assert.AreEqual("sketch", Town.EchoScene(s, 4, 4, 3));
        Guide.Bump(s, "sketch"); s = Reload(s);
        Assert.IsNull(Town.EchoScene(s, 1, 1, 1));
        s.clock = GameTime.NightStart;
        Assert.IsNull(Town.EchoScene(s, 3.01f, 1, 1));
        Assert.AreEqual("seaWatch", Town.EchoScene(s, 3, 4, 4));
        Guide.Bump(s, "seaWatch");
        Assert.IsNull(Town.EchoScene(Reload(s), 1, 1, 1));
    }

    // 12-13 (QX-N, numbers/story): No reply without an explicit valid choice. A skipped soup scene still feeds once. 建议
    [Test] public void DeliverThenChoose()
    {
        var reactions = new HashSet<string>();
        foreach (var choice in GameData.Quest("granny_fish").choices)
        {
            var s = Start(); Travel.GoTown(s);
            s.player.hunger = 95;
            int cash = s.clover;
            Town.Accept(s, "granny_carrot");
            Assert.IsFalse(Town.Complete(s, "granny_carrot").ok);
            Inventory.AddItem(s.inventory, "item_carrot", 3);
            Assert.IsTrue(Town.Complete(s, "granny_carrot").ok);
            Assert.AreEqual(100, s.player.hunger);
            Assert.AreEqual(1, Guide.Stat(s, "soupPending"));
            Assert.IsFalse(Town.Complete(s, "granny_carrot").ok);
            s.town.friend["granny"] = 40;
            Assert.IsTrue(Town.Accept(s, "granny_fish").ok);
            Inventory.AddItem(s.inventory, "item_fish_roast", 3);
            Assert.IsFalse(Town.Complete(s, "granny_fish").ok);
            Assert.IsFalse(Town.Reply(s, "granny_fish", "invalid").ok);
            var result = Town.Reply(s, "granny_fish", choice.key);
            Assert.IsTrue(result.ok); reactions.Add(result.reaction);
            Assert.AreEqual(choice.reaction, result.reaction);
            s = Reload(s);
            Assert.IsFalse(Town.Reply(s, "granny_fish", choice.key).ok);
            Assert.AreEqual(cash + 90, s.clover);
            Assert.AreEqual(50, Town.FriendOf(s, "granny"));
            Assert.AreEqual(4, Inventory.CountOf(s.inventory, "item_fish_roast"));
            Assert.Contains("soup", s.recipes);
        }
        Assert.AreEqual(3, reactions.Count);
    }

    [Test] public void BridgeHintFollowsSavedQuest()
    {
        var s = Start();
        const string flag = "先完成阿栗的「桥头的风向」";
        Assert.AreEqual(flag, Goals.BridgePrerequisite(s));
        Travel.GoTown(s);
        Assert.IsTrue(Town.Accept(s, "ali_wood").ok);
        Assert.AreEqual(flag, Goals.BridgePrerequisite(Reload(s)));

        var legacy = Start();
        legacy.town.quests["ali_wood"] = "active";
        Assert.AreEqual("先完成阿栗的「工坊的木料」", Goals.BridgePrerequisite(Reload(legacy)));
    }

    // 12-13 (QX-N, numbers/story): Wrong area, clock, range, party bonus and hand-in after a reload. 建议
    [Test] public void ObservationIsAnAction()
    {
        var s = Start(); Travel.GoTown(s);
        Town.Accept(s, "ali_wood"); Town.Accept(s, "lumi_shadecat");
        Assert.IsNull(Town.Look(s, "ali_wood", "dock", 0));
        Assert.IsFalse(Town.Complete(s, "ali_wood").ok);
        s.clock = 19 * 60 - 1;
        Assert.IsNull(Town.Look(s, "lumi_shadecat", "north", 1));
        s.clock++;
        Assert.IsNull(Town.Look(s, "lumi_shadecat", "north", 3));
        Assert.IsNull(Town.Look(s, "lumi_shadecat", "works", 0));
        Assert.IsTrue(Town.CanLook(s, "lumi_shadecat", "north", 1));
        Assert.IsFalse(Town.Complete(s, "lumi_shadecat").ok);
        var cat = PetMath.CreateStarter("shadecat", 1, "cat");
        s.pets.Add(cat); s.party.Add(cat.uid);
        Assert.IsFalse(Town.Complete(s, "lumi_shadecat").ok);
        StringAssert.Contains("月影狐猫", Town.Look(s, "lumi_shadecat", "north", 1));
        Assert.IsNull(Town.Look(s, "lumi_shadecat", "north", 1));
        Assert.IsTrue(Town.Complete(s, "lumi_shadecat").ok);
        Travel.LeaveTown(s);
        Assert.IsNotNull(Town.Look(s, "ali_wood", "dock", 1));
        s = Reload(s); Travel.GoTown(s);
        Assert.IsTrue(Town.Complete(s, "ali_wood").ok);
        Assert.AreEqual("missing", Progress.RepairBridge(s).reason);
        foreach (var item in Progress.BridgeCost.items) Inventory.AddItem(s.inventory, item.Key, item.Value);
        Assert.IsTrue(Progress.RepairBridge(s).ok);
        Assert.AreEqual(1, Guide.Stat(s, "bridgePending"));
        Assert.IsFalse(Progress.RepairBridge(s).ok);
    }

    // 12-13 (QX-N, numbers/story): No early completion for a lagging NPC, duplicate marks or a stale callback. 建议
    [Test] public void WalkAndLegacyBridge()
    {
        var s = Start();
        s.town.quests["ali_wood"] = "active";
        Inventory.AddItem(s.inventory, "item_wood", 20);
        s = Reload(s); Travel.GoTown(s);
        Assert.IsTrue(Town.Complete(s, "ali_wood").ok);
        Assert.AreEqual(0, Inventory.CountOf(s.inventory, "item_wood"));
        s.town.friend["ali"] = 40;
        Assert.IsTrue(Town.Accept(s, "ali_bag").ok);
        // 12-13 (QX-N, numbers/story): At noon the carpenter can already be standing in the end circle. 建议
        Assert.AreEqual("start", Town.Accompany(s, "ali_bag", "north", 1, 1, 1).reason);
        Town.CompleteResult Walk(float remaining, float npc) => Town.Accompany(s, "ali_bag", "north", 9, remaining, npc);
        Assert.IsFalse(Walk(7, 7).ok);
        Assert.IsNotEmpty(Walk(6, 6).reaction);
        Assert.IsFalse(Walk(6, 6).ok);
        s = Reload(s);
        Assert.IsNotEmpty(Walk(3, 3).reaction);
        Assert.IsFalse(Town.Complete(s, "ali_bag").ok);
        Assert.IsFalse(Walk(1, 3).ok);
        Assert.AreEqual("bigbag", Walk(1, 1).reward.recipe);
        Assert.IsFalse(Walk(1, 1).ok);
        Assert.AreEqual(50, Town.FriendOf(s, "ali"));
        Assert.AreEqual("done", Town.QuestState(Reload(s), "ali_bag"));
    }

    // 12-13 (QX-N, numbers/story): Lock story totals and short text independently of translations. 建议
    [Test] public void DataContracts()
    {
        var q = GameData.Quests;
        Assert.AreEqual(210, q.Sum(a => a.reward.clover ?? 0));
        Assert.AreEqual(65, q.Sum(a => a.reward.friend ?? 0));
        CollectionAssert.AreEqual(new[] { "soup", "bigbag" }, q.Select(a => a.reward.recipe).Where(x => x != null));
        CollectionAssert.AreEqual(new[] { "item_book_shadow", "item_fox_bell" }, q.Where(a => a.reward.items != null).SelectMany(a => a.reward.items.Keys));
        var end = Rows("ending_lines");
        CollectionAssert.AreEquivalent(new[] { "granny", "ali", "lumi" }, ((JObject)end["residents"]).Properties().Select(p => p.Name));
        Assert.AreEqual(6, Rows("town_lines")["post_lighthouse_greetings"].Children().Sum(p => p.First.Count()));
        // 12-13 (QX-N, numbers/story): A letter's visible line also contains the sender. 建议
        foreach (var letter in Mail)
        {
            var from = letter.from == "innkeeper" ? "旅店老板娘" : GameData.Npcs[letter.from].name;
            Assert.LessOrEqual(from.Length + 1 + letter.text.Length, 28, letter.text);
        }
        // 12-13 (QX-N, numbers/story): Include recipe, skill book and reward descriptions in the same phone text budget.
        foreach (var f in new[] { "lighthouse", "ending_lines", "letters", "quests", "npcs", "research", "town_lines", "items" })
            foreach (var row in Rows(f).Descendants().OfType<JValue>().Where(v => v.Type == JTokenType.String))
            {
                var text = row.ToString();
                // 12-13 (QX-N, numbers/story): Measure the displayed quantities, crop names and payment in the basket lines too. 建议
                if (text.StartsWith("//")) continue;
                var lines = text.Replace("{pet}", "橡冠刺猬").Replace("{day}", "1234").Replace("{unit}", "个")
                    .Replace("{n}", "10").Replace("{item}", "狐火灯芯").Replace("{clover}", "1170").Split('\n');
                Assert.LessOrEqual(lines.Length, 2, row.Path);
                foreach (var line in lines) Assert.LessOrEqual(line.Length, 28, row.Path + " " + line);
            }
    }
}
