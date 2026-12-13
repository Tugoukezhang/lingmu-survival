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

        public void OpenNpc(string npc)
        {
            // 12-13 (QU, review round 10): Measure the actual increase because the daily award can reach the friendship cap. 建议
            int before = Town.FriendOf(session.S, npc);
            var r = Town.Talk(session.S, npc);
            int gain = Town.FriendOf(session.S, npc) - before;
            talkNpc = npc; talkLine = r.line; npcTab = "talk";
            if (r.present != null && !r.present.full) session.Say($"收到礼物：" + string.Join("、", r.present.items.Select(kv => $"{GameData.Item(kv.Key).name} ×{kv.Value}")));
            if (r.present != null && r.present.full) session.Say("背包满了，礼物下次再给你");
            session.AfterAction();
            // 12-13 (QU, review round 10): Only the new conversation consumes this gain. Fall back if Open could not show the row. 建议
            pendingTalkGain = gain;
            Open("npc:" + npc);
            if (pendingTalkGain > 0)
            {
                pendingTalkGain = 0;
                session.Say($"{GameData.Npcs[npc].name}好感 +{gain}");
                if (toasts.Count > 0) Lingmu.World.GameplayFx.Celebrate(toasts[toasts.Count - 1].r);
            }
        }

        // ---------- building ----------
        // WP-2B: Ali's workbench in town - the bridge while it's broken, then the copper hoe and watering can
        void FillWorks()
        {
            var s = session.S;
            // 12-12 (QT, precision round): Reserve one uninterrupted row for up to four live costs and preserve the bridge preview even with missing stock. 建议
            var b = NewBox("阿栗的工作台", new Vector2(1480, 728));
            var list = List(b, 110);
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
            var b = NewBox(title, new Vector2(1140, 488));
            var miss = Progress.MissingFor(s, cost);
            var plan = SubPanel(b, "plan").TopL(38, 114, 1064, done ? 298 : 188);
            Label(plan, done ? "已经完成了！" : about, FsBody, Ink, true).TopL(24, done ? 100 : 18, 1016, 64);
            if (!done) WorkCosts(Rect("materials", plan).TopL(32, 98, 1000, 56), cost, 1000);
            if (done) return;
            // 12-12 (QT, precision round): Use the standard action type and touch height. 建议
            var go = Button(b, "开工", Yellow, WoodDark, FsTitle, () => { var r = act(); session.Say(r.ok ? "完成了！" : r.reason == "ali" ? "要先完成阿栗的「工坊的木料」，他才肯帮忙" : r.reason == "away" ? "要在家园才能扩建" : "材料还不够"); session.AfterAction(); });
            ((RectTransform)go.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(352, Target));
            go.interactable = miss.Count == 0;
        }

    }
}
