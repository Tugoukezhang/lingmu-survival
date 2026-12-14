// What to do next and where (docs/20 第三节 1): one goal per line (新手 / 主线 / 小镇 / 研究 / 每日), the first one is what
// the goal note shows unless the player picked another. Each goal names an area and a place in it; the scene's Area turns
// the place into a position for the arrow, and Exit() says which way out leads towards another area.
using System.Collections.Generic;
using System.Linq;

namespace Lingmu.Rules
{
    public class GoalView
    {
        public string id, line, text, area, place, panel;   // area null = no place (done in a panel); place = spot kind
        public int have = -1, need;                         // progress for counted goals, -1 = none
    }

    public static class Goals
    {
        public static readonly Dictionary<string, string> LineNames = new Dictionary<string, string>
        {
            { "guide", "新手" }, { "main", "主线" }, { "town", "小镇" }, { "research", "研究" }, { "daily", "每日" },
        };

        // where each daily task is done (the stat it counts)
        static readonly Dictionary<string, (string area, string place)> DailyPlace = new Dictionary<string, (string, string)>
        {
            { "water", ("home", "plot:water") }, { "plant", ("home", "plot:plant") }, { "harvest", ("home", "plot:harvest") },
            { "shipped", ("home", "ship") }, { "gather", ("expedition", "gather") }, { "wins", ("expedition", "wild") },
            { "catches", ("expedition", "wild") }, { "chests", ("expedition", "chest") }, { "talk", ("town", "npc") },
        };

        static readonly Dictionary<string, string> DailyPanel = new Dictionary<string, string>
        {
            { "feed", "pets" }, { "pet", "pets" }, { "craft", "craft" },
        };

        public static List<GoalView> All(GameState s)
        {
            var list = new List<GoalView>();
            var g = Guide.Current(s);
            // 12-13 (QX-S, save/flow): The shared reading follows the rule's alternative counters too.
            if (g != null) list.Add(new GoalView { id = "guide:" + g.id, line = "guide", text = g.text, area = g.area, place = g.place, panel = g.panel,
                have = g.stat == null ? -1 : Guide.Progress(s, g), need = g.n });
            else
            {
                var main = Main(s);
                if (main != null) list.Add(main);
            }
            var town = TownGoal(s);
            if (town != null) list.Add(town);
            var daily = DailyGoal(s);
            if (daily != null) list.Add(daily);
            return list;
        }

        // the goal the note shows: the one the player picked if it is still there, else the first
        public static GoalView Pick(GameState s, string chosenId)
        {
            var all = All(s);
            var chosen = all.FirstOrDefault(x => x.id == chosenId);
            if (chosen != null) return chosen;
            // 12-05 (polish): a visitor looking for something to do should see what's within walking distance.
            return (s.player?.area == "town" ? HereInTown(s) : null) ?? all.FirstOrDefault();
        }

        static GoalView HereInTown(GameState s)
        {
            GoalView Here(string place, string text) => new GoalView { id = "town:" + place, line = "town", area = "town", place = place, text = text };
            var ready = GameData.Quests.FirstOrDefault(q => CanHandIn(s, q));
            string who = ready?.npc ?? GameData.NpcIds.FirstOrDefault(n => Town.Offers(s, n).Count > 0)
                ?? GameData.NpcIds.FirstOrDefault(n => Errands.Today(s, n)?.done == false);
            if (who != null) return Here("npc:" + who, $"和{GameData.Npcs[who].name}聊聊（有委托）");

            var w = s.world;
            if (w != null && w.bridge && !w.lighthouseBossDone)
            {
                if (w.lighthouseLit) return Here("lighthouse", Lighthouse.CanStart(s) ? "去灯塔驱散浓雾" : "天黑后去灯塔驱散浓雾");
                var steps = Lighthouse.Text.repair_steps;
                if (w.lighthouseStep >= 0 && w.lighthouseStep < steps.Length) return Here("lighthouse", steps[w.lighthouseStep].title);
            }
            if (!Errands.WishedToday(s)) return Here("fountain", "去喷泉许个愿");
            var crop = Errands.BasketLeft(s) > 0 ? Errands.BasketCrop(s) : null;
            return crop == null ? null : Here("basket", "果蔬筐今天收" + GameData.Item(crop).name);
        }

        static bool CanHandIn(GameState s, QuestDef q)
        {
            if (Town.QuestState(s, q.id) != "active" || Town.Missing(s, q.id).Count > 0) return false;
            // 12-05 (polish): the note must leave room for the reward, including slots the delivery frees.
            int fresh = q.reward.items?.Keys.Count(id => Inventory.CountOf(s.inventory, id) == 0) ?? 0;
            int freed = q.need.Count(kv => kv.Key != "party" && Inventory.CountOf(s.inventory, kv.Key) == (int)kv.Value);
            return s.inventory.Count + fresh - freed <= Crafting.BagSlots(s);
        }

        // post-guide main progression: town greeting → active/available resident quests → farm expansion → town bridge → exploration & pet growth
        static GoalView Main(GameState s)
        {
            // 12-13 (QX-S, save/flow): Post-chapter play always has a forward goal, even on an old save with missing early stats.
            if (s.world?.lighthouseBossDone == true)
                return new GoalView { id = "main:explore", line = "main", text = "去远征岛遇新伙伴、收集进化石与图鉴", area = "expedition", place = "wild" };
            if (Guide.Stat(s, "talk") < 1)
                return new GoalView { id = "main:town", line = "main", text = "过吊桥去风铃小镇，和居民打个招呼", area = "town", place = "npc:granny" };

            foreach (var q in GameData.Quests.Where(q => Town.QuestState(s, q.id) == "active"))
            {
                if (Town.Missing(s, q.id).Count == 0)
                    return new GoalView { id = "main:" + q.id, line = "main", text = $"回风铃小镇把「{q.title}」交给{GameData.Npcs[q.npc].name}", area = "town", place = "npc:" + q.npc };
                var (area, place) = q.id == "granny_carrot" ? ("home", "plot:plant")
                    : q.id == "lumi_shadecat" || q.id == "lumi_wish" ? ("expedition", "wild")
                    : ("expedition", "gather");
                return new GoalView { id = "main:" + q.id, line = "main", text = $"收集{GameData.Npcs[q.npc].name}委托「{q.title}」所需物品", area = area, place = place };
            }

            foreach (var npc in GameData.NpcIds)
            {
                var offer = Town.Offers(s, npc).FirstOrDefault();
                if (offer != null)
                    return new GoalView { id = "main:offer:" + offer.id, line = "main", text = $"去风铃小镇接{GameData.Npcs[npc].name}的委托「{offer.title}」", area = "town", place = "npc:" + npc };
            }

            if (!(s.world?.expanded ?? false))
            {
                bool ready = Progress.MissingFor(s, Progress.ExpandCost).Count == 0;
                return new GoalView { id = "main:expand", line = "main", text = ready ? "材料够了！回家园岛扩建第二块农田" : "攒四叶草和木石，扩建家园第二块农田", area = "home", place = "expand" };
            }

            if (!(s.world?.bridge ?? false))
                return new GoalView { id = "main:bridge", line = "main", text = "备齐木石与布料，去小镇帮阿栗修好北侧断桥", area = "town", place = "bridge" };

            if (Growth.DexCount(s) < GameData.Pets.Count || s.pets.Any(p => !p.evolved))
                return new GoalView { id = "main:explore", line = "main", text = "去远征岛遇新伙伴、收集进化石与图鉴", area = "expedition", place = "wild" };

            return new GoalView { id = "main:cozy", line = "main", text = "去小镇陪居民聊聊天，或照顾家园的伙伴", area = "town", place = "npc:granny" };
        }

        // a resident's request you can hand in now, else a new one waiting
        static GoalView TownGoal(GameState s)
        {
            if (Guide.Stat(s, "talk") < 1) return null;
            foreach (var q in GameData.Quests.Where(q => Town.QuestState(s, q.id) == "active"))
                if (Town.Missing(s, q.id).Count == 0)
                    return new GoalView { id = "town:" + q.id, line = "town", text = $"把「{q.title}」要的东西交给{GameData.Npcs[q.npc].name}", area = "town", place = "npc:" + q.npc };
            foreach (var npc in GameData.NpcIds)
            {
                var offer = Town.Offers(s, npc).FirstOrDefault();
                if (offer != null) return new GoalView { id = "town:offer:" + offer.id, line = "town", text = $"{GameData.Npcs[npc].name}有新的委托", area = "town", place = "npc:" + npc };
            }
            return null;
        }

        // the first unfinished daily task that has a place or panel
        static GoalView DailyGoal(GameState s)
        {
            var d = Daily.Ensure(s);
            foreach (var t in d.tasks)
            {
                if (t.done) continue;
                DailyPlace.TryGetValue(t.stat, out var at);
                DailyPanel.TryGetValue(t.stat, out var panel);
                return new GoalView { id = "daily:" + t.id, line = "daily", text = t.text, area = at.area, place = at.place, panel = panel, have = Daily.Progress(s, t), need = t.n };
            }
            return null;
        }

        // the spot kind in `from` that leads towards `to` (home is the hub: the bridge to town, the door to the cottage,
        // the dock to the expedition island)
        public static string Exit(string from, string to)
        {
            if (from == to || to == null) return null;
            return from switch
            {
                "home" => to switch { "town" => "bridge", "house" => "door", "expedition" => "dock", _ => null },
                "town" => "home",
                "house" => "door",
                "expedition" => "airship",
                _ => null,
            };
        }

        public static string AreaName(string area) => area switch { "home" => "家园", "town" => "风铃小镇", "house" => "小屋", "expedition" => "远征岛", _ => "" };
    }
}
