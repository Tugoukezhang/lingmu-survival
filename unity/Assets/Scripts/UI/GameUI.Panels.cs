// More panels for the in-game screen: the battle, campfire, airship dock, partners (pets), residents (talk, gifts,
// quests), the general store, building (home expansion, the town bridge) and arranging the room.
using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public partial class GameUI
    {
        BattleOutcomeView battleView;
        GaleView galeView;
        string selectedPet;

        // 12-13 (QV, review round 11): Keep the completed plot visible without re-enabling the hidden interaction or its hold listener.
        RectTransform farmWait, farmToast;
        TextMeshProUGUI farmWaitDetail;
        Image farmTool;
        string farmVerb, farmDetail;

        // 12-13 (QV, review round 11): Match the live disc's location, but use a pale face, washed can and check for watered soil. 建议
        void BuildFarmWait(RectTransform button)
        {
            farmWait = Rect("watered plot", hudRoot);
            // 12-13 (QV, review round 11): The passive icon and its text must not intercept a camera drag.
            farmWait.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            farmWait.Place(button.anchorMin, button.pivot, button.anchoredPosition, button.sizeDelta);
            ActionFace(farmWait, "rest", SeaTint);
            // 12-13 (QW, owner feedback): 已浇水图标避开下方动词，角勾挂在右侧。 建议
            var can = KitImage(farmWait, "act_water", 10 * GridStep);
            can.Middle(0, 2.5f * GridStep, 10 * GridStep, 10 * GridStep); can.color = new Color(1, 1, 1, .56f);
            KitImage(farmWait, "badge_check_yellow", 42).Middle(42, 15, 42, 42);
            var caption = Single(Label(farmWait, spot.verb, KeyType, Ivory, true));
            FieldInk(caption);
            caption.Pad(GridStep, 0, GridStep, 14 * GridStep);
            var detail = Panel(farmWait, "plot detail", FieldGlass, Capsule, false).Dock(1, 1, 1, 0, GridStep, 3 * GridStep, 23 * GridStep, 5 * GridStep);
            farmWaitDetail = Single(Label(detail, "", FsMin, Ivory, true));
            farmWaitDetail.Pad(18, 0, 18, 0);
        }

        // 12-13 (QV, review round 11): The next tile may become actionable while the previous pour is still playing. Keep the tap truthful. 建议
        void LayoutFarmHud(Camera cam)
        {
            if (spot?.kind != "plot")
            {
                if (farmVerb == null) return;
                if (farmWait) farmWait.gameObject.SetActive(false);
                if (farmTool) farmTool.transform.parent.gameObject.SetActive(false);
                // 12-13 (QW, owner feedback): 田地说明在按钮上方独立占行，等待态跟随相同锚点。 建议
                actionHint.anchoredPosition = new Vector2(GridStep, 3 * GridStep);
                farmVerb = farmDetail = null;
                return;
            }
            var button = (RectTransform)actionBtn.transform;
            bool wait = spot.verb == "等待";
            if (wait && !farmWait) BuildFarmWait(button);
            if (farmWait && farmWait.gameObject.activeSelf != wait) farmWait.gameObject.SetActive(wait);
            if (wait && farmDetail != spot.label)
            {
                farmDetail = spot.label;
                string detail = ActionDetail(spot);
                farmWaitDetail.text = detail;
                // 12-13 (QW, owner feedback): 田地说明在按钮上方独立占行，等待态跟随相同锚点。 建议
                ((RectTransform)farmWaitDetail.transform.parent).sizeDelta =
                    new Vector2(Mathf.Clamp(GridCeil(farmWaitDetail.GetPreferredValues(detail).x + 4 * GridStep), 11 * GridStep, 56 * GridStep), 5 * GridStep);
            }
            if (farmVerb != spot.verb)
            {
                // 12-13 (QV, review round 11): ShowVerb owns the current tile icon and verb. Give water, harvest and ready tools distinct papers. 建议
                farmVerb = spot.verb;
                // 12-13 (QW, owner feedback): 田地说明在按钮上方独立占行，等待态跟随相同锚点。 建议
                actionHint.anchoredPosition = new Vector2(GridStep, 3 * GridStep);
                if (!wait) actionPlate.color = ActionTint(farmVerb switch
                {
                    "浇水" => Sky, "收获" => Picked, _ => Hex("BBD99E")
                });
            }
            // 12-13 (QV, review round 11): Show a finishing tool in a small seal instead of a conflicting second instruction. 建议
            string hand = !wait && mover && mover.Acting ? mover.HeldTool : null;
            string tool = hand == "tool_can" && farmVerb != "浇水" ? "act_water" :
                hand == "tool_hoe" && farmVerb != "开垦" ? "act_hoe" : null;
            if (tool != null && !farmTool)
            {
                // 12-13 (QW, owner feedback): 农具角标改为淡叶色。 建议
                var seal = Medal(button, "finishing tool", 64, LeafTint).TopL(0, 0, 64, 64);
                farmTool = KitImage(seal, tool, 52); farmTool.rectTransform.Fill(6);
            }
            if (farmTool)
            {
                if (tool != null) farmTool.sprite = Kit(tool);
                if (farmTool.transform.parent.gameObject.activeSelf != (tool != null))
                    farmTool.transform.parent.gameObject.SetActive(tool != null);
            }
            if (!wait && actionHint.gameObject.activeSelf != (tool == null)) actionHint.gameObject.SetActive(tool == null);
            if (toasts.Count > 0) PlaceFarmToast(cam, wait ? farmWait : button, wait ? (RectTransform)farmWaitDetail.transform.parent : actionHint);
        }

        // 12-13 (QV, review round 11): Stamp the completed task, even when a step has already selected a different tool.
        void PlaceFarmToast(Camera cam, RectTransform disc, RectTransform hint)
        {
            var paper = toasts[toasts.Count - 1].r;
            if (!paper) return;
            if (farmToast != paper)
            {
                farmToast = paper;
                var stamp = paper.Find("medallion/orn_sprout");
                if (stamp)
                {
                    var text = paper.GetComponentInChildren<TextMeshProUGUI>().text;
                    // 12-13 (QV, review round 11): Planting also mentions tomorrow's watering. Use the completed action first.
                    var icon = text.Contains("种下") ? "act_seed" : text.Contains("收获") ? "act_sickle" :
                        text.Contains("开垦") ? "act_hoe" : text.Contains("浇好") || text.Contains("水壶") ? "act_water" : null;
                    if (icon != null) stamp.GetComponent<Image>().sprite = Kit(icon);
                }
            }

            // 12-13 (QV, review round 11): Preserve the normal top lane. Check the protruding seal, the control and all four tile corners in HUD space. 建议
            var toast = FlyBounds(paper);
            // 12-13 (QW, owner feedback): 图标已收进纸签，用实际边界判断避让。 建议
            toast.yMin -= 4;
            var control = ControlBounds(disc, hint, labelHudPad);
            float bottom = toast.Overlaps(control) ? control.yMax : toast.yMin;
            float half = Lingmu.World.HomeIslandLayout.TileSize * .5f;
            Vector2 lo = LabelPoint(cam.WorldToScreenPoint(spot.pos)), hi = lo;
            for (int i = 0; i < 4; i++)
            {
                var corner = spot.pos + new Vector3((i & 1) == 0 ? -half : half, 0, (i & 2) == 0 ? -half : half);
                var point = LabelPoint(cam.WorldToScreenPoint(corner));
                lo = Vector2.Min(lo, point); hi = Vector2.Max(hi, point);
            }
            var plot = Grown(UnityEngine.Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y), labelHudPad);
            if (toast.Overlaps(plot)) bottom = Mathf.Max(bottom, plot.yMax);
            if (bottom > toast.yMin)
                paper.anchoredPosition += Vector2.up * Mathf.Min(bottom - toast.yMin, safe.rect.height - toast.yMax - 4);
        }

        void ShowBattle(BattleState b)
        {
            if (openPanel != null && openPanel != "battle") { modal.gameObject.SetActive(false); session.ResumeFor("menu"); }
            // 12-13 (QX-U r2): 战斗接管前收起上一页通知。
            RetireToasts();
            openPanel = "battle";
            SetHud(false);
            PlayerMover.Stick = Vector2.zero;
            galeView.transform.SetAsLastSibling();
            galeView.Show(session, b, battleView);
        }

        void FillMore(string panel)
        {
            if (panel.StartsWith("npc:")) { FillNpc(panel.Substring(4)); return; }
            switch (panel)
            {
                case "camp": FillCamp(); break;
                case "goals": FillGoals(); break;
                case "confirm": FillConfirm(); break;
                case "leave": FillLeave(); break;
                case "dock": FillDock(); break;
                case "party": FillParty(); break;
                case "dex": FillDex(); break;
                case "fish": FillFish(); break;
                case "research": FillResearch(); break;
                case "shop": FillStore("shop"); break;
                case "expand": FillBuild(false); break;
                case "repair": FillBuild(true); break;
                case "decorate": FillDecorate(); break;
                case "works": FillWorks(); break;
                case "daily": FillDaily(); break;
                case "map": FillMap(); break;
                case "settings": FillSettings(); break;
            }
        }

        // ---------- residents of 风铃小镇 ----------
        string talkLine; string talkNpc; string npcTab = "talk";

        // 12-13 (QX-S, save/flow): Report the actual capped change and any new heart, together with the same action's items.
        internal static string ResidentReceipt(GameState s, string npc, int before, string action, Town.HeartPresent present = null)
        {
            int after = Town.FriendOf(s, npc), gain = after - before;
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(action)) parts.Add(action);
            if (gain != 0) parts.Add($"{GameData.Npcs[npc].name}好感 {gain:+0;-0;0}");
            if (Town.Hearts(after) > Town.Hearts(before)) parts.Add($"达到 {Town.Hearts(after)} 心");
            if (present != null) parts.Add(present.full ? "背包满了，礼物下次再领" :
                "收到 " + string.Join("、", present.items.Select(kv => $"{GameData.Item(kv.Key).name} ×{kv.Value}")));
            return string.Join("　·　", parts);
        }

        // 12-13 (QX-S, save/flow): The hand-in preview and receipt share names and amounts. Only the preview quotes nominal friendship.
        internal static string QuestRewards(QuestReward reward, bool preview)
        {
            var parts = new List<string>();
            if (reward?.clover != null) parts.Add($"四叶草 +{reward.clover}");
            if (reward?.items != null) parts.AddRange(reward.items.Select(kv => $"{Name(kv.Key)} ×{kv.Value}"));
            if (reward?.recipe != null) parts.Add("配方 " + (GameData.Recipe(reward.recipe) is RecipeDef rd ? Name(rd.@out) : reward.recipe));
            if (preview && reward?.friend != null) parts.Add($"好感 +{reward.friend}");
            return string.Join("　", parts);
        }

        public void OpenNpc(string npc)
        {
            // 12-13 (QU, review round 10): Measure the actual increase because the daily award can reach the friendship cap. 建议
            int before = Town.FriendOf(session.S, npc);
            var r = Town.Talk(session.S, npc);
            int gain = Town.FriendOf(session.S, npc) - before;
            talkNpc = npc; talkLine = r.line; npcTab = "talk";
            // 12-25 (Claude): on a visit to the hero's home the first talk is about what there is to see, and something small changes hands
            var call = r.present == null && session.Area is HomeArea ? HomeVisits.Receive(session.S, npc) : null; string brought = null;
            if (call != null)
            {
                talkLine = call.line; GameAudio.Play("sparkle", .7f);
                brought = "收到 " + string.Join("、", call.items.Select(i => $"{Name(i.id)} ×{i.n}")) + (call.stored ? "（放进仓库了）" : "");
            }
            // 12-13 (QX-S, save/flow): Emit the gift and the measured gain once. The existing heart pulse remains visual only.
            session.AfterAction(ResidentReceipt(session.S, npc, before, brought, r.present));
            // 12-13 (QU, review round 10): Only the new conversation consumes this gain. Fall back if Open could not show the row. 建议
            pendingTalkGain = gain;
            Open("npc:" + npc);
            if (pendingTalkGain > 0)
            {
                // 12-13 (QX-S, save/flow): The receipt already contains the gain even when the portrait pulse is unavailable.
                pendingTalkGain = 0;
                if (toasts.Count > 0) Lingmu.World.GameplayFx.Celebrate(toasts[toasts.Count - 1].r);
            }
        }

        // ---------- building ----------
        // WP-2B: Ali's workbench in town - the bridge while it's broken, then the copper hoe and watering can
        // 12-13 (QX-U r2): 只设路标，材料仍由小镇互动交付。
        void ToTower()
        {
            followGoal = "main:lighthouse"; followShip = false; Close(); RefreshGoal();
        }

        // 12-13 (QX-U r2): 只在背包副本上询问每阶段缺口，不复制配方，不扣玩家材料。 建议
        void TowerSteps(RectTransform list)
        {
            var s = session.S;
            var w = s.world;

            if (w?.lighthouseLit == true || w?.lighthouseBossDone == true)
            {
                ActionLine(list, "灯塔已点亮", w.lighthouseBossDone ? "浓雾已散" : "19:00 后去塔前驱散浓雾",
                    null, null, icon: Kit("hud_quest"));
                return;
            }
            // 12-24 (Claude): three steps, each with have/need; red stands for "still short", in the same ink as on every other page. 建议
            var steps = Lighthouse.Text.repair_steps;
            float g = GridStep;
            int count = Mathf.Min(steps.Length, Lighthouse.StepCount), at = w?.lighthouseStep ?? 0;
            var tower = ListRow(list, "lighthouse checklist", (9.4f + 6*count)*g, true);
            KitImage(tower, "hud_quest", 6*g).TopL(2*g, 1.2f*g, 6*g, 6*g);
            Single(Label(tower, "点亮灯塔", FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(9.4f*g, 1.2f*g, 50*g, 6*g);
            var reserved = new Dictionary<string, int>();
            if (w?.bridge != true)
            {
                foreach (var item in Progress.BridgeCost.items)
                    reserved[item.Key] = Goals.SupplyGap(s, item.Key, Inventory.CountOf(s.inventory, item.Key), item.Value).stored;
                Single(Label(tower, "修桥要用的已经先留出来了", FsSub, Muted, false, TextAlignmentOptions.Right)).TopR(3*g, 1.2f*g, 70*g, 6*g);
            }
            for (int i = 0; i < count; i++)
            {
                bool done = i < at;
                string info = "已交付";
                if (!done)
                    info = string.Join("　", Lighthouse.Estimate(s, i).Select(m =>
                    {
                        reserved.TryGetValue(m.id, out int used);
                        var gap = Goals.SupplyGap(s, m.id, m.have, m.need, used);
                        reserved[m.id] = used + gap.stored;
                        string shelf = gap.stored > 0 ? $"<color=#{ColorUtility.ToHtmlStringRGB(Muted)}>（仓库有 {gap.stored}）</color>" : "";
                        return $"{m.name} <color=#{(m.have >= m.need ? "507341" : "A8452F")}>{m.have}</color>/{m.need}{shelf}";
                    }));
                // 12-13 (QX-U r3): The marker and text both convey the current stage. 建议
                float y = (8.4f + i*6)*g;
                Chip(tower, $"{i+1}　{steps[i].title}", done ? LeafTint : i == at ? Picked : CreamDark, 30*g, 5*g).TopL(3*g, y, 30*g, 5*g);
                Single(Label(tower, info, FsSub, done ? GrassDark : Ink, true, TextAlignmentOptions.Left)).TopL(35*g, y, list.rect.width - 38*g, 5*g);
            }
        }

        // 12-13 (QX-U r2): 修桥显示阿栗前置和实际缺口，通桥后原位置改为灯塔指路。 建议
        void FillWorks()
        {
            var s = session.S;
            // 12-13 (QX-U r3): Allow all three projects and the checklist to share the standard view. 建议
            var b = NewBox("阿栗的工作台", new Vector2(156 * GridStep, 104 * GridStep));
            var list = List(b, Mathf.Max(ControlSize, 12 * GridStep));
            scrollPending.Add((list.GetComponentInParent<ScrollRect>(), "works", false));
            bool bridge = s.world?.bridge == true, cleared = s.world?.lighthouseBossDone == true;
            bool ali = s.town != null && Town.QuestState(s, "ali_wood") == "done";
            // 12-13 (QX-U r3): Keep the prerequisite directly above the bridge materials.
            ProjectRow(list, "item_wood", bridge ? "小镇的桥已修好" : "修好小镇的桥",
                cleared ? "灯塔已点亮，浓雾已散" : bridge ? "过桥去北边的灯塔" : ali ? "阿栗的委托已完成" : Goals.BridgePrerequisite(s),
                bridge ? null : Progress.BridgeCost, cleared ? null : bridge ? "去灯塔" : "去看看",
                () => { if (bridge) ToTower(); else Open("repair"); }, true, true);
            TowerSteps(list);
            foreach (var up in ToolUpgrades.All)
            {
                bool done = ToolUpgrades.Has(s, up.id), hasTool = Inventory.CountOf(s.inventory, up.tool) > 0;
                // 12-13 (QX-U r3): Show the material chips even when the tool itself is missing.
                string detail = done ? "已升级" : hasTool ? null : $"先带上{Name(up.tool)}";
                string id = up.id, name = up.name;
                ProjectRow(list, up.tool, $"{up.name} · {up.about}", detail, done ? null : up.cost, done ? null : "升级", () =>
                {
                    var r = ToolUpgrades.Buy(s, id);
                    if (r.ok) { GameAudio.Play("craft"); session.Save(); }
                    session.Say(r.ok ? $"阿栗：{name}打好了！" : "材料还不够");
                    session.AfterAction();
                    // 12-13 (QX-U r3): Preserve the existing purchase gate. 建议
                }, !done && hasTool && Progress.MissingFor(s, up.cost).Count == 0);
            }
            foreach (var set in Comfort.Sets)
            {
                bool fitted = Comfort.Fitted(s, set.id), paired = Comfort.Paired(s, set.id);
                bool afford = s.clover >= Comfort.FitPrice;
                string Piece(string id)
                {
                    string where = Comfort.Placed(s, id) ? "已摆" : Inventory.CountOf(s.inventory, id) > 0 ? "在背包" :
                        s.storage != null && Inventory.CountOf(s.storage, id) > 0 ? "在仓库" : "待收集";
                    return $"{Name(id)}·{where}";
                }
                string effect = $"舒适度 +{Comfort.FitPoints}，{set.effect}";
                string cost = fitted ? (paired ? "生效中" : "摆回后生效") : $"{Comfort.FitPrice} 四叶草";
                string verb = fitted ? "已订做" : !paired ? "先摆好家具" : afford ? "订做" : $"还差 {Comfort.FitPrice - s.clover}";
                ActionLine(list, $"{set.name}　·　{cost}", $"{Piece(set.left)}　{Piece(set.right)}\n{effect}", verb, () =>
                {
                    if (!Comfort.Fit(s, set.id).ok) return;
                    GameAudio.Play("craft");
                    session.AfterAction($"{set.name}已布置好，{effect}");
                    session.Save();
                }, !fitted && paired && afford, icon: Icon(set.left));
            }
        }

        // 12-13 (QX-U r2): 前置未达成时直接说明原因，扩建只检查家园与材料。 建议
        void FillBuild(bool bridge)
        {
            var s = session.S;
            bool done = bridge ? s.world?.bridge == true : s.world?.expanded == true;
            float g = GridStep, top = Mathf.Max(ControlSize, 12*g), row = Mathf.Max(ControlSize, 19*g);
            var b = NewBox(bridge ? "修好小镇的桥" : "扩建家园",
                new Vector2(156*g, top + row + (bridge ? 32*g : done ? 5*g : row + 6*g)));
            var list = List(b, top);
            if (done)
            {
                ProjectRow(list, bridge ? "item_wood" : "item_seed_carrot", "已经完成了",
                    !bridge ? "东边的新农田已经可以播种" : s.world?.lighthouseBossDone == true ? "灯塔已点亮，浓雾已散" : "可去北边的灯塔",
                    null, bridge && s.world?.lighthouseBossDone != true ? "去灯塔" : null, ToTower, true, true);
            }
            else if (bridge)
            {
                bool ready = s.town != null && Town.QuestState(s, "ali_wood") == "done";
                ProjectRow(list, "item_wood", ready ? "阿栗帮你修桥，通往北边的灯塔" : Goals.BridgePrerequisite(s),
                    null, Progress.BridgeCost, "开工", () => Finish(Progress.RepairBridge(s)),
                    ready && Progress.MissingFor(s, Progress.BridgeCost).Count == 0, true);
            }
            else
            {
                Offer(false);
                Offer(true);
            }
            if (bridge) TowerSteps(list);
            float tall = 0;
            foreach (RectTransform line in list) tall += line.sizeDelta.y + g;
            b.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Min(98*g, top + tall + 4*g));

            void Offer(bool kit)
            {
                var check = Progress.CheckExpansion(s, kit);
                string what = kit ? $"东侧农田和南瓜种子 ×{Progress.ExpansionSeeds}" : "东侧农田";
                string detail = check.reason == "full" ? "种子放不下，先腾一格" :
                    check.reason == "away" ? "请先回家园" : kit ? "扩建后就能播种" : "自备种子";
                ProjectRow(list, kit ? "item_seed_pumpkin" : "item_seed_carrot", what, detail,
                    kit ? Progress.ExpansionKitCost : Progress.ExpandCost, kit ? "扩建含种子" : "只扩建",
                    () => Finish(Progress.BuyExpansion(s, kit)), check.ok, !kit);
            }

            void Finish(Progress.BuildResult result)
            {
                session.AfterAction(result.ok ? (bridge ? "桥修好了！" : "东边的新农田已开垦") :
                    result.reason switch { "ali" => Goals.BridgePrerequisite(s), "full" => "背包已满，先腾一格",
                        "away" => "请先回家园", "done" => "已经完成了", _ => "材料还不够" });
                if (result.ok) session.Save();
            }
        }
    }
}
