// 2026-12-25 (Claude, owner: "第一章的游戏内容玩法"): the games we are measured against are loved for neighbours who come to you. On our home island nobody ever came.
// Now one of the three walks over the bridge every third morning or so, waits by the fire, says what they see and leaves something small. The walking is in
// Game/HomeArea.Visit.cs, the words in Resources/Data/visits.json. 建议
using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Lingmu.Rules
{
    public static class HomeVisits
    {
        public const int FirstDay = 3, Every = 3, Leaves = 11 * 60;       // minutes of the clock
        static readonly string[] Turn = { "granny", "ali", "lumi" };
        static JObject data;
        static JObject D => data ??= Resources.Load<TextAsset>("Data/visits") is { } t && t ? JObject.Parse(t.text) : new JObject();

        // One dry morning in every three days, and the three take turns. The first one is as early as it can be.
        public static string Due(GameState s, int day)
        {
            if (day < FirstDay) return null;
            int last = (day - FirstDay) / Every, turn = 0;
            for (int slot = 0; slot <= last; slot++)
            {
                int at = Morning(s, slot);
                if (slot == last) return at == day ? Turn[turn % Turn.Length] : null;
                if (at > 0) turn++;      // three wet days in a row cost nobody a turn
            }
            return null;
        }
        // The day of a slot somebody comes on; 0 when it rains all three days.
        static int Morning(GameState s, int slot)
        {
            int first = FirstDay + slot * Every, from = slot == 0 ? 0 : (int)(new Mulberry32((long)s.seed * 17 + slot * 911 + 3).Next() * Every);
            for (int i = 0; i < Every; i++) { int d = first + (from + i) % Every; if (Weather.Of(s, d) != "rain") return d; }
            return 0;
        }

        // Who is on the island now. Nobody before the town and its story have been met; and whoever has been seen in town today is not here as well.
        public static string Guest(GameState s) =>
            Guide.Stat(s, "prologue") > 0 && Guide.Stat(s, "visit.over") != s.day && s.clock >= GameTime.DayStart && s.clock < Leaves ? Due(s, s.day) : null;
        public static void Over(GameState s) => Guide.Stats(s)["visit.over"] = s.day;
        public static bool Received(GameState s) => Guide.Stat(s, "visit.day") == s.day;

        public static string Hello(GameState s, string npc) => Pick(s, "hello." + npc, "早呀！过来看看你。");
        public static string Bye(GameState s, string npc) => Pick(s, "bye." + npc, "我先回镇上啦。");

        static string Pick(GameState s, string path, string fallback)
        {
            JToken t = D; foreach (var part in path.Split('.')) t = t?[part];
            return t is JArray a && a.Count > 0 ? (string)a[(Guide.Stat(s, "visit.n") / Turn.Length + s.day) % a.Count] : fallback;
        }

        // What there is to see on this island; every visit something else.
        static string See(GameState s, string npc)
        {
            var there = new List<string>(); var plots = Farm.Of(s).plots.Values.Where(p => p.crop != null).ToList();
            if (plots.Any(p => GameData.Crops.TryGetValue(p.crop, out var c) && p.days >= c.days)) there.Add("ripe"); else if (plots.Count > 0) there.Add("field");
            if (s.pets.Count > 1) there.Add("pets");
            if (House.Of(s).items.Count > 0) there.Add("house");
            if (there.Count == 0) there.Add("plain");
            return Pick(s, $"see.{there[Guide.Stat(s, "visit.n") % there.Count]}.{npc}", "你这儿收拾得真好。");
        }

        static (string id, int n)[] Present(GameState s, string npc)
        {
            var lead = s.party.Count > 0 ? s.Pet(s.party[0]) : s.pets.FirstOrDefault();
            return npc switch
            {
                "granny" => new[] { ("item_soup", 1) },
                "ali" => new[] { ("item_wood", 4), ("item_stone", 2) },
                _ => new[] { (lead != null && GameData.Item("item_treat_" + GameData.Species(lead.species).element) != null ? "item_treat_" + GameData.Species(lead.species).element : "item_berry", 1) }
            };
        }

        public class Call { public string line; public bool stored; public (string id, int n)[] items; }
        // The first talk of a visit; null when nobody is visiting or it has been said.
        public static Call Receive(GameState s, string npc)
        {
            if (Received(s) || Guest(s) != npc) return null;
            var lead = s.party.Count > 0 ? s.Pet(s.party[0]) : s.pets.FirstOrDefault();
            var call = new Call { items = Present(s, npc), line = (See(s, npc) + Pick(s, "gift." + npc, "这个给你。")).Replace("{pet}", lead == null ? "小伙伴" : PetMath.DisplayName(lead)) };
            foreach (var (id, n) in call.items)
                if (!Inventory.AddItem(s.inventory, id, n, Crafting.BagSlots(s))) { Inventory.AddItem(s.storage ??= new List<ItemStack>(), id, n, int.MaxValue); call.stored = true; }
            Guide.Stats(s)["visit.day"] = s.day; Guide.Bump(s, "visit.n");
            return call;
        }
    }
}
