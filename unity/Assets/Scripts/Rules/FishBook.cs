// 2026-12-25 (Claude, owner: "玩法和数值也需要优化"): sixteen casts a day brought up the same grey fish, now and then a gold one. Now the water has twelve kinds. Each keeps
// its own shore, hours and weather, has a length, and is drawn into the fish album when it is met for the first time. What lands in the bag is as before (a fish or a gold
// fish), so recipes, errands and prices stay as they are; the album pays once a kind and at four, eight and twelve kinds. 建议
using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Core;

namespace Lingmu.Rules
{
    public class FishNote { public int n, best, day; }                  // caught so far, the longest in millimetres, the day of the first one

    public static class FishBook
    {
        public class Kind
        {
            public string id, name, place, sky, about;                  // place: home, expedition, null = both; sky: rain, dry, null = any
            public int from, to = 24, small, big;                       // hours of the clock (from > to: over midnight), length in millimetres
            public bool rare; public double weight = 1;
        }

        // 云海 = the sea of clouds under the pier at home, 池塘 = the ponds of the expedition islands
        public static readonly Kind[] All =
        {
            new Kind { id = "fish_cloud", name = "云团鳅", place = "home", small = 80, big = 190, about = "圆得像刚出笼的馒头。游起来总比别人慢半拍，也不着急。" },
            new Kind { id = "fish_kite", name = "纸鸢鱼", place = "home", from = 8, to = 17, sky = "dry", small = 240, big = 620, weight = 1.1, about = "尾巴上系着两个蝴蝶结。有风的时候，它连力气都省了。" },
            new Kind { id = "fish_dusk", name = "晚霞鲷", place = "home", from = 16, to = 20, small = 200, big = 460, weight = 1.5, about = "傍晚的颜色蹭到身上，洗了三天都没掉。" },
            new Kind { id = "fish_rain", name = "雨帘鱼", place = "home", sky = "rain", small = 150, big = 330, weight = 1.7, about = "别的鱼躲雨，它专门搬过来听。" },
            new Kind { id = "fish_lantern", name = "提灯鮟", place = "home", from = 19, to = 6, small = 110, big = 280, weight = 1.4, about = "自己给自己照路。你要是迷路了，它也愿意等等你。" },
            new Kind { id = "fish_pebble", name = "鹅卵鲫", place = "expedition", small = 90, big = 240, about = "趴着不动的时候，连小虾都把它当石头坐。" },
            new Kind { id = "fish_moss", name = "苔背鲶", place = "expedition", from = 5, to = 11, small = 300, big = 720, weight = 1.2, about = "背上长了一小片苔，还开了一朵花。它走到哪儿，春天就到哪儿。" },
            new Kind { id = "fish_bubble", name = "泡泡鱼", place = "expedition", from = 10, to = 17, sky = "dry", small = 50, big = 140, weight = 1.1, about = "一紧张就吐泡泡。看见你，它吐了两个。" },
            new Kind { id = "fish_star", name = "星点鳟", place = "expedition", from = 17, to = 24, small = 180, big = 420, weight = 1.4, about = "白天和别的鱼没两样。天一黑，就把星星穿在身上。" },
            new Kind { id = "fish_mint", name = "薄荷虾虎", place = "expedition", sky = "rain", small = 45, big = 120, weight = 1.7, about = "闻起来凉凉的。奶奶说可以泡茶，它听完就游走了。" },
            new Kind { id = "fish_moon", name = "月牙鱼", place = "expedition", from = 20, to = 6, small = 200, big = 390, weight = 1.2, about = "弯弯的，像从天上掉下来，忘了回去。" },
            new Kind { id = "item_fish_gold", name = "金鳞鱼", rare = true, small = 300, big = 560, about = "一身鳞片都在发亮。铃奶奶说，遇见它的那天宜出门。" },
        };
        public static Kind Of(string id) => Array.Find(All, k => k.id == id);

        public const int FirstClover = 12;
        public class Mark { public int kinds, clover; public (string id, int n)[] items; }
        public static readonly Mark[] Marks =
        {
            new Mark { kinds = 4, clover = 40, items = new[] { ("item_seed_strawberry", 3) } },
            new Mark { kinds = 8, clover = 80, items = new[] { ("item_net_vine", 2) } },
            new Mark { kinds = 12, clover = 240, items = new[] { ("item_crystal", 4) } },
        };

        public static FishNote Note(GameState s, string id) => s.fishBook != null && s.fishBook.TryGetValue(id, out var n) ? n : null;
        public static int Count(GameState s) => s.fishBook == null ? 0 : All.Count(k => s.fishBook.ContainsKey(k.id));
        public static Mark Next(GameState s) { int have = Count(s); return Array.Find(Marks, m => m.kinds > have); }

        public static bool InHours(Kind k, int hour) => k.from == 0 && k.to == 24 || (k.from < k.to ? hour >= k.from && hour < k.to : hour >= k.from || hour < k.to);
        public static bool Bites(GameState s, Kind k, string place) => (k.place == null || k.place == place) && InHours(k, s.clock / 60 % 24)
            && (k.sky == null || (k.sky == "rain") == (Weather.Of(s, s.day) == "rain"));

        // Where and when, in the words of a note on the page.
        public static string Where(Kind k) => k.place switch { "home" => "家园云海", "expedition" => "远征岛池塘", _ => "哪儿都有" };
        public static string When(Kind k) => (k.from, k.to) switch { (0, 24) => "全天", (5, 11) => "清晨", (8, 17) or (10, 17) => "白天", (16, 20) => "傍晚", (17, 24) => "入夜", _ => "夜里" };
        public static string Sky(Kind k) => k.sky switch { "rain" => "下雨天", "dry" => "不下雨", _ => null };
        public static string Length(int mm) => $"{mm / 10f:0.0} 厘米";

        static Mulberry32 Stream(GameState s, int attempt) => new Mulberry32((long)s.seed * 31 + (long)s.day * 1000003 + (long)attempt * 7919 + 809);

        // What this cast will bring, told by the save alone: a reload brings the same fish. Kinds still missing from the album come twice as often.
        public static (Kind kind, int length) Ask(GameState s, string place, bool gold, int attempt)
        {
            var rng = Stream(s, attempt); var pool = All.Where(k => k.rare == gold && Bites(s, k, place)).ToList();
            double Weight(Kind k) => k.weight * (Note(s, k.id) == null ? 2 : 1);
            double roll = rng.Next() * pool.Sum(Weight); var kind = pool[pool.Count - 1];
            foreach (var k in pool) { roll -= Weight(k); if (roll < 0) { kind = k; break; } }
            double u = (rng.Next() + rng.Next() + rng.Next()) / 3;      // most are of middling size
            return (kind, kind.small + (int)((kind.big - kind.small) * u));
        }

        public class Landed { public Kind kind; public int length, clover; public bool first, record, stored; public Mark mark; }

        // Called once for a fish that is in the bag. Null for a bottle.
        public static Landed Land(GameState s, string place, string item, int attempt)
        {
            if (item != "item_fish" && item != "item_fish_gold") return null;
            var (kind, length) = Ask(s, place, item == "item_fish_gold", attempt);
            var book = s.fishBook ??= new Dictionary<string, FishNote>(); var note = Note(s, kind.id);
            var r = new Landed { kind = kind, length = length, first = note == null, record = note != null && length > note.best };
            if (note == null) book[kind.id] = note = new FishNote { day = s.day };
            note.n++; note.best = Math.Max(note.best, length);
            if (!r.first) return r;
            r.clover = FirstClover; int have = Count(s); r.mark = Array.Find(Marks, m => m.kinds == have);
            if (r.mark != null)
            {
                r.clover += r.mark.clover;
                foreach (var (id, n) in r.mark.items)
                    if (!Inventory.AddItem(s.inventory, id, n, Crafting.BagSlots(s))) { Inventory.AddItem(s.storage ??= new List<ItemStack>(), id, n, int.MaxValue); r.stored = true; }
            }
            s.clover += r.clover;
            return r;
        }
    }
}
