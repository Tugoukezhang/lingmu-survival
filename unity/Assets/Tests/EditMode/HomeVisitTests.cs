// 2026-12-25 (Claude): who comes to see the hero at home, when, and that every line for it exists.
using System.Collections.Generic;
using System.Linq;
using Lingmu.Rules;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class HomeVisitTests
{
    static GameState Known(int seed, int day) { var s = SaveRules.NewGameState(1, seed); s.day = day; s.clock = 7 * 60; Guide.Stats(s)["prologue"] = 1; return s; }

    [Test] public void 一个月来八九次_雨天不来_三个人轮流()
    {
        foreach (int seed in Enumerable.Range(1, 40).Select(i => i * 7919))
        {
            var s = Known(seed, 1); var came = Enumerable.Range(1, 30).Select(d => (d, who: HomeVisits.Due(s, d))).Where(v => v.who != null).ToList();
            Assert.That(came.Count, Is.InRange(7, 10), "seed " + seed);
            Assert.That(came[0].d, Is.InRange(3, 8)); if (Enumerable.Range(3, 3).Any(d => Weather.Of(s, d) != "rain")) Assert.LessOrEqual(came[0].d, 5, "seed " + seed);
            Assert.AreEqual("granny", came[0].who, "seed " + seed); for (int i = 1; i < came.Count; i++) Assert.AreNotEqual(came[i - 1].who, came[i].who);
            foreach (var (d, _) in came) Assert.AreNotEqual("rain", Weather.Of(s, d));
            Assert.AreEqual(3, came.Take(4).Select(v => v.who).Distinct().Count(), "seed " + seed);
        }
    }

    [Test] public void 没见过镇上的人不来_过了十一点回去_镇上见过就不在家园()
    {
        var s = Known(7919, 1); s.day = Enumerable.Range(1, 9).First(d => HomeVisits.Due(s, d) != null);
        Assert.AreEqual("granny", HomeVisits.Guest(s));
        s.clock = HomeVisits.Leaves; Assert.IsNull(HomeVisits.Guest(s)); s.clock = 7 * 60;
        HomeVisits.Over(s); Assert.IsNull(HomeVisits.Guest(s)); Guide.Stats(s).Remove("visit.over");
        Guide.Stats(s).Remove("prologue"); Assert.IsNull(HomeVisits.Guest(s));
    }

    [Test] public void 见面礼一次_背包满了进仓库()
    {
        var s = Known(7919, 1); s.day = Enumerable.Range(1, 9).First(d => HomeVisits.Due(s, d) != null);
        Assert.IsNull(HomeVisits.Receive(s, "ali"), "来的是铃奶奶");
        int soup = Inventory.CountOf(s.inventory, "item_soup"); var call = HomeVisits.Receive(s, "granny");
        Assert.AreEqual(soup + 1, Inventory.CountOf(s.inventory, "item_soup")); Assert.IsFalse(call.stored); StringAssert.Contains("汤", call.line);
        Assert.IsNull(HomeVisits.Receive(s, "granny"), "一天一次");
        var full = Known(7919, s.day); full.inventory = Enumerable.Range(0, Crafting.BagSlots(full)).Select(i => new ItemStack("item_wood", 99)).ToList();
        Assert.IsTrue(HomeVisits.Receive(full, "granny").stored); Assert.AreEqual(1, Inventory.CountOf(full.storage, "item_soup"));
    }

    [Test] public void 台词齐全_长短合适()
    {
        var d = JObject.Parse(Resources.Load<TextAsset>("Data/visits").text); var bad = new List<string>();
        void Lines(string path, int least, int most)
        {
            JToken t = d; foreach (var part in path.Split('.')) t = t?[part];
            if (!(t is JArray a) || a.Count < least) { bad.Add(path + " 缺"); return; }
            foreach (string line in a) if (line.Length > most || line.Replace("{pet}", "").IndexOfAny(new[] { '{', '}', '"' }) >= 0) bad.Add($"{path}: {line}");
        }
        foreach (var npc in new[] { "granny", "ali", "lumi" })
        {
            Lines("hello." + npc, 3, 17); Lines("bye." + npc, 2, 16); Lines("gift." + npc, 2, 18);
            foreach (var topic in new[] { "ripe", "field", "pets", "house", "plain" }) Lines($"see.{topic}.{npc}", 2, 26);
        }
        Assert.IsEmpty(bad, string.Join("\n", bad));
    }

    // Each visit remarks on something else that is really there.
    [Test] public void 说的是眼前的东西()
    {
        var s = Known(7919, 1); s.pets.Add(PetMath.CreateStarter("pup", 5, "pet-pup")); var said = new HashSet<string>();
        for (int day = 1; day <= 30; day++)
        {
            s.day = day; var who = HomeVisits.Due(s, day); if (who == null) continue;
            Farm.Of(s).plots["29,19"] = day % 2 == 0 ? new FarmPlot { tilled = true, crop = "carrot", days = 9 } : new FarmPlot { tilled = true, crop = "carrot", days = 0 };
            said.Add(HomeVisits.Receive(s, who).line);
        }
        Assert.GreaterOrEqual(said.Count, 6); Assert.IsFalse(said.Any(l => l.Contains("{pet}")));
    }
}
