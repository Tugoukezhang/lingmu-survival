// 12-05 (WP-3C): casts use the save's own sequence so changing islands or reloading cannot reroll a catch.
using System.Collections.Generic;
using Lingmu.Core;

namespace Lingmu.Rules
{
    public static class Fishing
    {
        const int DailyLimit = 8;
        public const float ReelWindow = .7f;
        const string BottleNote = "瓶子里有张纸条：「愿你今天也被风温柔对待。」";

        public static void NewDay(GameState s)
        {
            if (s.fishingDay == s.day) return;
            s.fishingDay = s.day;
            s.homeCatches = s.expeditionCatches = s.fishingAttempts = 0;
        }

        public static string Blocked(GameState s, string place)
        {
            if (place != "home" && place != "expedition") return "这里不能钓鱼";
            if (Inventory.CountOf(s.inventory, "item_rod") == 0)
                return s.storage != null && Inventory.CountOf(s.storage, "item_rod") > 0
                    ? "先从家园仓库取出钓竿" : "打开「制作」，随身做一根钓竿";
            NewDay(s);
            return (place == "home" ? s.homeCatches : s.expeditionCatches) >= DailyLimit ? "今天鱼都不上钩了，睡一觉再来" : null;
        }

        static Mulberry32 Stream(GameState s, int count, int salt) => new Mulberry32((long)s.seed * 31 + (long)s.day * 1000003 + (long)count * 7919 + salt);

        // 12-05 (WP-3C): a quick bite must not tell the player what is on the hook.
        public static float BiteDelay(GameState s, int attempt) => (float)(1.2 + 2.3 * Stream(s, attempt, 317).Next());

        // 12-25 (Claude): what hangs on this cast, told by the save alone. The shadow under the float knows it before the player does.
        public static string Draw(GameState s, string place, int attempt)
        {
            bool home = place == "home"; double roll = Stream(s, attempt, home ? 401 : 503).Next();
            return roll < (home ? .75 : .70) ? "item_fish" : roll < (home ? .90 : .80) ? "item_bottle" : "item_fish_gold";
        }

        public static (string item, string error) Catch(GameState s, string place, int attempt)
        {
            string error = Blocked(s, place);
            if (error != null) return (null, error);
            bool home = place == "home"; string item = Draw(s, place, attempt);
            if (!Inventory.AddItem(s.inventory, item, 1, Crafting.BagSlots(s))) return (null, "背包满了");
            if (home) s.homeCatches++; else s.expeditionCatches++;
            Guide.Bump(s, "fish");
            return (item, null);
        }

        public static (int clover, string message) OpenBottle(GameState s, IReadOnlyList<string> messages = null)
        {
            if (!Inventory.RemoveItem(s.inventory, "item_bottle")) return (0, null);
            var rng = Stream(s, ++s.bottlesOpened, 607);
            int clover = 10 + (int)(rng.Next() * 16);
            s.clover += clover;
            string note = messages != null && messages.Count > 0 ? messages[(int)(rng.Next() * messages.Count)] : null;
            return (clover, string.IsNullOrWhiteSpace(note) ? BottleNote : note);
        }
    }
}
