// 2026-12-25 (Claude): the fish album (Rules/FishBook.cs)
using System.Collections.Generic;
using System.Linq;
using Lingmu.Rules;
using NUnit.Framework;
using UnityEngine;

public class FishBookTests
{
    static GameState New(int seed = 7) => SaveRules.NewGameState(seed: seed, starter: "fox");
    static int Day(GameState s, bool rain) { for (int d = 3; d < 200; d++) if ((Weather.Of(s, d) == "rain") == rain) return d; return -1; }

    [Test] public void 每种鱼都有钓得到的时候_每个钟点都有鱼()
    {
        var s = New(); int dry = Day(s, false), wet = Day(s, true); var met = new HashSet<string>();
        foreach (int day in new[] { dry, wet }) foreach (string place in new[] { "home", "expedition" }) for (int h = 0; h < 24; h++)
        {
            s.day = day; s.clock = h * 60 + 20; var now = FishBook.All.Where(k => FishBook.Bites(s, k, place)).ToList();
            Assert.IsTrue(now.Any(k => !k.rare) && now.Any(k => k.rare), $"{place} {h} 点");
            foreach (var k in now) met.Add(k.id);
        }
        CollectionAssert.AreEquivalent(FishBook.All.Select(k => k.id), met);
        foreach (var k in FishBook.All)
        {
            Assert.Less(k.small, k.big, k.id); Assert.IsNotEmpty(FishBook.When(k)); Assert.IsNotEmpty(FishBook.Where(k)); Assert.IsNotEmpty(k.about);
            Assert.IsTrue(k.id == "item_fish_gold" ? GameData.Item(k.id) != null : Resources.Load<Sprite>("UI/Fish/" + k.id), "缺图 " + k.id);
        }
    }

    [Test] public void 同一竿永远是同一条_第一次有礼_集齐四八十二种各送一次()
    {
        var s = New(); int gifts = 0, firsts = 0, clover = s.clover; s.clock = 9 * 60;
        Assert.IsNull(FishBook.Land(s, "home", "item_bottle", 1)); Assert.IsNull(s.fishBook);
        for (int cast = 1; cast < 4000 && FishBook.Count(s) < FishBook.All.Length; cast++)
        {
            s.day = 1 + cast % 60; s.clock = cast * 97 % 1440; string place = cast % 2 == 0 ? "home" : "expedition"; bool gold = cast % 9 == 0;
            var ask = FishBook.Ask(s, place, gold, cast); var again = FishBook.Ask(GameState.FromJson(s.ToJson()), place, gold, cast);
            Assert.AreEqual(ask.kind.id, again.kind.id); Assert.AreEqual(ask.length, again.length); Assert.That(ask.length, Is.InRange(ask.kind.small, ask.kind.big));
            Assert.IsTrue(FishBook.Bites(s, ask.kind, place)); int before = FishBook.Note(s, ask.kind.id)?.best ?? 0;
            var r = FishBook.Land(s, place, gold ? "item_fish_gold" : "item_fish", cast);
            Assert.AreEqual(ask.kind.id, r.kind.id); Assert.AreEqual(before == 0, r.first); Assert.AreEqual(before > 0 && r.length > before, r.record);
            Assert.AreEqual(Mathf.Max(before, r.length), FishBook.Note(s, r.kind.id).best); if (r.first) firsts++; else Assert.Zero(r.clover); if (r.mark != null) gifts++;
            clover += r.clover;
        }
        Assert.AreEqual(FishBook.All.Length, FishBook.Count(s)); Assert.AreEqual(12, firsts); Assert.AreEqual(3, gifts); Assert.AreEqual(clover, s.clover);
        Assert.AreEqual(12 * FishBook.FirstClover + FishBook.Marks.Sum(m => m.clover), s.clover - New().clover);
        foreach (var m in FishBook.Marks) foreach (var (id, n) in m.items) Assert.GreaterOrEqual(Inventory.CountOf(s.inventory, id) + Inventory.CountOf(s.storage ?? new List<ItemStack>(), id), n, id);
        Assert.IsNull(FishBook.Next(s));
    }

    [Test] public void 背包满了礼物进仓库_旧存档没有鱼谱也能用()
    {
        var s = New(); s.inventory = GameData.Items.Keys.Where(k => !k.StartsWith("item_seed_") && k != "item_bigbag").Take(Crafting.BagSlots(s)).Select(k => new ItemStack(k, 1)).ToList();
        s.fishBook = FishBook.All.Where(k => k.rare || k.place == "expedition").Take(3).ToDictionary(k => k.id, k => new FishNote { n = 1, best = 1, day = 1 });
        s.clock = 12 * 60; var r = FishBook.Land(s, "home", "item_fish", 5); Assert.IsTrue(r.first && r.stored); Assert.AreEqual(4, r.mark.kinds);
        Assert.AreEqual(3, Inventory.CountOf(s.storage, "item_seed_strawberry"));
        var old = GameState.FromJson(New().ToJson()); Assert.IsNull(old.fishBook); Assert.Zero(FishBook.Count(old)); Assert.AreEqual(4, FishBook.Next(old).kinds);
        var back = GameState.FromJson(s.ToJson()); Assert.AreEqual(4, FishBook.Count(back)); Assert.AreEqual(r.length, FishBook.Note(back, r.kind.id).best);
    }

    // Somebody who fishes a little every day, mostly by day, sometimes in the evening: four kinds within the first days, all twelve in two or three weeks.
    [Test] public void 鱼谱节奏_四种在头几天_全部在两三周()
    {
        var four = new List<int>(); var all = new List<int>();
        for (int seed = 1; seed <= 60; seed++)
        {
            var s = New(seed); var rng = new System.Random(seed); int d4 = 99, d12 = 99;
            for (int day = 1; day <= 60 && d12 == 99; day++)
            {
                s.day = day; Fishing.NewDay(s); int casts = 3 + rng.Next(4);
                for (int i = 0; i < casts; i++)
                {
                    s.clock = (rng.NextDouble() < .68 ? 7 + rng.Next(11) : 17 + rng.Next(6)) * 60; string place = rng.NextDouble() < .5 ? "home" : "expedition"; int a = ++s.fishingAttempts;
                    FishBook.Land(s, place, Fishing.Draw(s, place, a), a);
                }
                if (d4 == 99 && FishBook.Count(s) >= 4) d4 = day; if (FishBook.Count(s) == FishBook.All.Length) d12 = day;
            }
            four.Add(d4); all.Add(d12);
        }
        four.Sort(); all.Sort(); string say = $"四种 p50 第 {four[30]} 天 p90 第 {four[54]} 天；十二种 p50 第 {all[30]} 天 p90 第 {all[54]} 天"; Debug.Log("[Fish] " + say);
        Assert.That(four[30], Is.InRange(1, 3), say); Assert.LessOrEqual(four[54], 4, say); Assert.That(all[30], Is.InRange(9, 24), say); Assert.LessOrEqual(all[54], 45, say);
    }
}
