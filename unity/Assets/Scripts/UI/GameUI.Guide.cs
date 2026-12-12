using System.Collections.Generic;
using Lingmu.Game;
using Lingmu.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public partial class GameUI
    {
        static string followGoal;
        static int warnedDay = -1;
        static bool followShip;
        RectTransform goalMarker, goalArrow, nightStrip, duskActions, bagCell, flyLayer;
        TextMeshProUGUI nightText;
        GoalView goal;
        Vector3? goalAt;
        SpriteRenderer ring;
        float stripUntil, bagPunch = -9;
        static readonly Color goldDistance = Hex("784811");

        void BuildGuide()
        {
            KitClick(goalCard.GetComponent<Image>(), () => Open("goals"));
            flyLayer = Rect("world marks", hudRoot).Fill(); flyLayer.SetAsFirstSibling();
            goalMarker = Rect("goal mark", flyLayer).Dock(0, 0, .5f, 0, 0, 0, 65, 65);
            var mk = KitImage(goalMarker, "quest_mark", 65); mk.rectTransform.Fill(); UiMotion.Bob(mk, 5, .8f);
            goalArrow = Panel(flyLayer, "goal arrow", Yellow, Pointer, false).Dock(0, 0, .5f, .5f, 0, 0, 78, 78);
            KitImage(goalArrow, "quest_mark", 36).Middle(-8, 0, 36, 36);
            goalMarker.gameObject.SetActive(false); goalArrow.gameObject.SetActive(false);
            var rg = new GameObject("action ring"); ring = rg.AddComponent<SpriteRenderer>();
            ring.sprite = GroundRing; ring.color = Hex("ffe29b", .89f); ring.sortingOrder = 50;
            rg.transform.rotation = Quaternion.Euler(90, 0, 0); rg.SetActive(false);

            // 建议：角标与时钟隔 8，宽 344、高 46；傍晚的两个原有快捷入口摆在角标下方。
            nightStrip = Panel(statusRt, "fog strip", Cream, Capsule, false).Dock(1, 1, 0, 1, 8, 0, 344, 46);
            nightText = Single(Label(nightStrip, "", FsMin, WoodDark, true)); nightText.Pad(8, 0, 8, 0);
            duskActions = Rect("dusk actions", nightStrip).Dock(0, 0, 0, 1, 0, 0, 344, TouchMin);
            var go = Button(duskActions, "指路回飞艇", Picked, WoodDark, FsMin, () =>
            { followShip = true; nightStrip.gameObject.SetActive(false); RefreshGoal(); }, Capsule);
            go.TopL(0, 0, 152, TouchMin);
            Button(duskActions, "扎营", Cream, WoodDark, FsMin, () =>
            { nightStrip.gameObject.SetActive(false); CampHere(); }, Capsule).TopR(0, 0, 152, TouchMin);
            nightStrip.gameObject.SetActive(false);
            if (session.S.player.area != "expedition") followShip = false;
            HomeArea.SeedPickRequested = OnSeedPickRequested;
            BuildFeed(); session.ItemGained += OnItemGained; RenderMinimap();
        }
        void OnSeedPickRequested(HomeArea home, Spot plot) { if (this) ShowSeedPicker(home, plot); }
        void CampHere()
        {
            if (session.Area is ExpeditionArea ex && Inventory.CountOf(session.S.inventory, "item_campfire") > 0) ex.PlaceCampfireNear();
            else Open("craft");
        }
        void RefreshGoal()
        {
            var s = session.S;
            goal = Goals.Pick(s, followGoal);
            if (followShip && s.player.area == "expedition")
                goal = new GoalView { id = "ship", text = "沿路回到飞艇", line = "guide", area = "expedition", place = "airship" };
            goalAt = null; goalCard.gameObject.SetActive(goal != null);
            if (goal == null) return;
            var area = session.Area;
            bool here = area && goal.area == area.Id;
            string place = here ? goal.place : Goals.Exit(area?.Id, goal.area);
            if (area && session.player && place != null)
                goalAt = area.FindPlace(place == "bridge" && here && area.Id == "town" ? "north" : place, session.player.position);
            if (goal.area != null && area && !here)
            {
                goalText.text = place switch
                {
                    "dock" => spot?.kind == "dock" ? "登艇去远征岛" : "前往飞艇码头",
                    "bridge" => "过吊桥去风铃小镇", "airship" => "坐飞艇回家园",
                    "door" when area.Id == "home" => "走进小屋",
                    // 12-05 (review): in the cottage the next step is the door out, not "go home" — you are home
                    "door" => "出门到院子里", _ => "先回家园"
                };
                return;
            }
            goalText.text = goal.id switch
            {
                "guide:depart" => spot?.kind == "dock" ? "登艇去远征岛" : "前往飞艇码头",
                "guide:catch" => spot?.kind == "throw" ? "向野生伙伴扔网" : "从背后靠近野生伙伴",
                "guide:gather" => $"在岛上采集（{Mathf.Clamp(Guide.Stat(s, "gather"), 0, 3)}/3）",
                "guide:axe" => "打开制作，做一把石斧", "guide:care_pet" => "打开伙伴页，照顾一位伙伴",
                "guide:return" => "坐飞艇回家，或在营火边过夜", "guide:sleep" => "回帐篷睡觉",
                "guide:till" => "在农田开垦一块地", "guide:plant" => "在耕地上播种",
                "guide:water" => "给作物浇水", "guide:ship" => "把收成放入出货箱",
                "guide:storage" => "把一件材料存入仓库", "guide:buy_book" => "在杂货铺买本技能书",
                "guide:decorate" => "在布置板摆一件家具",
                "main:town" or "main:cozy" => "和铃奶奶聊聊", "main:explore" => "寻找野生伙伴",
                _ => goal.text
            };
        }

        // 12-12 (QR, review round 9): Measure on text or size changes only. Reserve space for the marker, padding and a second line. 建议
        string goalFitted;
        float goalScale;
        void FitGoalCard()
        {
            if (!goalCard || (goalText.text == goalFitted && goalScale == TextScale)) return;
            goalFitted = goalText.text; goalScale = TextScale;
            goalText.enableAutoSizing = true; goalText.fontSizeMin = FsMin; goalText.fontSizeMax = FsSub * goalScale;
            float line = string.IsNullOrEmpty(goalFitted) ? 0 : goalText.GetPreferredValues(goalFitted, 9999, 96).x;
            goalCard.sizeDelta = new Vector2(Mathf.Clamp(line + 112, 262, 536), line > 424 ? 116 : 88);
        }

        void UpdateGuide()
        {
            // 12-12 (QR, review round 9): Project world marks after the camera moves. Card fitting now runs in Update. 建议
            var cam = Camera.main;
            bool show = openPanel == null && session.Battle == null && goalAt.HasValue && cam && session.player;
            if (show)
            {
                var target = goalAt.Value; var d = target - session.player.position;
                float dist = new Vector2(d.x, d.z).magnitude;
                show = dist > 2.5f;
                if (show) PlaceMarker(cam, target + Vector3.up * 2.2f);
            }
            if (!show) { goalMarker.gameObject.SetActive(false); goalArrow.gameObject.SetActive(false); }
            bool on = openPanel == null && spot != null && spot.pos != Vector3.zero && session.Battle == null;
            ring.gameObject.SetActive(on);
            if (on)
            {
                var at = spot.pos + Vector3.up * .06f; float size = 1.5f + .065f * Mathf.Sin(Time.unscaledTime * 4);
                Lingmu.World.OutdoorFixture.FitDeck(ref at, ref size, .48f);   // 12-07: stays on a dock's boards
                ring.transform.position = at;
                ring.transform.localScale = Vector3.one * size;
            }
            if (duskActions.gameObject.activeSelf && Time.unscaledTime > stripUntil) nightStrip.gameObject.SetActive(false);
            UpdateSeedPicker();
        }
        void PlaceMarker(Camera cam, Vector3 world)
        {
            var sp = cam.WorldToScreenPoint(world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(flyLayer, sp, null, out var local);
            var size = flyLayer.rect.size; local -= flyLayer.rect.min;
            if (sp.z < 0) local = size - local;
            const float inset = 103;
            bool inside = sp.z > 0 && local.x > inset && local.x < size.x - inset && local.y > inset && local.y < size.y - inset;
            if (inside && orbit && orbit.HidesAnchor(world)) inside = false;
            if (inside && labelLayer)
            {
                var head = HeadRect(cam, session.player.position);
                if (new UnityEngine.Rect(local.x - 34, local.y - 6, 68, 77).Overlaps(head))
                    local.y = Mathf.Min(size.y - inset, head.yMax + 12);
            }
            goalMarker.gameObject.SetActive(inside); goalArrow.gameObject.SetActive(!inside);
            if (inside) { goalMarker.anchoredPosition = BelowToasts(local, 34, 6, 71); return; }
            var c = size * .5f; var d = local - c; if (d.sqrMagnitude < 1) d = Vector2.up;
            float t = Mathf.Min((c.x - inset) / Mathf.Max(.0001f, Mathf.Abs(d.x)), (c.y - inset) / Mathf.Max(.0001f, Mathf.Abs(d.y)));
            goalArrow.anchoredPosition = BelowToasts(c + d * t, 39, 39, 39);
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            goalArrow.localEulerAngles = new Vector3(0, 0, angle); goalArrow.GetChild(0).localEulerAngles = new Vector3(0, 0, -angle);
        }
        // 12-08 (QO, Antigravity round 7 #8: "the 起雾了 capsule's lower edge is covered by the yellow ! pointer"): the goal
        // marker and the edge arrow step down under the fog strip and any toast that is showing (both hang from the top).
        // `at` is in flyLayer units from its lower-left corner; half-width, and the reach below and above that point
        static readonly Vector3[] toastCorners = new Vector3[4];
        Vector2 BelowToasts(Vector2 at, float half, float below, float above)
        {
            foreach (var toast in toasts)
                if (!toast.g || toast.g.alpha > .02f) at = BelowStrip(toast.r, at, half, below, above);
            return BelowStrip(nightStrip, at, half, below, above);
        }
        Vector2 BelowStrip(RectTransform strip, Vector2 at, float half, float below, float above)
        {
            if (!strip || !strip.gameObject.activeInHierarchy) return at;
            strip.GetWorldCorners(toastCorners);
            Vector2 lo = flyLayer.InverseTransformPoint(toastCorners[0]), hi = lo;
            for (int i = 1; i < 4; i++) { Vector2 q = flyLayer.InverseTransformPoint(toastCorners[i]); lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
            lo -= flyLayer.rect.min; hi -= flyLayer.rect.min;
            if (at.x + half > lo.x && at.x - half < hi.x && at.y + above > lo.y - 4 && at.y - below < hi.y)
                at.y = Mathf.Max(below + 8, lo.y - 4 - above);
            return at;
        }

        void CheckFog()
        {
            var s = session.S;
            if (s.player.area != "expedition" || !(session.Area is ExpeditionArea ex) || !session.player)
            { nightStrip.gameObject.SetActive(false); clockText.color = WoodDark; return; }
            bool fog = Night.IsFoggy(s.clock);
            clockText.color = !fog && (s.clock >= 19 * 60 || s.clock < GameTime.DayStart) ? goldDistance : WoodDark;
            if (fog)
            {
                nightText.text = Guide.FogTip; duskActions.gameObject.SetActive(false);
                nightStrip.gameObject.SetActive(session.Battle == null); return;
            }
            if (!duskActions.gameObject.activeSelf) nightStrip.gameObject.SetActive(false);
            if (warnedDay == s.day || s.clock < 12 * 60 || session.Battle != null || openPanel != null) return;
            var ship = ex.FindPlace("airship", session.player.position) ?? session.player.position;
            float metres = Vector3.Distance(ship, session.player.position);
            float pace = mover ? mover.speed : 170f / 48;
            int walk = Mathf.CeilToInt(metres * 1.4f / Mathf.Max(.1f, pace) / Mathf.Max(.001f, (float)GameTime.MsPerGameMin / 1000f));
            if (s.clock < Mathf.Min(19 * 60, GameTime.NightStart - 30 - walk)) return;
            warnedDay = s.day;
            nightText.text = "薄暮 · 20:00 起雾"; duskActions.gameObject.SetActive(true);
            nightStrip.gameObject.SetActive(true); stripUntil = Time.unscaledTime + 14;
        }

        void FillGoals()
        {
            var s = session.S; var all = Goals.All(s);
            var cur = goal ?? Goals.Pick(s, followGoal);
            if (cur != null && !all.Exists(g => g.id == cur.id)) all.Insert(0, cur);
            bool photo = s.world?.endingPhotoJpeg != null;
            // 12-12 (QR, review round 9): Size the goals sheet for the new two-line rows. 建议
            var b = NewBox("现在可以做", new Vector2(1180, Mathf.Min(916, 194 + Mathf.Max(1, all.Count) * 158 + (photo ? TouchMin : 0))));
            var list = List(b, 108);
            if (photo)
            {
                var link = Button(list, EndingLines.Text.photo_card.title, Cream, WoodDark, FsBody, () => Open("endingPhoto"), FlatSmall);
                ((RectTransform)link.transform).sizeDelta = new Vector2(0, TouchMin);
            }
            if (all.Count == 0) { Label(list, "今天的事都做完了，随便逛逛吧", FsBody, Ink).rectTransform.sizeDelta = new Vector2(0, 100); return; }
            foreach (var g in all)
            {
                bool on = cur != null && cur.id == g.id;
                var row = SubPanel(list, "goal", on ? Hex("f4e9cc") : Color.white).rectTransform;
                // 12-12 (QR, review round 9): Separate action rows and centre category chips. 建议
                row.sizeDelta = new Vector2(0, 146);
                Chip(row, Goals.LineNames[g.line], g.line == "daily" ? Sky : g.line == "town" ? Hex("d1dfc4") : Picked, 112, 50).TopL(20, 48, 112, 50);
                var instruction = g.id == "guide:return" ? "坐飞艇回家，或在营火边过夜" : g.text.Replace("点右上「", "从「更多」打开「");
                // 12-12 (QR, review round 9): Emphasise the tracked step and keep the location on its own baseline. 建议
                Label(row, instruction + (g.have >= 0 ? $"（{g.have}/{g.need}）" : ""), FsSub, Ink, on, TextAlignmentOptions.Left).Pad(150, 52, 228, 8);
                string where = g.area == null ? "在面板里做" : g.area == session.Area?.Id ? "就在这个岛" : "在" + Goals.AreaName(g.area);
                Label(row, where, FsMin, Muted, false, TextAlignmentOptions.Left).LowL(150, 10, 420, 40);
                if (g.area == null)
                {
                    var captured = g;
                    // 12-12 (QR, review round 9): Align the current state with the full-size track buttons. 建议
                    Button(row, "看看", Yellow, WoodDark, FsSub, () => OpenGoalPanel(captured)).TopR(16, 29, 184, TouchMin);
                }
                else if (on) Label(row, "正在指路", FsMin, GrassDark, true).TopR(18, 45, 177, 56);
                else
                {
                    string id = g.id;
                    Button(row, "指路", Yellow, WoodDark, FsSub,
                        () => { followGoal = id; followShip = false; Close(); RefreshGoal(); }).TopR(16, 29, 184, TouchMin);
                }
            }
        }
        void OpenGoalPanel(GoalView g)
        {
            followGoal = g.id; followShip = false;
            string p = g.panel;
            if (string.IsNullOrEmpty(p))
            {
                p = g.id.Contains("craft") || g.id.EndsWith(":axe") ? "craft"
                    : g.id.Contains("feed") || g.id.Contains("pet") || g.id.EndsWith(":care_pet") ? "pets"
                    : g.id.Contains("shop") || g.id.Contains("book") ? "shop"
                    : g.id.Contains("storage") ? "storage"
                    : g.id.Contains("ship") ? "ship"
                    : g.id.Contains("decorate") ? "decorate"
                    : g.id.Contains("seed") ? "seeds"
                    : "bag";
            }
            if (p == "pets") OpenParty("care");
            else Open(p);
        }
        void UpdateFlying()
        {
            UpdateFeed();
            if (bagPunch >= 0)
            {
                float t = (Time.unscaledTime - bagPunch) / .23f;
                // 12-12 (QR, review round 9): Pulse only the bag graphic so a pickup cannot fight its press scale. 建议
                bagCell.Find("disc").localScale = Vector3.one * Mathf.Lerp(1.09f, 1, t);
                if (t >= 1) bagPunch = -9;
            }
        }
    }
}
