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
        public string gift;                                 // what it pays, in words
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
            { "catches", ("expedition", "wild") }, { "chests", ("expedition", "chest") }, { "talk", ("town", "npc") }, { "fish", ("home", "dock") },
        };

        static readonly Dictionary<string, string> DailyPanel = new Dictionary<string, string>
        {
            { "feed", "pets" }, { "pet", "pets" }, { "craft", "craft" },
        };

        // 12-13 (QX-N, numbers/story): Reuse the same active objective for the list and the HUD during a frame.
        public static List<GoalView> All(GameState s) => Build(s, out _);
        static List<GoalView> Build(GameState s, out GoalView action)
        {
            var list = new List<GoalView>();
            var g = Guide.Current(s);
            // 12-13 (QX-S, save/flow): The shared reading follows the rule's alternative counters too.
            if (g != null) list.Add(new GoalView { id = "guide:" + g.id, line = "guide", text = g.text, area = g.area, place = g.place, panel = g.panel,
                have = g.stat == null ? -1 : Guide.Progress(s, g), need = g.n, gift = Guide.GiftText(g.clover, g.gift) });
            var chapter = Chapter(s);
            if (chapter != null) list.Add(chapter);
            else if (g == null) list.Add(Main(s));
            // 12-13 (QX-N, numbers/story): A specific action takes the town slot even while following a tutorial.
            action = StoryGoal(s);
            var town = action ?? TownGoal(s);
            if (town != null) list.Add(town);
            var daily = DailyGoal(s);
            if (daily != null) list.Add(daily);
            return list;
        }

        // the goal the note shows: the one the player picked if it is still there, else the first
        public static GoalView Pick(GameState s, string chosenId)
        {
            // 12-13 (QX-N, numbers/story): Never override an explicitly pinned objective.
            var all = Build(s, out var action);
            var chosen = all.FirstOrDefault(x => x.id == chosenId);
            if (chosen != null) return chosen;
            // Keep an active walk and the expedition tutorial. Other commissions stay selectable on the sheet.
            if (action?.id == "town:ali_bag") return action;
            var chapter = all.FirstOrDefault(x => x.id == "main:lighthouse" || x.id == "main:bridge");
            if (chapter != null && (s.player?.area == "town" || all[0].line != "guide") &&
                (chapter.id == "main:lighthouse" || action == null || Progress.MissingFor(s, Progress.BridgeCost).Count == 0))
                return chapter;
            return action ?? (s.player?.area == "town" ? HereInTown(s) : null) ?? all.FirstOrDefault();
        }

        // Only the current delivery consumes these items. Stock at home still needs to be withdrawn.
        internal static IEnumerable<Progress.Need> ProjectMaterials(GameState s)
        {
            var w = s.world;
            if (w?.lighthouseBossDone == true || w?.lighthouseLit == true) yield break;
            if (w?.bridge != true)
            {
                if (s.town == null || Town.QuestState(s, "ali_wood") != "done") yield break;
                foreach (var kv in Progress.BridgeCost.items)
                    yield return new Progress.Need { id = kv.Key, name = GameData.Item(kv.Key).name,
                        need = kv.Value, have = Inventory.CountOf(s.inventory, kv.Key) };
            }
            else if (w.lighthouseStep >= 0 && w.lighthouseStep < Lighthouse.StepCount)
                foreach (var item in Lighthouse.Estimate(s, w.lighthouseStep)) yield return item;
        }

        // Only the backpack pays for construction. Split the missing amount into
        // the part already stored and the part still to gather. Never move inventory here.
        public static (int stored, int missing) SupplyGap(GameState s, string id, int have, int need, int reserved = 0)
        {
            int gap = System.Math.Max(0, need - have);
            if (gap == 0 || id == null || id == "clover" || s.storage == null) return (0, gap);
            int stored = System.Math.Min(gap, System.Math.Max(0, Inventory.CountOf(s.storage, id) - reserved));
            return (stored, gap - stored);
        }

        static GoalView Chapter(GameState s)
        {
            var w = s.world;
            if (w?.lighthouseBossDone == true) return null;
            if (s.player?.area == "home" && s.storage?.Count > 0)
            {
                foreach (var item in ProjectMaterials(s))
                {
                    var gap = SupplyGap(s, item.id, item.have, item.need);
                    if (gap.stored == 0) continue;
                    bool tower = w?.bridge == true;
                    bool full = item.have == 0 && s.inventory.Count >= Crafting.BagSlots(s);
                    string next = full ? "先到仓库存一格" : "去仓库取" + item.name;
                    if (!full && gap.missing > 0) next += $"，取完还缺 {gap.missing}";
                    return new GoalView { id = tower ? "main:lighthouse" : "main:bridge", line = "main",
                        area = "home", place = "storage", text = (tower ? "灯塔" : "修桥") + " · " + next };
                }
            }
            if (w?.bridge != true)
            {
                if (s.town == null || Town.QuestState(s, "ali_wood") != "done") return null;
                return new GoalView { id = "main:bridge", line = "main", area = "town", place = "north",
                    text = Progress.MissingFor(s, Progress.BridgeCost).Count == 0
                        ? "材料齐了，去小镇北面修桥" : "备齐四叶草和木石布料，去小镇北面修桥" };
            }
            var steps = Lighthouse.Text.repair_steps;
            string text = w.lighthouseLit
                ? (Lighthouse.CanStart(s) ? "去灯塔驱散浓雾" : "19:00 后去灯塔驱散浓雾")
                : w.lighthouseStep >= 0 && w.lighthouseStep < steps.Length
                    ? "灯塔 · " + steps[w.lighthouseStep].title : "去灯塔交付材料";
            return new GoalView { id = "main:lighthouse", line = "main", area = "town", place = "lighthouse", text = text };
        }

        static GoalView HereInTown(GameState s)
        {
            GoalView Here(string place, string text) => new GoalView { id = "town:" + place, line = "town", area = "town", place = place, text = text };
            var ready = GameData.Quests.FirstOrDefault(q => CanHandIn(s, q));
            string who = ready?.npc ?? GameData.NpcIds.FirstOrDefault(n => Town.Offers(s, n).Count > 0)
                ?? GameData.NpcIds.FirstOrDefault(n => Errands.Today(s, n)?.done == false);
            if (who != null) return Here("npc:" + who, $"和{GameData.Npcs[who].name}聊聊（有委托）");

            if (!Errands.WishedToday(s)) return Here("fountain", "去喷泉许个愿");
            var crop = Errands.BasketLeft(s) > 0 ? Errands.BasketCrop(s) : null;
            return crop == null ? null : Here("basket", "果蔬筐今天收" + GameData.Item(crop).name);
        }

        static bool CanHandIn(GameState s, QuestDef q)
        {
            if (Town.QuestState(s, q.id) != "active" || Town.Missing(s, q.id).Count > 0) return false;
            // 12-05 (polish): the note must leave room for the reward, including slots the delivery frees.
            int fresh = q.reward.items?.Keys.Count(id => Inventory.CountOf(s.inventory, id) == 0) ?? 0;
            // 12-13 (QX-N, numbers/story): Count slots vacated by the actual v5 hand-in.
            int freed = (Town.Legacy(s, q) ? q.legacyNeed : q.need).Count(kv => kv.Key != "party" && Inventory.CountOf(s.inventory, kv.Key) == (int)kv.Value);
            return s.inventory.Count + fresh - freed <= Crafting.BagSlots(s);
        }

        // 12-13 (QX-N, numbers/story): The goal arrow and the quest slip must describe the same v5 contract.
        public static string QuestTitle(GameState s, QuestDef q) => !Town.Legacy(s, q) ? q.title : q.id switch
        {
            "ali_wood" => "工坊的木料", "ali_bag" => "结实的背包", "granny_fish" => "鱼汤底", _ => "月影狐猫观察"
        };

        public static string BridgePrerequisite(GameState s) =>
            $"先完成阿栗的「{QuestTitle(s, GameData.Quest("ali_wood"))}」";

        // 12-13 (QX-N, numbers/story): Legacy deliveries must never be converted just by walking past a lookout.
        public static bool CanObserve(GameState s, string id, string place, float distance) =>
            Town.CanLook(s, id, place, distance) && !Town.Legacy(s, GameData.Quest(id));

        // 12-13 (QX-N, numbers/story): A completed observation always routes back to the giver.
        static GoalView StoryGoal(GameState s)
        {
            GoalView best = null;
            int rank = int.MaxValue;
            foreach (var q in GameData.Quests)
            {
                if (q.type == "deliver" || Town.QuestState(s, q.id) != "active" || Town.Legacy(s, q)) continue;
                var goal = new GoalView { id = "town:" + q.id, line = "town", area = "town", place = "npc:" + q.npc };
                // 12-13 (QX-N, numbers/story): Lead the walk first, then hand-ins, local objectives, and finally a trip to another area. 建议
                int priority;
                if (q.accompany != null)
                {
                    // 12-13 (QX-N, numbers/story): A noon start beside the north bridge needs an outward leg before returning.
                    bool outward = Guide.Stat(s, "aliWalkOut") > 0 && Town.QuestStep(s, q.id) == 0;
                    priority = 0; goal.place = outward ? "fountain" : q.accompany.place;
                    goal.text = outward ? "先陪阿栗往广场走几步，再回北桥" : q.steps[0];
                }
                else if (q.choices != null)
                {
                    priority = 2; goal.text = q.steps[0];
                }
                else if (q.look != null && Town.QuestStep(s, q.id) == 0)
                {
                    // 12-13 (QX-N, numbers/story): Facing the water selects fishing. Tell the player how to turn to the flag.
                    goal.area = q.look.area; goal.place = q.look.place;
                    goal.text = goal.place == "dock" ? "到家园码头，朝飞艇点「看一眼」" : q.steps[0];
                    priority = goal.area == s.player.area && s.clock >= q.look.hour * 60 ? 3 : 4;
                }
                else
                {
                    priority = 1;
                    goal.text = CanHandIn(s, q) ? q.steps.Last() : "先腾出背包空位，再去交委托";
                }
                if (priority < rank) { rank = priority; best = goal; }
            }
            return best;
        }

        // Before the bridge prerequisite, guide the player to residents and available jobs.
        static GoalView Main(GameState s)
        {
            // 12-13 (QX-S, save/flow): Post-chapter play always has a forward goal, even on an old save with missing early stats.
            if (s.world?.lighthouseBossDone == true)
                return new GoalView { id = "main:explore", line = "main", text = "去远征岛遇新伙伴、收集进化石与图鉴", area = "expedition", place = "wild" };
            if (Guide.Stat(s, "talk") < 1)
                return new GoalView { id = "main:town", line = "main", text = "过吊桥去风铃小镇，和居民打个招呼", area = "town", place = "npc:granny" };

            // 12-13 (QX-N, numbers/story): StoryGoal owns non-delivery objectives so they never receive a generic gather arrow.
            foreach (var q in GameData.Quests.Where(q => Town.QuestState(s, q.id) == "active" && (q.type == "deliver" || Town.Legacy(s, q))))
            {
                if (Town.Missing(s, q.id).Count == 0)
                    return new GoalView { id = "main:" + q.id, line = "main", text = $"回风铃小镇把「{QuestTitle(s, q)}」交给{GameData.Npcs[q.npc].name}", area = "town", place = "npc:" + q.npc };
                // 12-13 (QX-N, numbers/story): Legacy fish requests can use the local shop.
                if (q.id == "granny_fish") return new GoalView { id = "main:" + q.id, line = "main", area = "town", place = "npc:granny", text = "去杂货铺备好两条烤鱼" };
                // 12-13 (QX-N, numbers/story): Night wicks are walked over, not dropped by the nearest wild pet.
                if (q.id == "lumi_wish") return new GoalView { id = "main:" + q.id, line = "main", area = "expedition", text = q.steps.First() };
                var (area, place) = q.id == "granny_carrot" ? ("home", "plot:plant")
                    : q.id == "lumi_shadecat" ? ("expedition", "wild")
                    : ("expedition", "gather");
                return new GoalView { id = "main:" + q.id, line = "main", text = $"收集{GameData.Npcs[q.npc].name}委托「{QuestTitle(s, q)}」所需物品", area = area, place = place };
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
                    return new GoalView { id = "town:" + q.id, line = "town", text = $"把「{QuestTitle(s, q)}」要的东西交给{GameData.Npcs[q.npc].name}", area = "town", place = "npc:" + q.npc };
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
                return new GoalView { id = "daily:" + t.id, line = "daily", text = t.text, area = at.area, place = at.place, panel = panel, have = Daily.Progress(s, t), need = t.n, gift = Guide.GiftText(Daily.Reward(s), null) };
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

    // 12-13 (QX-N, numbers/story): Optional post-lighting project at Ali's. Each section covers another bed, paid once. 建议
    public static class Irrigation
    {
        public const int Sections = 5;
        public static int Level(GameState s) => Guide.Stat(s, "irrigation");
        public static int Price(int level) => 600 + 300 * level;
        public static int Capacity(int level) => Farm.FarmW * level;
        public static bool Offered(GameState s) => s.player.area == "town" && s.world?.expanded == true
            && s.world.lighthouseBossDone && ToolUpgrades.Has(s, "can") && Level(s) < Sections;

        // 12-13 (QX-N, numbers/story): A second tap on the same quote cannot buy the next section.
        public static Res Buy(GameState s, int quotedLevel)
        {
            if (!Offered(s) || quotedLevel != Level(s)) return Res.No("unavailable");
            int cost = Price(quotedLevel);
            if (s.clover < cost) return Res.No("clover");
            s.clover -= cost;
            Guide.Bump(s, "irrigation");
            return Res.Ok();
        }

        // 12-13 (QX-N, numbers/story): The first successful pour opens the pipes once per day. Count the copper row in the total. 建议
        public static int Run(GameState s, int poured)
        {
            int capacity = Capacity(Level(s));
            if (capacity == 0 || poured <= 0 || s.player.area != "home" || !ToolUpgrades.Has(s, "can")
                || Guide.Stat(s, "irrigationDay") == s.day) return 0;
            Guide.Stats(s)["irrigationDay"] = s.day;
            int extra = 0;
            foreach (var key in Farm.Of(s).plots.Keys.OrderBy(k => k, System.StringComparer.Ordinal).ToArray())
            {
                if (poured + extra >= capacity) break;
                if (Farm.Water(s, key).ok) extra++;
            }
            return extra;
        }
    }
}
