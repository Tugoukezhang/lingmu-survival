// 12-05 (WP-3C): the mailbox and the next morning read the same forecast from the save seed.
using System.Collections.Generic;
using System.Linq;
using Lingmu.Core;

namespace Lingmu.Rules
{
    public static class Weather
    {
        public static string Of(GameState s, int day)
        {
            if (day <= 2) return "sunny";
            double roll = new Mulberry32((long)s.seed * 31 + (long)day * 1000003 + 701).Next();
            return roll < .25 ? "rain" : roll < .55 ? "cloudy" : "sunny";
        }

        public static void AfterSettlement(GameState s, SettlementReport report)
        {
            if (Of(s, s.day) != "rain") return;
            // 12-05 (WP-3C): rain arrives after overnight growth and gives no player watering credit.
            if (s.farm != null)
                foreach (var p in s.farm.plots.Values)
                    if (p.crop != null && !p.watered && !Farm.Ripe(p)) p.watered = true;
            report.lines.Add("下雨了：田里的作物都喝饱了水");
        }
    }

    public static class Mailbox
    {
        // 12-13 (QX-N, numbers/story): Event mail stays due until read, even when the ordinary forecast was opened earlier.
        public class Letter
        {
            public string from, text, gift, trigger;
            public bool beforeLight, beforeBridge;
            public int minDay, n = 1;
        }
        static bool Due(GameState s, string trigger)
        {
            if (Guide.Stat(s, "mail." + trigger) != 0) return false;
            if (trigger == "first_return") return Guide.Stat(s, "returns") > 0 && s.world?.lighthouseLit != true && s.world?.lighthouseBossDone != true;
            return (trigger == "after_boss_next_morning" || trigger == "after_boss_day1") &&
                s.world?.lighthouseBossDone == true && s.world.endingPhotoDay > 0 && s.day > s.world.endingPhotoDay;
        }

        // Something in the box that has not been read (the flag on it stands up).
        public static bool Waiting(GameState s, IReadOnlyList<Letter> letters) =>
            s.lastMailDay != s.day || letters?.Any(l => l?.trigger != null && l.minDay <= s.day && Due(s, l.trigger)) == true;

        public static string Read(GameState s, IReadOnlyList<Letter> letters)
        {
            // 12-13 (QX-N, numbers/story): Event rows never enter the random draw. Allow both next-morning senders on one visit.
            var eligible = letters?.Where(l => l != null && l.minDay <= s.day && !string.IsNullOrWhiteSpace(l.text)
                && (!l.beforeLight || (s.world?.lighthouseLit != true && s.world?.lighthouseBossDone != true))
                && (!l.beforeBridge || s.world?.bridge != true)).ToList() ?? new List<Letter>();
            var inbox = eligible.Where(l => l.trigger != null && Due(s, l.trigger)).ToList();
            if (s.lastMailDay == s.day && inbox.Count == 0) return null;
            s.lastMailDay = s.day;
            string forecast = Weather.Of(s, s.day + 1) switch { "rain" => "有雨", "cloudy" => "多云", _ => "晴" };
            string message = "明天：" + forecast;
            // 12-13 (QX-N, numbers/story): Use the existing gift queue, including when all bag slots are occupied.
            eligible.RemoveAll(l => l.trigger != null);
            if (inbox.Count == 0 && eligible.Count > 0)
            {
                var rng = new Mulberry32((long)s.seed * 31 + (long)s.day * 1000003 + 809);
                // 12-13 (QX-N, numbers/story): Ordinary mail shares the same parcel queue as story letters.
                inbox.Add(eligible[(int)(rng.Next() * eligible.Count)]);
            }
            foreach (var letter in inbox)
            {
                if (letter.trigger != null)
                {
                    if (!Due(s, letter.trigger)) continue;
                    Guide.Bump(s, "mail." + letter.trigger);
                }
                string sender = letter.from != null && GameData.Npcs.TryGetValue(letter.from, out var npc) ? npc.name + "：" :
                    letter.from == "innkeeper" ? "旅店老板娘：" : "";
                message += "\n" + sender + letter.text;
                if (letter.gift != null && letter.n > 0 && GameData.Item(letter.gift) != null)
                {
                    s.mailGifts ??= new List<ItemStack>();
                    Inventory.AddItem(s.mailGifts, letter.gift, letter.n, int.MaxValue);
                }
            }
            // 12-05 (WP-3C): a new day's letter can arrive while yesterday's parcel still needs a slot.
            if (s.mailGifts != null)
            {
                int slots = Crafting.BagSlots(s);
                foreach (var gift in s.mailGifts.ToArray())
                {
                    if (!Inventory.AddItem(s.inventory, gift.id, gift.count, slots)) continue;
                    message += $"\n收到{GameData.Item(gift.id).name} ×{gift.count}";
                    s.mailGifts.Remove(gift);
                }
                if (s.mailGifts.Count > 0) message += "\n背包满了，礼物先放在信箱里，明天再来。";
            }
            return message;
        }
    }
}
