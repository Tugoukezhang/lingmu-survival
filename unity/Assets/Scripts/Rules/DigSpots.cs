using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Core;

namespace Lingmu.Rules
{
    public static class DigSpots
    {
        static Mulberry32 Stream(GameState s, long salt) =>
            new Mulberry32((long)s.seed * 31 + (long)s.day * 1000003 + salt);

        // Draw without replacement. Eligibility comes from the home map, never its random stream.
        public static IReadOnlyList<int> ForDay(GameState s, int cols, int rows, Func<int, int, bool> free)
        {
            if (s.digSpotsDay == s.day && s.digTiles != null) return s.digTiles;
            var rng = Stream(s, 11003);
            int count = 2 + (int)(2 * rng.Next());
            var pool = Enumerable.Range(0, cols * rows).ToArray();
            var remaining = new List<int>(count);
            for (int n = pool.Length; n > 0 && remaining.Count < count; n--)
            {
                int i = (int)(n * rng.Next()), tile = pool[i];
                pool[i] = pool[n - 1];
                if (free(tile % cols, tile / cols)) remaining.Add(tile);
            }
            s.digSpotsDay = s.day;
            return s.digTiles = remaining;
        }

        public static (ItemStack reward, string reason) Dig(GameState s, int day, int tile)
        {
            if (day != s.day || s.digSpotsDay != day || s.digTiles == null || !s.digTiles.Contains(tile)) return (null, "gone");
            if (Inventory.CountOf(s.inventory, "item_hoe") == 0) return (null, "no-hoe");
            var rng = Stream(s, 22003L + tile * 7919L);
            double roll = rng.Next();
            string id;
            if (roll < .5)
            {
                var crops = GameData.CropIds;
                id = GameData.Crops[crops[(int)(rng.Next() * crops.Count)]].seed;
            }
            else id = roll < .9 ? "item_berry" : "item_bottle";
            int count = id == "item_berry" ? 2 : 1;
            if (!Inventory.AddItem(s.inventory, id, count, Crafting.BagSlots(s))) return (null, "full");
            s.digTiles.Remove(tile);
            return (new ItemStack(id, count), null);
        }
    }
}
