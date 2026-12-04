// 11-29 (WP-2B, gameplay plan): the trees and rocks round the home island can be worked, not only looked at. A tree takes
// three chops with the axe (1 + 1 + 2 wood), a rock two strikes with the pick (1 + 2 stone, now and then a fog crystal);
// what was felled stands again three days later. A small daily source of wood and stone next to the farm - the
// expedition stays the place for crystals and bigger hauls (a tree there gives 3 wood in one go). Not in the web rules.
using System;
using System.Collections.Generic;
using Lingmu.Core;

namespace Lingmu.Rules
{
    public class HomeWildState
    {
        public Dictionary<string, int> felled = new Dictionary<string, int>();   // key -> the day it stands again
        public Dictionary<string, int> hits = new Dictionary<string, int>();     // key -> chops so far today
        public int hitDay;
    }

    public static class HomeWild
    {
        public const int TreeHits = 3, RockHits = 2, RegrowDays = 3;
        public const double CrystalChance = .2;
        public static HomeWildState Of(GameState s) => s.homeWild ??= new HomeWildState();
        public static string Key(bool tree, int x, int y) => (tree ? "tree:" : "rock:") + x + "," + y;
        public static bool Standing(GameState s, string key) => s.homeWild == null || !s.homeWild.felled.TryGetValue(key, out var d) || d <= s.day;
        public static int HitsSoFar(GameState s, string key) { var w = Of(s); return w.hitDay == s.day && w.hits.TryGetValue(key, out var h) ? h : 0; }

        public class HitResult : Res { public Dictionary<string, int> gains = new Dictionary<string, int>(); public bool felled; public string tool; public int left; }
        public static HitResult Hit(GameState s, string key)
        {
            bool tree = key.StartsWith("tree:");
            if (!Standing(s, key)) return new HitResult { reason = "gone" };
            string tool = tree ? "item_axe" : "item_pickaxe";
            if (Inventory.CountOf(s.inventory, tool) == 0) return new HitResult { reason = "need-tool", tool = tool };
            var w = Of(s);
            if (w.hitDay != s.day) { w.hitDay = s.day; w.hits.Clear(); }
            int h = (w.hits.TryGetValue(key, out var v) ? v : 0) + 1, need = tree ? TreeHits : RockHits;
            bool last = h >= need;
            var r = new HitResult { tool = tool, felled = last };
            r.gains[tree ? "item_wood" : "item_stone"] = last ? 2 : 1;
            if (last && !tree)
            {
                int kh = 0; foreach (char ch in key) kh = unchecked(kh * 31 + ch);   // not string.GetHashCode: it differs between runtimes
                var rng = new Mulberry32((long)s.seed * 71 + (long)s.day * 4099 + (kh & 0x7fffffff) % 997);
                if (rng.Next() < CrystalChance) r.gains["item_crystal"] = 1;
            }
            // all or nothing: a full bag doesn't count the chop
            var trial = new List<ItemStack>();
            foreach (var it in s.inventory) trial.Add(new ItemStack { id = it.id, count = it.count });
            foreach (var kv in r.gains) if (!Inventory.AddItem(trial, kv.Key, kv.Value, Crafting.BagSlots(s))) return new HitResult { reason = "full", tool = tool };
            foreach (var kv in r.gains) Inventory.AddItem(s.inventory, kv.Key, kv.Value, Crafting.BagSlots(s));
            if (last) { w.hits.Remove(key); w.felled[key] = s.day + RegrowDays; }
            else w.hits[key] = h;
            r.left = need - h; r.ok = true;
            Guide.Bump(s, "homeChops");
            return r;
        }
    }
}
