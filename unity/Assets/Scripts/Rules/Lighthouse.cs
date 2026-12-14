// 12-05 (WP-3B): the tower keeps its place in the world save, even if the player leaves halfway through a repair.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Lingmu.Rules
{
    public static class Lighthouse
    {
        public const int RewardClover = 300;
        public const string RewardItem = "item_evo_light";
        public class StepText { public string title, ask, done; }
        public class Story { public string[] intro, boss_intro, boss_calm, epilogue; public StepText[] repair_steps; }
        static Story story;
        public static Story Text
        {
            get
            {
                if (story != null) return story;
                var asset = Resources.Load<TextAsset>("Data/lighthouse");
                if (!asset) throw new InvalidOperationException("Missing Resources/Data/lighthouse.json");
                return story = JsonConvert.DeserializeObject<Story>(asset.text);
            }
        }

        static readonly Progress.Cost[] costs =
        {
            new Progress.Cost { items = new Dictionary<string, int> { { "item_wood", 20 }, { "item_stone", 15 } } },
            new Progress.Cost { items = new Dictionary<string, int> { { "item_crystal", 5 }, { "item_cloth", 2 } } },
            new Progress.Cost { items = new Dictionary<string, int> { { "item_foxwick", 3 }, { "item_fish_roast", 2 } } },
        };

        // 12-13 (QX-S, save/flow): The save validator shares the actual repair limit. Also guard incomplete localized tables.
        internal static int StepCount => costs.Length;
        public static bool TryDeliver(GameState s, out string message)
        {
            var w = Progress.Of(s); int i = w.lighthouseStep; message = null;
            // 12-13 (QX-S, save/flow): A bad step must never index outside either table.
            if (!w.bridge || w.lighthouseLit || w.lighthouseBossDone || i < 0 || i >= costs.Length || i >= Text.repair_steps.Length) return false;
            var line = Text.repair_steps[i]; var cost = costs[i];
            var missing = Progress.MissingFor(s, cost);
            if (missing.Count > 0)
            {
                message = line.ask + "还缺" + string.Join("、", missing.Select(m => $"{m.name} ×{m.need - m.have}")) + "。";
                return false;
            }
            foreach (var item in cost.items) Inventory.RemoveItem(s.inventory, item.Key, item.Value);
            w.lighthouseStep++; w.lighthouseLit = w.lighthouseStep == costs.Length;
            message = line.done; return true;
        }

        public static bool CanStart(GameState s)
        {
            var w = Progress.Of(s);
            return w.bridge && w.lighthouseLit && !w.lighthouseBossDone && s.clock >= 19 * 60 && s.clock < GameTime.Bedtime;
        }

        public static bool Complete(GameState s, string result, out bool stone)
        {
            var w = Progress.Of(s); stone = false;
            if (result != "win" || !w.bridge || !w.lighthouseLit || w.lighthouseBossDone) return false;
            // 12-13 (QX-S, save/flow): Completion is the idempotency key. A full bag changes the destination, never the reward.
            w.lighthouseBossDone = true; s.clover += RewardClover;
            w.endingPhotoDay = s.day;
            stone = Inventory.AddItem(s.inventory, RewardItem, 1, Crafting.BagSlots(s));
            if (!stone) Inventory.AddItem(s.storage ??= new List<ItemStack>(), RewardItem, 1, int.MaxValue);
            return true;
        }
    }
}
