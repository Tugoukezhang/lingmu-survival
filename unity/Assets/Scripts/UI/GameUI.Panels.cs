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
            farmWait = Panel(hudRoot, "watered plot", Milk, Disc, false).rectTransform;
            // 12-13 (QV, review round 11): The passive icon and its text must not intercept a camera drag.
            farmWait.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            farmWait.Place(button.anchorMin, button.pivot, button.anchoredPosition, button.sizeDelta);
            Panel(farmWait, "rest", SeaTint, FlatCircle, false).rectTransform.Fill(10);
            // 12-13 (QW, owner feedback): 已浇水图标避开下方动词，角勾挂在右侧。 建议
            var can = KitImage(farmWait, "act_water", 84);
            can.Middle(0, 29, 84, 84); can.color = new Color(1, 1, 1, .48f);
            KitImage(farmWait, "badge_check_yellow", 42).Middle(42, 15, 42, 42);
            // 12-13 (QW, owner feedback): 田地说明在按钮上方独立占行，等待态跟随相同锚点。 建议
            Single(Label(farmWait, spot.verb, KeyType, Muted, true)).Pad(1.5f * GridStep, 2.5f * GridStep, 1.5f * GridStep, 11 * GridStep);
            // 12-13 (QW, owner feedback): 等待状态使用同一高对比提示纸签。 建议
            var detail = Panel(farmWait, "plot detail", Color.white, TipCard, false).Dock(1, 1, 1, 0, GridStep, 3 * GridStep, 23 * GridStep, 5 * GridStep);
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
                if (!wait) actionPlate.color = farmVerb switch
                {
                    "浇水" => Sky, "收获" => Picked, _ => Hex("BBD99E")
                };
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
                case "shop": FillStore("shop"); break;
                case "expand": FillBuild("扩建家园", Progress.ExpandCost, "把家园岛东边的空地买下来，农田会变大", () => Progress.BuyExpansion(session.S), session.S.world?.expanded ?? false); break;
                case "repair": FillBuild("修好小镇的桥", Progress.BridgeCost, "阿栗会帮你一起修，修好就能去更远的地方", () => Progress.RepairBridge(session.S), session.S.world?.bridge ?? false); break;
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
            // 12-13 (QX-S, save/flow): Emit the gift and the measured gain once. The existing heart pulse remains visual only.
            session.AfterAction(ResidentReceipt(session.S, npc, before, null, r.present));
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
            followGoal = "town:lighthouse"; followShip = false; Close(); RefreshGoal();
        }

        // 12-13 (QX-U r2): 只在背包副本上询问每阶段缺口，不复制配方，不扣玩家材料。 建议
        void TowerSteps(RectTransform list)
        {
            var s = session.S;
            var w = s.world;
            // 12-13 (QX-U r3): Keep the staged checklist on a single paper card. Only the scratch state is handed to TryDeliver. 建议
            if (w?.lighthouseLit == true || w?.lighthouseBossDone == true)
            {
                ActionLine(list, "灯塔已点亮", w.lighthouseBossDone ? "浓雾已散" : "天黑后去塔前驱散浓雾",
                    null, null, icon: Kit("hud_quest"));
                return;
            }
            var steps = Lighthouse.Text.repair_steps;
            float g = GridStep;
            var tower = ListRow(list, "lighthouse checklist", (8 + 6*Lighthouse.StepCount)*g, true);
            KitImage(tower, "hud_quest", 6*g).TopL(2*g, g, 6*g, 6*g);
            Single(Label(tower, "灯塔交付 · 修好桥后按顺序送到塔前", FsBody, WoodDark, true, TextAlignmentOptions.Left))
                .TopL(10*g, g, list.rect.width - 12*g, 6*g);
            var preview = new GameState { world = new WorldState { bridge = true } };
            for (int i = 0; i < Mathf.Min(steps.Length, Lighthouse.StepCount); i++)
            {
                string info = "已交付";
                if (i >= (w?.lighthouseStep ?? 0))
                {
                    preview.world.lighthouseStep = i;
                    preview.inventory = s.inventory.Select(x => x.Clone()).ToList();
                    bool ready = Lighthouse.TryDeliver(preview, out var line);
                    info = ready ? "本阶段材料已齐" : line?.Replace(steps[i].ask, "") ?? steps[i].ask;
                }
                // 12-13 (QX-U r3): The marker and text both convey the current stage. 建议
                float y = (7 + i*6)*g;
                Chip(tower, $"{i+1}　{steps[i].title}", i < (w?.lighthouseStep ?? 0) ? LeafTint : Picked, 36*g, 5*g).TopL(3*g, y, 36*g, 5*g);
                Single(Label(tower, info, FsSub, Ink, true, TextAlignmentOptions.Left)).TopL(41*g, y, list.rect.width - 44*g, 5*g);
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
            bool bridge = s.world?.bridge == true;
            bool ali = s.town != null && Town.QuestState(s, "ali_wood") == "done";
            // 12-13 (QX-U r3): Keep the prerequisite directly above the bridge materials.
            ProjectRow(list, "item_wood", bridge ? "小镇的桥已修好" : "修好小镇的桥",
                bridge ? "过桥去北边的灯塔" : ali ? "阿栗的委托已完成" : "先完成阿栗的「工坊的木料」",
                bridge ? null : Progress.BridgeCost, bridge ? "去灯塔" : "去看看",
                () => { if (bridge) ToTower(); else Open("repair"); }, true, true);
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
            TowerSteps(list);
        }

        // 12-13 (QX-U r2): 前置未达成时直接说明原因，扩建只检查家园与材料。 建议
        void FillBuild(string title, Progress.Cost cost, string about, Func<Progress.BuildResult> act, bool done)
        {
            var s = session.S;
            bool bridge = openPanel == "repair";
            // 12-13 (QX-U r3): Fit a single plan or a plan and its lighthouse card. 建议
            var b = NewBox(title, new Vector2(156 * GridStep, Mathf.Max(ControlSize, 12*GridStep) +
                Mathf.Max(ControlSize, 19*GridStep) + (bridge ? 32 : 5)*GridStep));
            var list = List(b, Mathf.Max(ControlSize, 12 * GridStep));
            if (done)
            {
                // 12-13 (QX-U r3): The completed project keeps its illustration and the bridge route.
                ProjectRow(list, bridge ? "item_wood" : "item_seed_carrot", "已经完成了", about, null,
                    bridge ? "去灯塔" : null, ToTower, true, true);
            }
            else
            {
                bool ready = bridge ? s.town != null && Town.QuestState(s, "ali_wood") == "done" : s.player.area == "home";
                // 12-13 (QX-U r3): Use the same material layout at confirmation.
                ProjectRow(list, bridge ? "item_wood" : "item_seed_carrot",
                    ready ? about : bridge ? "先完成阿栗的「工坊的木料」" : "请先回家园扩建", null, cost, "开工", () =>
                {
                    var r = act();
                    session.Say(r.ok ? "完成了！" : r.reason == "ali" ? "先完成阿栗的「工坊的木料」" :
                        r.reason == "away" ? "要在家园才能扩建" : "材料还不够");
                    session.AfterAction();
                }, ready && Progress.MissingFor(s, cost).Count == 0, true);
            }
            if (bridge) TowerSteps(list);
        }

    }
}
