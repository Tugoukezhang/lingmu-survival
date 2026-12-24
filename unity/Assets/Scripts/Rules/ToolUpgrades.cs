// 11-29 (WP-2B, gameplay plan): Ali's workbench upgrades the hoe and the watering can to copper. A copper tool works a row
// of three plots at once (the one in front and its two neighbours across the hero's facing), so a bigger farm stops being
// a chore. The tools stay the same items (the web item list and loot stay untouched); the upgrade is a flag in the save.
using System.Collections.Generic;

namespace Lingmu.Rules
{
    public static class ToolUpgrades
    {
        public class Up { public string id, tool, name, about; public Progress.Cost cost; }
        public static readonly Up[] All =
        {
            new Up { id = "hoe", tool = "item_hoe", name = "铜锄头", about = "一次开垦、播种一排 3 格",
                cost = new Progress.Cost { clover = 150, items = new Dictionary<string, int> { { "item_stone", 12 }, { "item_crystal", 2 } } } },
            new Up { id = "can", tool = "item_can", name = "铜水壶", about = "一次浇一排 3 格",
                cost = new Progress.Cost { clover = 150, items = new Dictionary<string, int> { { "item_stone", 8 }, { "item_crystal", 2 }, { "item_cloth", 1 } } } },
        };
        public static Up Find(string id) => System.Array.Find(All, u => u.id == id);
        public static bool Has(GameState s, string id) => s.toolUps != null && s.toolUps.Contains(id);

        public static Progress.BuildResult Buy(GameState s, string id)
        {
            var up = Find(id);
            if (up == null) return new Progress.BuildResult { reason = "unknown" };
            if (Has(s, id)) return new Progress.BuildResult { reason = "done" };
            if (Inventory.CountOf(s.inventory, up.tool) == 0) return new Progress.BuildResult { reason = "no-tool" };
            var missing = Progress.MissingFor(s, up.cost);
            if (missing.Count > 0) return new Progress.BuildResult { reason = "missing", missing = missing };
            s.clover -= up.cost.clover;
            foreach (var kv in up.cost.items) Inventory.RemoveItem(s.inventory, kv.Key, kv.Value);
            s.toolUps ??= new List<string>();
            s.toolUps.Add(id);
            return new Progress.BuildResult { ok = true };
        }
    }
}
