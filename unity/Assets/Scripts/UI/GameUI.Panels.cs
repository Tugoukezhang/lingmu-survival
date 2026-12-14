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
        void FillWorks()
        {
            var s = session.S;
            // 12-12 (QT, precision round): Reserve one uninterrupted row for up to four live costs and preserve the bridge preview even with missing stock. 建议
            // 12-13 (QW, owner feedback): 工作台统一列表边距和材料行，开工键独占底行。 建议
            var b = NewBox("阿栗的工作台", new Vector2(156 * GridStep, 76 * GridStep));
            var list = List(b, 12 * GridStep);
            bool bridge = s.world?.bridge ?? false;
            Row(list, "item_wood", "修好小镇的桥", bridge ? "已经修好了，每天去桥头祈愿吧" : null, bridge ? null : Progress.BridgeCost, bridge ? null : "去看看", !bridge, () => Open("repair"));
            foreach (var up in ToolUpgrades.All)
            {
                bool done = ToolUpgrades.Has(s, up.id), hasTool = Inventory.CountOf(s.inventory, up.tool) > 0;
                // 12-12 (QT, precision round): Keep the original no-tool hint and pass actual costs to the paper chips. 建议
                string detail = done ? "已经升级好了" : !hasTool ? $"先要有{GameData.Item(up.tool).name}" : null;
                string id = up.id, name = up.name;
                Row(list, up.tool, $"{up.name} · {up.about}", detail, done || !hasTool ? null : up.cost, done ? null : "升级", !done && hasTool && Progress.MissingFor(s, up.cost).Count == 0, () =>
                {
                    var r = ToolUpgrades.Buy(s, id);
                    if (r.ok) { GameAudio.Play("craft"); session.Save(); }
                    session.Say(r.ok ? $"阿栗：{name}打好了！" : "材料还不够");
                    session.AfterAction();
                });
            }
        }

        void FillBuild(string title, Progress.Cost cost, string about, Func<Progress.BuildResult> act, bool done)
        {
            var s = session.S;
            // 12-12 (QT, precision round): Carry the same supply chips into the project page, preserving conditions and callback. 建议
            // 12-13 (QW, owner feedback): 工作台统一列表边距和材料行，开工键独占底行。 建议
            var b = NewBox(title, new Vector2(120 * GridStep, 52 * GridStep));
            var miss = Progress.MissingFor(s, cost);
            // 12-13 (QW, owner feedback): 工作台统一列表边距和材料行，开工键独占底行。 建议
            var plan = SubPanel(b, "plan").TopL(4 * GridStep, 12 * GridStep, 112 * GridStep, done ? 36 * GridStep : 21 * GridStep);
            Label(plan, done ? "已经完成了！" : about, FsBody, Ink, true).TopL(3 * GridStep, done ? 14 * GridStep : 2 * GridStep, 106 * GridStep, 7 * GridStep);
            if (!done) WorkCosts(Rect("materials", plan).TopL(4 * GridStep, 11 * GridStep, 104 * GridStep, 6 * GridStep), cost, 104 * GridStep);
            if (done) return;
            // 12-12 (QT, precision round): Use the standard action type and touch height. 建议
            // 12-13 (QW, owner feedback): 工作台统一列表边距和材料行，开工键独占底行。 建议
            var go = Button(b, "开工", Yellow, WoodDark, FsHeading, () => { var r = act(); session.Say(r.ok ? "完成了！" : r.reason == "ali" ? "要先完成阿栗的「工坊的木料」，他才肯帮忙" : r.reason == "away" ? "要在家园才能扩建" : "材料还不够"); session.AfterAction(); });
            ((RectTransform)go.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 4 * GridStep), new Vector2(36 * GridStep, Target));
            go.interactable = miss.Count == 0;
        }

    }
}
