// New-player guide, one-time tips and daily tasks (systems/guide.js, systems/daily.js; T42, T44).
// Progress counters live in state.flags.stats and are bumped by the systems themselves.
using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Core;

namespace Lingmu.Rules
{
    // shared result shape: ok, or a reason code the UI turns into text
    public class Res
    {
        public bool ok; public string reason;
        public static Res Ok() => new Res { ok = true };
        public static Res No(string reason) => new Res { reason = reason };
    }

    public static class Guide
    {
        // area + place: where the goal is done, for the arrow (Goals.cs); no area = done in a panel (`panel` opens via 「看看」)
        // 12-25 (Claude, owner: "玩法和数值也需要优化"): gift + clover: what the player gets for the step, something the next one asks for. 建议
        public class Goal { public string id, text, stat, altStat, area, place, panel; public int n, altN; public Func<GameState, bool> check; public int clover; public (string id, int n)[] gift; }

        // day 1 (docs/20, GPT review 11-21): catch first wild pet, gather, craft axe, come home, sleep;
        // day 2+: farm basics, care, storage/shipping, town shopping, and decorating the cottage.
        public static readonly Goal[] Goals =
        {
            new Goal { id = "depart", text = "去飞艇码头，坐飞艇出发", check = s => s.player.area == "expedition" || Stat(s, "trips") > 0, area = "home", place = "dock", gift = new[] { ("item_net_grass", 2) } },
            new Goal { id = "catch", text = "从背后靠近野生宠物，按「扔网」抓一只（首网必中）", stat = "catches", n = 1, area = "expedition", place = "wild", clover = 20 },
            new Goal { id = "gather", text = "采集 3 次：靠近树、石头或草丛按互动", stat = "gather", n = 3, area = "expedition", place = "gather", gift = new[] { ("item_wood", 2), ("item_stone", 2) } },
            // 12-13 (QX-S, save/flow): An early crafted axe can already be in storage.
            new Goal { id = "axe", text = "点右上「制作」，做一把石斧（砍树一次得 3 木材）", check = s => Inventory.CountOf(s.inventory, "item_axe") > 0 || s.storage?.Any(it => it.id == "item_axe") == true, panel = "craft", clover = 10 },
            new Goal { id = "return", text = "20 点会起雾，天黑前坐飞艇回家", stat = "returns", n = 1, altStat = "campSleeps", altN = 1, area = "expedition", place = "airship", gift = new[] { ("item_fish_roast", 1) } },
            // 12-13 (QX-S, save/flow): A camp night satisfies both the safe return and sleep goals.
            new Goal { id = "sleep", text = "回帐篷睡觉。明早照料农田再去小镇", stat = "sleeps", n = 1, altStat = "campSleeps", altN = 1, area = "home", place = "tent", clover = 15 },
            new Goal { id = "till", text = "站在农田上按互动，用锄头开垦一块地", check = s => Farm.Of(s).plots.Values.Any(p => p.tilled) || Stat(s, "plant") > 0, area = "home", place = "plot:till", gift = new[] { ("item_seed_carrot", 3) } },
            new Goal { id = "plant", text = "在开垦好的农田播下种子", check = s => Stat(s, "plant") > 0 || Farm.Of(s).plots.Values.Any(p => p.crop != null), area = "home", place = "plot:plant", clover = 10 },
            new Goal { id = "water", text = "给作物浇水（每天浇一次才会长）", check = s => Stat(s, "water") > 0 || Farm.Of(s).plots.Values.Any(p => p.watered), area = "home", place = "plot:water", gift = new[] { ("item_berry", 3) } },
            new Goal { id = "care_pet", text = "点右上「伙伴」喂喂或摸摸伙伴（好感 + 成长）", check = s => Stat(s, "feed") > 0 || Stat(s, "pet") > 0, panel = "pets", clover = 15 },
            // 12-13 (QX-S, save/flow): Retain early actions even after taking goods back. Welcome furniture is not player work.
            // 12-13 (QX-N, numbers/story): Automatically banked shards don't teach a player how to deposit items.
            new Goal { id = "storage", text = "去「仓库」存一件材料，省出背包空位", check = s => Stat(s, "deposit") > 0 || s.storage?.Any(it => !it.id.StartsWith("item_evo_shard_")) == true, area = "home", place = "storage", panel = "storage", clover = 10 },
            new Goal { id = "ship", text = "去「出货箱」放入浆果或材料，明早换四叶草", check = s => Stat(s, "consigned") > 0 || Stat(s, "shipped") > 0 || Stat(s, "shippedValue") > 0 || Farm.Of(s).shipping.Count > 0, area = "home", place = "ship", panel = "ship", clover = 10 },
            new Goal { id = "buy_book", text = "去风铃小镇或点「看看」，在杂货铺买本技能书", check = s => Stat(s, "buyBook") > 0 || Stat(s, "learn") > 0 || s.inventory.Any(st => GameData.Item(st.id)?.book != null) || (s.storage != null && s.storage.Any(st => GameData.Item(st.id)?.book != null)), panel = "shop", clover = 20 },
            new Goal { id = "decorate", text = "进小屋点「布置板」，摆出第一件家具", check = s => Stat(s, "decorate") > 0, area = "house", place = "decorate", panel = "decorate", clover = 40, gift = new[] { ("item_furn_plant", 1) } },
        };

        public static Dictionary<string, int> Stats(GameState s) => s.flags.stats ??= new Dictionary<string, int>();
        public static int Stat(GameState s, string key) => Stats(s).TryGetValue(key, out var v) ? v : 0;
        // 12-13 (QX-N, numbers/story): FieldCatch signals a successful back throw immediately before DexCatch supplies its species.
        public static void Bump(GameState s, string key, int n = 1)
        {
            var st = Stats(s); st[key] = (st.TryGetValue(key, out var v) ? v : 0) + n;
            if (key == "backCatches" && n > 0) st["pendingBackCatch"] = 1;
        }

        public static GuideState State(GameState s) => s.flags.guide ??= new GuideState { step = 0, @base = new Dictionary<string, int>(Stats(s)), off = false };

        // 12-13 (QX-S, save/flow): The HUD, goal sheet and completion use the same lifetime totals, independent of step entry.
        public static Goal Current(GameState s) => State(s).off || Done(s) ? null : Goals[State(s).step];
        public static int Progress(GameState s, Goal goal)
        {
            if (goal.check != null) return goal.check(s) ? 1 : 0;
            if (goal.altStat != null && Stat(s, goal.altStat) >= goal.altN) return goal.n;
            return Math.Max(0, Math.Min(goal.n, Stat(s, goal.stat)));
        }

        // 12-13 (QX-S, save/flow): Advance every already-satisfied step while keeping the original first-completion return value.
        public static Goal Check(GameState s) => Check(s, out _);
        public static Goal Check(GameState s, out Given given)
        {
            var g = State(s);
            Goal first = null; given = new Given();
            while (Current(s) is Goal goal && Progress(s, goal) >= (goal.check != null ? 1 : goal.n))
            {
                first ??= goal;
                g.step++;
                Give(s, goal, given);
            }
            return first;
        }

        // 12-25 (Claude): the first hour had fourteen lessons and not one present: a line of text, then the next order. Small useful things, 150 clover and a pot plant in all,
        // paid once; steps that a save has already behind it pay nothing. A full bag sends them to the storage at home. 建议
        public class Given { public int clover; public bool stored; public readonly List<(string id, int n)> items = new List<(string, int)>(); }
        static void Give(GameState s, Goal goal, Given given)
        {
            s.clover += goal.clover; given.clover += goal.clover;
            foreach (var (id, n) in goal.gift ?? Array.Empty<(string, int)>())
            {
                if (!Inventory.AddItem(s.inventory, id, n, Crafting.BagSlots(s))) { Inventory.AddItem(s.storage ??= new List<ItemStack>(), id, n, int.MaxValue); given.stored = true; }
                given.items.Add((id, n));
            }
        }
        public static string GiftText(int clover, IEnumerable<(string id, int n)> items) => string.Join("、",
            (items ?? Array.Empty<(string, int)>()).Select(x => $"{GameData.Item(x.id).name} +{x.n}").Concat(clover > 0 ? new[] { $"四叶草 +{clover}" } : Array.Empty<string>()));

        // 12-13 (QX-S, save/flow): Chapter completion retires even a stale or previously disabled tutorial.
        public static bool Done(GameState s) => s.world?.lighthouseBossDone == true || State(s).step >= Goals.Length;
        public static void SetOff(GameState s, bool off) => State(s).off = off;

        // 建议：采用「起雾了 · 营火边更安心」。备选「夜雾渐起 · 火光正暖」「雾落岛上 · 营火伴你」。
        public const string FogTip = "起雾了 · 营火边更安心";
        public class Tip { public string id, text; public Func<GameState, bool> when; }
        public static readonly Tip[] Tips =
        {
            new Tip { id = "night", when = s => s.player.area == "expedition" && (s.clock >= 20 * 60 || s.clock < 6 * 60), text = FogTip },
            new Tip { id = "hungry", when = s => s.player.hunger <= 30, text = "肚子饿了：打开背包，点食物再点「使用」就能吃。" },
            new Tip { id = "lowhp", when = s => s.player.area == "expedition" && s.player.hp <= 40, text = "生命不多了：吃烤鱼、蔬菜汤回血，倒下会掉背包物品" },
        };

        // the tip text the first time its condition is true, otherwise null
        public static string NextTip(GameState s)
        {
            var seen = s.flags.tips ??= new Dictionary<string, bool>();
            var tip = Tips.FirstOrDefault(t => !(seen.TryGetValue(t.id, out var v) && v) && t.when(s));
            if (tip == null) return null;
            seen[tip.id] = true;
            return tip.text;
        }
    }

    public static class Daily
    {
        public const int TaskReward = 20, AllBonus = 30;      // on the first day
        // 12-25 (Claude, owner: "玩法和数值也需要优化"): the shops ask more every week, but a finished task paid twenty to the end. From the fifth day on it is one clover
        // more a day, three for the bonus, until the twelfth: 28 and 54. 建议
        static int Later(GameState s) => Math.Min(8, Math.Max(0, s.day - 4));
        public static int Reward(GameState s) => TaskReward + Later(s);
        public static int Bonus(GameState s) => AllBonus + 3 * Later(s);
        // Every third day the last card belongs to the water. The draw itself stays as it was. 建议
        public static bool FishDay(int day) => day >= 4 && day % 3 == 1;
        static readonly PoolTask Fish = new PoolTask { id = "fish", stat = "fish", n = 2, text = "在水边钓上 2 样东西", minDay = 4 };
        public class PoolTask { public string id, stat, text; public int n, minDay; }
        public static readonly PoolTask[] Pool =
        {
            new PoolTask { id = "water", stat = "water", n = 4, text = "给作物浇水 4 次", minDay = 1 },
            new PoolTask { id = "feed", stat = "feed", n = 2, text = "喂食 2 只不同的伙伴", minDay = 1 },
            new PoolTask { id = "pet", stat = "pet", n = 3, text = "摸摸 3 只不同的伙伴", minDay = 1 },
            new PoolTask { id = "gather", stat = "gather", n = 6, text = "在远征岛采集 6 次", minDay = 1 },
            new PoolTask { id = "plant", stat = "plant", n = 3, text = "在农田播种 3 次", minDay = 1 },
            new PoolTask { id = "craft", stat = "craft", n = 1, text = "制作 1 件东西", minDay = 1 },
            new PoolTask { id = "wins", stat = "wins", n = 1, text = "打赢 1 场宠物对战", minDay = 2 },
            new PoolTask { id = "chests", stat = "chests", n = 1, text = "打开 1 个宝箱", minDay = 2 },
            // 12-13 (QX-S, save/flow): Name both sales channels, and make the box payout time clear in the existing label.
            new PoolTask { id = "shipped", stat = "shipped", n = 60, text = ShippingText, minDay = 2 },
            new PoolTask { id = "harvest", stat = "harvest", n = 2, text = "收获作物 2 次", minDay = 4 },
            new PoolTask { id = "catches", stat = "catches", n = 1, text = "抓到 1 只宠物", minDay = 3 },
            new PoolTask { id = "talk", stat = "talk", n = 2, text = "和小镇居民聊天 2 次", minDay = 2 },
        };

        // 12-13 (QX-S, save/flow): Reuse this text on unfinished legacy cards that still mention deposits.
        internal const string ShippingText = "合售 60（果蔬筐即付，出货箱夜结）";
        public static DailyState Ensure(GameState s)
        {
            if (s.daily != null && s.daily.day == s.day) return s.daily;
            var rng = new Mulberry32((long)s.seed * 31 + (long)s.day * 7877 + 5);
            var pool = Pool.Where(t => t.minDay <= s.day).ToList();
            var tasks = new List<DailyTask>();
            while (tasks.Count < 3 && pool.Count > 0)
            {
                int i = (int)Math.Floor(rng.Next() * pool.Count);
                var t = pool[i]; pool.RemoveAt(i);
                // A pet can only eat or be petted once each day. Freeze the target when the card is drawn.
                int n = t.n;
                string text = t.text;
                if ((t.id is "feed" or "pet") && s.pets.Count < n)
                {
                    n = Math.Max(1, s.pets.Count);
                    text = (t.id == "feed" ? "喂食" : "摸摸") + (n == 1 ? " 1 只伙伴" : $" {n} 只不同的伙伴");
                }
                tasks.Add(new DailyTask { id = t.id, stat = t.stat, n = n, text = text, done = false });
            }
            if (FishDay(s.day) && tasks.Count == 3) tasks[2] = new DailyTask { id = Fish.id, stat = Fish.stat, n = Fish.n, text = Fish.text, done = false };
            return s.daily = new DailyState { day = s.day, tasks = tasks, @base = new Dictionary<string, int>(Guide.Stats(s)), bonus = false };
        }

        // 12-13 (QX-S, save/flow): Ignore polluted historical deposit totals. Today's basket uses one fixed crop and price.
        static int BasketPaid(GameState s) => s.town?.basketDay == s.day ? s.town.basketSold * Errands.BasketPrice(s) : 0;
        public static int Progress(GameState s, DailyTask t)
        {
            if (t.stat == "shipped") return t.done ? t.n : Math.Min(t.n, BasketPaid(s) + Farm.ShippingValue(s));
            return Math.Min(t.n, Guide.Stat(s, t.stat) - (s.daily.@base.TryGetValue(t.stat, out var b) ? b : 0));
        }

        // 12-13 (QX-S, save/flow): Settle the outgoing day's task and attendance seed before the day and task pool change.
        internal static void CloseShipping(GameState s, SettlementReport report)
        {
            if (Farm.ShippingValue(s) == 0 && BasketPaid(s) == 0) return;
            if (!Ensure(s).tasks.Any(t => t.stat == "shipped" && !t.done && Progress(s, t) >= t.n)) return;
            var rewards = Check(s, true);
            report.lines.AddRange(Receipt(rewards));
        }

        // 12-13 (QX-S, save/flow): Settlements and immediate actions describe the same credits and actual seed destination.
        internal static IEnumerable<string> Receipt(CheckResult result)
        {
            foreach (var task in result.done) yield return $"每日完成 · {task.text}　四叶草 +{result.each}";
            if (result.bonus) yield return $"全勤 · 四叶草 +{result.bonusClover}，{GameData.Item(result.bonusSeed).name} ×1" +
                (result.seedStored ? "（已送至家园仓库）" : "");
        }

        public class CheckResult { public List<DailyTask> done = new List<DailyTask>(); public bool bonus, seedStored; public int each, bonusClover; public string bonusSeed; }

        // gives rewards for newly finished tasks
        // 12-13 (QX-S, save/flow): Callers cannot opt into paying for pending goods outside the settlement.
        public static CheckResult Check(GameState s) => Check(s, false);
        static CheckResult Check(GameState s, bool settling)
        {
            var d = Ensure(s);
            var r = new CheckResult { each = Reward(s) };
            foreach (var t in d.tasks)
            {
                // 12-13 (QX-S, save/flow): A confirmed basket sale may pay immediately, a box can still be emptied.
                if (t.done || (t.stat == "shipped" && !settling && BasketPaid(s) < t.n) || Progress(s, t) < t.n) continue;
                t.done = true;
                s.clover += r.each;
                r.done.Add(t);
            }
            if (!d.bonus && d.tasks.Count > 0 && d.tasks.All(t => t.done))
            {
                d.bonus = true;
                s.clover += Bonus(s);
                var seed = GameData.Crops[GameData.CropIds[(s.day * 3) % GameData.CropIds.Count]].seed;
                // audit #25: a full bag can still stack the seed; send only a new stack that won't fit home.
                r.seedStored = !Inventory.AddItem(s.inventory, seed, 1, Crafting.BagSlots(s));
                if (r.seedStored) Inventory.AddItem(s.storage ??= new List<ItemStack>(), seed, 1, int.MaxValue);   // review: storage is optional in a save
                r.bonus = true; r.bonusClover = Bonus(s); r.bonusSeed = seed;
            }
            return r;
        }
    }
}
