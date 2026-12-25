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
        TextMeshProUGUI nightText, edgeName;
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
            var badge = Panel(goalArrow, "target", Cream, FlatCircle, false).Middle(-10, 0, 58, 58);
            edgeName = Single(Label(badge, "", FsMin, WoodDark, true));
            edgeName.Middle(0, 0, 51, 36);
            goalMarker.gameObject.SetActive(false); goalArrow.gameObject.SetActive(false);
            var rg = new GameObject("action ring"); ring = rg.AddComponent<SpriteRenderer>();
            ring.sprite = GroundRing; ring.color = Hex("ffe29b", .89f); ring.sortingOrder = 50;
            rg.transform.rotation = Quaternion.Euler(90, 0, 0); rg.SetActive(false);

            // 12-12 (QT, precision round): Keep dusk copy on cocoa, with more width for the five-character return action. 建议
            // 12-13 (QW, owner feedback): 给任务条留出展开读数的高度，追踪印章不再挤压正文。 建议
            nightStrip = Panel(statusRt, "fog strip", FieldGlass, Capsule, false).Dock(1, 1, 0, 1, GridStep, 0, 36 * GridStep, 5 * GridStep);
            nightText = Single(Label(nightStrip, "", FsMin, Ivory, true)); nightText.Pad(8, 0, 8, 0);
            // 12-13 (QW, owner feedback): 给任务条留出展开读数的高度，追踪印章不再挤压正文。 建议
            duskActions = Rect("dusk actions", nightStrip).Dock(0, 0, 0, 1, 0, -GridStep, 36 * GridStep, Target);
            var go = Button(duskActions, "指路回飞艇", Grass, WoodDark, FsSub, () =>
            { followShip = true; nightStrip.gameObject.SetActive(false); RefreshGoal(); }, Capsule);
            // 12-13 (QW, owner feedback): 给任务条留出展开读数的高度，追踪印章不再挤压正文。 建议
            go.TopL(0, 0, 20 * GridStep, Target);
            // 12-13 (QW, owner feedback): 给任务条留出展开读数的高度，追踪印章不再挤压正文。 建议
            Button(duskActions, "扎营", Cream, WoodDark, FsMin, () =>
            { nightStrip.gameObject.SetActive(false); CampHere(); }, Capsule).TopR(0, 0, 14 * GridStep, Target);
            nightStrip.gameObject.SetActive(false);
            if (session.S.player.area != "expedition") followShip = false;
            HomeArea.SeedPickRequested = OnSeedPickRequested;
            BuildFeed(); session.ItemGained += OnItemGained; session.FishLanded += OnFishLanded; RenderMinimap();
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
            if (followGoal != null && goal?.id != followGoal) followGoal = null;
            if (followShip && s.player.area == "expedition")
                goal = new GoalView { id = "ship", text = "沿路回到飞艇", line = "guide", area = "expedition", place = "airship" };
            goalAt = null; goalCard.gameObject.SetActive(goal != null);
            if (goal == null) return;
            var area = session.Area;
            bool here = area && goal.area == area.Id;
            string place = here ? goal.place : Goals.Exit(area?.Id, goal.area);
            edgeName.text = place switch
            {
                "lighthouse" => "灯塔", "north" => "北桥", "dock" => "码头", "airship" => "飞艇",
                "bridge" => "小镇", "home" => "家园", "door" => here || area?.Id == "home" ? "小屋" : "院子",
                "npc:ali" => "阿栗", "npc:lumi" => "露米", "npc:granny" => "奶奶",
                "storage" => "仓库", "ship" => "出货", "gather" => "采集", "wild" => "野宠",
                "expand" => "扩田", "decorate" => "布置", "tent" => "帐篷", "chest" => "宝箱",
                "fountain" => "喷泉", "basket" => "果蔬", "npc" => "居民",
                _ => place?.StartsWith("plot:") == true ? "农田" : "目标"
            };
            if (area && session.player && place != null)
                goalAt = area.FindPlace(place == "bridge" && here && area.Id == "town" ? "north" : place, session.player.position);
            if (goal.area != null && area && !here)
            {
                goalText.text = place switch
                {
                    "dock" => spot?.kind == "dock" ? "登艇去远征岛" : "前往飞艇码头",
                    "bridge" when goal.place == "lighthouse" && s.world?.lighthouseLit == true => "19:00 到午夜 · 去小镇灯塔",
                    "bridge" when goal.place == "lighthouse" => "去小镇灯塔 · " + goal.text.Replace("灯塔 · ", "").Replace("去灯塔", ""),
                    "bridge" when goal.id == "main:bridge" => goal.text,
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
                // 12-13 (QX-S, save/flow): Read the same capped counter that actually advances the guide.
                "guide:gather" => $"在岛上采集（{goal.have}/{goal.need}）",
                "guide:axe" => "打开制作，做一把石斧", "guide:care_pet" => "打开伙伴页，照顾一位伙伴",
                "guide:return" => "坐飞艇回家，或在营火边过夜", "guide:sleep" => "回帐篷睡觉",
                "guide:till" => "在农田开垦一块地", "guide:plant" => "在耕地上播种",
                "guide:water" => "给作物浇水", "guide:ship" => "把收成放入出货箱",
                "guide:storage" => "把一件材料存入仓库", "guide:buy_book" => "在杂货铺买本技能书",
                "guide:decorate" => "在布置板摆一件家具",
                "main:lighthouse" when spot?.kind == "lighthouse" && spot.verb == "驱散浓雾" => "午夜前开启灯塔挑战",
                "main:lighthouse" when here && spot?.kind == "north" => "再靠近北桥头，操作灯塔",
                "main:lighthouse" when here && s.world?.lighthouseLit == true =>
                    Lighthouse.CanStart(s) ? "在北桥头驱散浓雾" : "19:00 后到北桥头驱散浓雾",
                "main:lighthouse" when here => "北桥头 · " + goal.text.Replace("灯塔 · ", ""),
                "main:town" or "main:cozy" => "和铃奶奶聊聊", "main:explore" => "寻找野生伙伴",
                _ => goal.text
            };
        }

        // 12-12 (QR, review round 9): Measure on text or size changes only. Reserve space for the marker, padding and a second line. 建议
        string goalFitted;
        float goalScale;
        void FitGoalCard()
        {
            // 12-12 (QT, precision round): Refit when the dream strip appears or expires, even if the quest stays the same. 建议
            // 12-13 (QW, owner feedback): 给任务条留出展开读数的高度，追踪印章不再挤压正文。 建议
            if (!goalCard || (goalText.text == goalFitted && goalScale == TextScale &&
                (goalCard.anchoredPosition.y < -26 * GridStep) == dreamChip.gameObject.activeSelf)) return;
            goalFitted = goalText.text; goalScale = TextScale;
            goalText.enableAutoSizing = true; goalText.fontSizeMin = FsMin; goalText.fontSizeMax = FsSub * goalScale;
            float line = string.IsNullOrEmpty(goalFitted) ? 0 : goalText.GetPreferredValues(goalFitted, 9999, 96).x;
            // 12-12 (QT, precision round): Keep the floating seal clear of conditional status readings. 建议
            // 12-13 (QW, owner feedback): 给任务条留出展开读数的高度，追踪印章不再挤压正文。 建议
            goalCard.sizeDelta = new Vector2(Mathf.Clamp(GridCeil(line + 11 * GridStep), 26 * GridStep, 56 * GridStep), line > 45 * GridStep ? 12 * GridStep : 9 * GridStep);
            goalCard.anchoredPosition = new Vector2(7 * GridStep, dreamChip.gameObject.activeSelf ? -28 * GridStep : -24 * GridStep);
        }

        // 12-12 (QS, review round 10): Project only the quest marker in Update, after the orbit and control layout.
        void UpdateGoalMarker()
        {
            var cam = Camera.main;
            bool show = openPanel == null && session.Battle == null && goalAt.HasValue && cam && session.player;
            if (show)
            {
                var target = goalAt.Value; var d = target - session.player.position;
                float dist = new Vector2(d.x, d.z).magnitude;
                show = dist > 2.5f;
                if (show)
                {
                    if (goal?.place == "lighthouse" && session.Area is TownArea town)
                        PlaceMarker(cam, town.TowerFoot + Vector3.up * (Lingmu.World.LighthouseView.ModelHeight + .18f));
                    else PlaceMarker(cam, target + Vector3.up * 2.2f);
                }
            }
            if (!show) { goalMarker.gameObject.SetActive(false); goalArrow.gameObject.SetActive(false); }
        }

        // 12-12 (QS, review round 10): Keep action-ring and seed picker timing unchanged.
        void UpdateGuide()
        {
            bool on = openPanel == null && spot != null && spot.pos != Vector3.zero && session.Battle == null;
            if (on && spot.kind == "fish" && spot.verb != "钓鱼") on = false;   // 12-25 (Claude): the float, its line and the shadow are the cue now
            ring.gameObject.SetActive(on);
            if (on)
            {
                var at = spot.pos + Vector3.up * .06f; float size = 1.5f + .065f * Mathf.Sin(Time.unscaledTime * 4);
                // 12-13 (QV merge review): a 1.5 m ring spilled over the neighbouring plots. A plot ring stays inside its own 1 m tile. 建议
                if (spot.kind == "plot") { at.y += .02f; size = .88f + .04f * Mathf.Sin(Time.unscaledTime * 4); }
                else if (session.Area is TownArea town && spot.kind is "north" or "lighthouse")
                {
                    // Keep each cue above the paving on its own side of the interaction boundary.
                    at = (spot.kind == "lighthouse" ? town.BridgeApproach : spot.pos + Vector3.back * .52f) + Vector3.up * .1f;
                    size *= .67f;
                }
                else Lingmu.World.OutdoorFixture.FitDeck(ref at, ref size, .48f);   // 12-07: stays on a dock's boards
                ring.transform.position = at;
                ring.transform.localScale = Vector3.one * size;
            }
            // 12-13 (QW, owner feedback): 黄昏提示和截图同步计时。 建议
            if (duskActions.gameObject.activeSelf && Time.time > stripUntil) nightStrip.gameObject.SetActive(false);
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
            // 12-12 (QS, review round 10): Give the moving thumb and the active button 20 physical pixels, including the knob and hint. 建议
            float gap = 20f / Mathf.Max(.001f, canvas.scaleFactor);
            var stick = ControlBounds(joyBase, joyKnob, gap);
            var action = ControlBounds(actionBtn.transform as RectTransform, actionHint, gap);
            // 12-12 (QS, review round 10): At dusk the two extra action keys hang below the strip's own bounds.
            var shortcuts = ControlBounds(duskActions, null, gap);
            if (inside)
            {
                var mark = BelowToasts(local, 34, 6, 71);
                var box = new UnityEngine.Rect(mark.x - 34, mark.y - 6, 68, 77);
                inside = !box.Overlaps(stick) && !box.Overlaps(action) && !box.Overlaps(shortcuts);
                if (inside) goalMarker.anchoredPosition = mark;
            }
            goalMarker.gameObject.SetActive(inside); goalArrow.gameObject.SetActive(!inside);
            if (inside) return;
            var c = size * .5f; var d = local - c; if (d.sqrMagnitude < 1) d = Vector2.up;
            // 12-12 (QS, review round 10): Slide on the hit edge, keeping the arrow aimed along the original bearing. 建议
            float tx = (c.x - inset) / Mathf.Max(.0001f, Mathf.Abs(d.x)), ty = (c.y - inset) / Mathf.Max(.0001f, Mathf.Abs(d.y));
            float radius = goalArrow.rect.width * .5f;
            var at = c + d * Mathf.Min(tx, ty);
            // 12-12 (QS, review round 10): Try both directions along the edge. A floating thumb may join either button group. 建议
            void AvoidControls()
            {
                int axis = ty <= tx ? 0 : 1, cross = 1 - axis;
                float lo = at[axis], hi = lo;
                void Skip(UnityEngine.Rect rect)
                {
                    if (rect.width <= 0 || at[cross] + radius <= rect.min[cross] || at[cross] - radius >= rect.max[cross]) return;
                    float a = rect.min[axis] - radius, b = rect.max[axis] + radius;
                    if (lo > a && lo < b) lo = a;
                    if (hi > a && hi < b) hi = b;
                }
                Skip(stick); Skip(action); Skip(shortcuts); Skip(stick);
                at[axis] = lo < inset || (hi <= size[axis] - inset && hi - at[axis] < at[axis] - lo) ? hi : lo;
            }
            AvoidControls();
            // 12-12 (QS, review round 10): A toast can push the arrow back over a thumb dragged high on the screen.
            var clear = BelowToasts(at, radius, radius, radius);
            if (clear != at) { at = clear; AvoidControls(); }
            goalArrow.anchoredPosition = at;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            goalArrow.localEulerAngles = new Vector3(0, 0, angle); edgeName.rectTransform.localEulerAngles = new Vector3(0, 0, -angle);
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
        // 12-12 (QS, review round 10): Measure controls and toasts in the same safe-area coordinates, including press scale.
        UnityEngine.Rect FlyBounds(RectTransform strip)
        {
            strip.GetWorldCorners(toastCorners);
            Vector2 lo = flyLayer.InverseTransformPoint(toastCorners[0]), hi = lo;
            for (int i = 1; i < 4; i++) { Vector2 q = flyLayer.InverseTransformPoint(toastCorners[i]); lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
            lo -= flyLayer.rect.min; hi -= flyLayer.rect.min;
            return UnityEngine.Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }
        UnityEngine.Rect ControlBounds(RectTransform control, RectTransform extra, float gap)
        {
            if (!control || !control.gameObject.activeInHierarchy) return default;
            var r = FlyBounds(control);
            if (extra && extra.gameObject.activeInHierarchy)
            {
                var e = FlyBounds(extra);
                r.min = Vector2.Min(r.min, e.min); r.max = Vector2.Max(r.max, e.max);
            }
            r.min -= Vector2.one * gap; r.max += Vector2.one * gap;
            return r;
        }
        Vector2 BelowStrip(RectTransform strip, Vector2 at, float half, float below, float above)
        {
            if (!strip || !strip.gameObject.activeInHierarchy) return at;
            var rect = FlyBounds(strip);
            var lo = rect.min; var hi = rect.max;
            if (at.x + half > lo.x && at.x - half < hi.x && at.y + above > lo.y - 4 && at.y - below < hi.y)
                at.y = Mathf.Max(below + 8, lo.y - 4 - above);
            return at;
        }

        void CheckFog()
        {
            var s = session.S;
            if (s.player.area != "expedition" || !(session.Area is ExpeditionArea ex) || !session.player)
            { nightStrip.gameObject.SetActive(false); clockText.color = Ivory; return; }
            bool fog = Night.IsFoggy(s.clock);
            clockText.color = !fog && (s.clock >= 19 * 60 || s.clock < GameTime.DayStart) ? Yellow : Ivory;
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
            // 12-13 (QW, owner feedback): 起雾提示使用游戏帧。 建议
            nightStrip.gameObject.SetActive(true); stripUntil = Time.time + 14;
        }

        void FillGoals()
        {
            var s = session.S; var all = Goals.All(s);
            var cur = goal ?? Goals.Pick(s, followGoal);
            if (cur != null && !all.Exists(g => g.id == cur.id)) all.Insert(0, cur);
            bool photo = s.world?.endingPhotoJpeg != null;
            // 12-12 (QR, review round 9): Size the goals sheet for the new two-line rows. 建议
            // 12-13 (QW, owner feedback): 将指引、地点和操作分列，长内容可换行，选中行单独强调。 建议
            var b = NewBox("现在可以做", new Vector2(124 * GridStep, Mathf.Min(96 * GridStep, 18 * GridStep + Mathf.Max(1, all.Count) * 17 * GridStep + (photo ? TouchMin : 0) + (s.world?.lighthouseLit == true ? 10 * GridStep : 0))));
            var list = List(b, 12 * GridStep);
            if (photo)
            {
                var link = Button(list, EndingLines.Text.photo_card.title, Cream, WoodDark, FsBody, () => Open("endingPhoto"));
                ((RectTransform)link.transform).sizeDelta = new Vector2(0, TouchMin);
            }
            if (s.world?.lighthouseLit == true) LampNotes(list);
            if (all.Count == 0) { Label(list, "今天的事都做完了，随便逛逛吧", FsBody, Ink).rectTransform.sizeDelta = new Vector2(0, 100); return; }
            foreach (var g in all)
            {
                bool on = cur != null && cur.id == g.id;
                // 12-12 (QT, precision round): Give the tracked goal a paper tab and the other entries oatmeal backing. 建议
                // 12-13 (QW, owner feedback): 将指引、地点和操作分列，长内容可换行，选中行单独强调。 建议
                // 12-13 (QW, owner feedback): 跟踪中的任务用浅叶纸标识。 建议
                var row = ListRow(list, "goal", 16 * GridStep, on);
                if (on) row.GetComponent<Image>().sprite = TrackedCard;
                Chip(row, Goals.LineNames[g.line], g.line == "daily" ? SeaTint : g.line == "town" ? LeafTint : Picked)
                    .TopL(2 * GridStep, 5 * GridStep, 12 * GridStep, 6 * GridStep);
                var instruction = g.id == "guide:return" ? "坐飞艇回家，或在营火边过夜" : g.text.Replace("点右上「", "从「更多」打开「");
                // 12-12 (QR, review round 9): Emphasise the tracked step and keep the location on its own baseline. 建议
                // 12-13 (QW, owner feedback): 将指引、地点和操作分列，长内容可换行，选中行单独强调。 建议
                // 12-24 (Claude): what to do and where stand together in the middle of the row; the followed one is set in the heading face. 建议
                string line = instruction + (g.have >= 0 ? $"（{g.have}/{g.need}）" : "");
                float room = list.rect.width - 40 * GridStep;
                var what = Label(row, line, FsBody, on ? WoodDark : Ink, on, TextAlignmentOptions.Left);
                float whatH = Mathf.Min(9 * GridStep, GridCeil(what.GetPreferredValues(line, room, 0).y * TextScale));
                float rowY = (15.6f * GridStep - whatH - 4.4f * GridStep) * .5f;
                what.TopL(16 * GridStep, rowY, room, whatH);
                what.enableAutoSizing = true; what.fontSizeMin = FsMin;
                string where = g.area == null ? "在面板里做" : g.area == session.Area?.Id ? "就在这个岛" : "在" + Goals.AreaName(g.area);
                // 12-13 (QW, owner feedback): 将指引、地点和操作分列，长内容可换行，选中行单独强调。 建议
                // 12-25 (Claude): and what one gets for it
                if (!string.IsNullOrEmpty(g.gift)) where += "　·　做完得" + g.gift;
                Single(Label(row, where, FsMin, Muted, false, TextAlignmentOptions.Left)).TopL(16 * GridStep, rowY + whatH, room, 4.4f * GridStep);
                if (g.area == null)
                {
                    var captured = g;
                    // 12-12 (QR, review round 9): Align the current state with the full-size track buttons. 建议
                    // 12-12 (QT, precision round): Only the tracked action receives the honey accent.
                    // 12-13 (QW, owner feedback): 将指引、地点和操作分列，长内容可换行，选中行单独强调。 建议
                    Button(row, "看看", on ? Yellow : CreamDark, WoodDark, FsSub, () => OpenGoalPanel(captured)).TopR(2 * GridStep, 2.5f * GridStep, 20 * GridStep, Target).Slim();
                }
                // 12-12 (QT, precision round): Separate the current destination from the action buttons. 建议
                // 12-13 (QW, owner feedback): 将指引、地点和操作分列，长内容可换行，选中行单独强调。 建议
                // 12-13 (QW, owner feedback): 进行中与可指路同尺寸同基线，进行中不响应点击。 建议
                else if (on)
                {
                    // 12-24 (Claude): a state, not a key: flat, without the lip of something to press. 建议
                    var active = Panel(row, "tracking", Hex("CDE6B6"), Capsule, false)
                        .TopR(2 * GridStep, 2.5f * GridStep, 20 * GridStep, Target).Slim(7 * GridStep);
                    Single(Label(active, "正在指路", FsSub, GrassDark, true)).Pad(14, 0, 14, 0);
                }
                else
                {
                    string id = g.id;
                    // 12-12 (QT, precision round): Keep alternative destinations secondary.
                    // 12-13 (QW, owner feedback): 将指引、地点和操作分列，长内容可换行，选中行单独强调。 建议
                    Button(row, "指路", CreamDark, WoodDark, FsSub,
                        () => { followGoal = id; followShip = false; Close(); RefreshGoal(); }).TopR(2 * GridStep, 2.5f * GridStep, 20 * GridStep, Target).Slim();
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
                // 12-13 (QW, owner feedback): 背包反馈与拾取提示共用计时。 建议
                float t = (Time.time - bagPunch) / .23f;
                // 12-12 (QR, review round 9): Pulse only the bag graphic so a pickup cannot fight its press scale. 建议
                bagCell.Find("disc").localScale = Vector3.one * Mathf.Lerp(1.09f, 1, t);
                if (t >= 1) bagPunch = -9;
            }
        }
    }
}
