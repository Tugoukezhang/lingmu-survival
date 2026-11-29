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
        RectTransform goalMarker, goalArrow, goalChip, nightStrip, bagCell, flyLayer;
        TextMeshProUGUI goalChipText, nightText;
        GoalView goal;
        Vector3? goalAt;
        bool goalHere;
        SpriteRenderer ring;
        float stripUntil, bagPunch = -9;
        readonly List<(RectTransform r, Vector2 from, Vector2 to, float t0)> flying = new List<(RectTransform, Vector2, Vector2, float)>();
        readonly Vector3[] bagCorners = new Vector3[4];
        static readonly Color mintDistance = Hex("466b3a"), goldDistance = Hex("9e5f14");

        void BuildGuide()
        {
            KitClick(goalCard.GetComponent<Image>(), () => Open("goals"));
            goalChip = Panel(hudRoot, "goal distance", Color.white, DarkGlass, false).TopL(82, 265, 138, 37);
            goalChipText = Single(Label(goalChip, "", FsMin, mintDistance, true)); goalChipText.Pad(9, 0, 9, 0);
            flyLayer = Rect("world marks", hudRoot).Fill(); flyLayer.SetAsFirstSibling();
            goalMarker = Rect("goal mark", flyLayer).Dock(0, 0, .5f, 0, 0, 0, 65, 65);
            var mk = KitImage(goalMarker, "quest_mark", 65); mk.rectTransform.Fill(); UiMotion.Bob(mk, 5, .8f);
            goalArrow = Panel(flyLayer, "goal arrow", Yellow, Pointer, false).Dock(0, 0, .5f, .5f, 0, 0, 78, 78);
            KitImage(goalArrow, "quest_mark", 36).Middle(-8, 0, 36, 36);
            goalMarker.gameObject.SetActive(false); goalArrow.gameObject.SetActive(false);
            var rg = new GameObject("action ring"); ring = rg.AddComponent<SpriteRenderer>();
            ring.sprite = GroundRing; ring.color = Hex("ffe29b", .89f); ring.sortingOrder = 50;
            rg.transform.rotation = Quaternion.Euler(90, 0, 0); rg.SetActive(false);

            nightStrip = SubPanel(hudRoot, "fog strip", Color.white, true).rectTransform.Dock(.5f, 1, .5f, 1, -30, -20, 580, 96);
            KitImage(nightStrip, "moon", 40).TopL(16, 28, 40, 40);
            nightText = Label(nightStrip, "", FsMin, WoodDark, true, TextAlignmentOptions.Left);
            nightText.Pad(64, 6, 266, 6); nightText.lineSpacing = -5;
            var go = Button(nightStrip, "指路回飞艇", Yellow, WoodDark, FsMin, () =>
            { followShip = true; nightStrip.gameObject.SetActive(false); RefreshGoal(); });
            go.TopR(106, 4, 152, TouchMin);
            Button(nightStrip, "扎营", CreamDark, WoodDark, FsMin, () =>
            { nightStrip.gameObject.SetActive(false); CampHere(); }).TopR(10, 4, 88, TouchMin);
            nightStrip.gameObject.SetActive(false);
            if (session.S.player.area != "expedition") followShip = false;
            HomeArea.SeedPickRequested = OnSeedPickRequested;
            session.ItemGained += FlyToBag; RenderMinimap();
        }
        void OnSeedPickRequested(HomeArea home, Spot plot) { if (this) ShowSeedPicker(home, plot); }
        void CampHere()
        {
            if (session.Area is ExpeditionArea ex && Inventory.CountOf(session.S.inventory, "item_campfire") > 0) ex.PlaceCampfireNear();
            else Open("craft");
        }
        void SetDistance(string text)
        {
            if (goalChipText.text == text) return;
            goalChipText.text = text;
            goalChip.sizeDelta = new Vector2(Mathf.Clamp(goalChipText.GetPreferredValues(text).x + 28, 92, 302), 37);
        }
        void RefreshGoal()
        {
            var s = session.S;
            goal = Goals.Pick(s, followGoal);
            if (followShip && s.player.area == "expedition")
                goal = new GoalView { id = "ship", line = "guide", text = "起雾前回到飞艇", area = "expedition", place = "airship" };
            goalAt = null; goalHere = false;
            goalCard.gameObject.SetActive(goal != null);
            if (goal == null) { goalChip.gameObject.SetActive(false); return; }
            string prefix = Goals.LineNames.TryGetValue(goal.line, out var ln) && goal.line != "guide" ? ln + "：" : "目标：";
            goalText.text = prefix + goal.text + (goal.have >= 0 ? $"（{goal.have}/{goal.need}）" : "");
            var area = session.Area;
            if (goal.area == null || area == null || !session.player) { goalChip.gameObject.SetActive(false); return; }
            goalHere = goal.area == area.Id;
            string place = goalHere ? goal.place : Goals.Exit(area.Id, goal.area);
            if (place != null) goalAt = area.FindPlace(place, session.player.position);
            goalChipText.color = goalHere ? mintDistance : goldDistance;
            if (!goalHere)
            {
                SetDistance($"先去{Goals.AreaName(NextArea(area.Id, goal.area))} ›");
                goalChip.gameObject.SetActive(true);
            }
            else if (goalAt.HasValue)
            {
                var d = goalAt.Value - session.player.position;
                float dist = new Vector2(d.x, d.z).magnitude;
                if (dist > 2.5f) { SetDistance($"{Mathf.RoundToInt(dist)} 米 ›"); goalChip.gameObject.SetActive(true); }
                else goalChip.gameObject.SetActive(false);
            }
            else goalChip.gameObject.SetActive(false);
        }
        static string NextArea(string from, string to) => from == "home" ? to : "home";
        void UpdateGuide()
        {
            var cam = Camera.main;
            bool show = openPanel == null && session.Battle == null && goalAt.HasValue && cam && session.player;
            if (show)
            {
                var target = goalAt.Value; var d = target - session.player.position;
                float dist = new Vector2(d.x, d.z).magnitude;
                if (goalHere)
                {
                    if (dist > 2.5f) { SetDistance($"{Mathf.RoundToInt(dist)} 米 ›"); goalChip.gameObject.SetActive(true); }
                    else goalChip.gameObject.SetActive(false);
                }
                show = dist > 2.5f;
                if (show) PlaceMarker(cam, target + Vector3.up * 2.2f);
            }
            if (!show) { goalMarker.gameObject.SetActive(false); goalArrow.gameObject.SetActive(false); }
            bool on = openPanel == null && spot != null && spot.pos != Vector3.zero && spot.kind != "airship" && session.Battle == null;
            ring.gameObject.SetActive(on);
            if (on)
            {
                ring.transform.position = spot.pos + Vector3.up * .06f;
                ring.transform.localScale = Vector3.one * (1.5f + .065f * Mathf.Sin(Time.unscaledTime * 4));
            }
            if (nightStrip.gameObject.activeSelf && Time.unscaledTime > stripUntil) nightStrip.gameObject.SetActive(false);
            UpdateSeedPicker();
            toastRoot.anchoredPosition = new Vector2(0, nightStrip.gameObject.activeInHierarchy ? -118 : -22);
        }
        void PlaceMarker(Camera cam, Vector3 world)
        {
            var sp = cam.WorldToScreenPoint(world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(flyLayer, sp, null, out var local);
            var size = flyLayer.rect.size; local -= flyLayer.rect.min;
            if (sp.z < 0) local = size - local;
            const float inset = 103;
            bool inside = sp.z > 0 && local.x > inset && local.x < size.x - inset && local.y > inset && local.y < size.y - inset;
            goalMarker.gameObject.SetActive(inside); goalArrow.gameObject.SetActive(!inside);
            if (inside) { goalMarker.anchoredPosition = local; return; }
            var c = size * .5f; var d = local - c; if (d.sqrMagnitude < 1) d = Vector2.up;
            float t = Mathf.Min((c.x - inset) / Mathf.Max(.0001f, Mathf.Abs(d.x)), (c.y - inset) / Mathf.Max(.0001f, Mathf.Abs(d.y)));
            goalArrow.anchoredPosition = c + d * t;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            goalArrow.localEulerAngles = new Vector3(0, 0, angle); goalArrow.GetChild(0).localEulerAngles = new Vector3(0, 0, -angle);
        }
        void CheckFog()
        {
            var s = session.S;
            if (s.player.area != "expedition" || !(session.Area is ExpeditionArea ex) || !session.player) { clockText.color = WoodDark; return; }
            bool fog = Night.IsFoggy(s.clock);
            clockText.color = fog ? Hex("5e4b96") : s.clock >= 19 * 60 || s.clock < GameTime.DayStart ? goldDistance : WoodDark;
            if (warnedDay == s.day || fog || s.clock < 12 * 60 || session.Battle != null || openPanel != null) return;
            var ship = ex.FindPlace("airship", session.player.position) ?? session.player.position;
            float metres = Vector3.Distance(ship, session.player.position);
            float pace = mover ? mover.speed : 170f / 48;
            int walk = Mathf.CeilToInt(metres * 1.4f / Mathf.Max(.1f, pace) / Mathf.Max(.001f, (float)GameTime.MsPerGameMin / 1000f));
            if (s.clock < Mathf.Min(19 * 60, GameTime.NightStart - 30 - walk)) return;
            warnedDay = s.day;
            nightText.text = $"{GameTime.NightStart - s.clock} 分钟后起雾\n飞艇 {Mathf.RoundToInt(metres)} 米 · 约 {walk} 分钟";
            nightStrip.gameObject.SetActive(true); UiMotion.PopIn(nightStrip);
            stripUntil = Time.unscaledTime + 14; GameAudio.Play("open", .6f);
        }

        void FillGoals()
        {
            var s = session.S; var all = Goals.All(s);
            var b = NewBox("现在可以做", new Vector2(1180, Mathf.Min(916, 194 + Mathf.Max(1, all.Count) * 138)));
            var list = List(b, 108);
            if (all.Count == 0) { Label(list, "今天的事都做完了，随便逛逛吧", FsBody, Ink).rectTransform.sizeDelta = new Vector2(0, 100); return; }
            var cur = Goals.Pick(s, followGoal);
            foreach (var g in all)
            {
                bool on = cur != null && cur.id == g.id && !followShip;
                var row = SubPanel(list, "goal", on ? Hex("f4e9cc") : Color.white).rectTransform;
                row.sizeDelta = new Vector2(0, 122);
                Chip(row, Goals.LineNames[g.line], g.line == "daily" ? Sky : g.line == "town" ? Hex("d1dfc4") : Picked, 112, 50).TopL(16, 36, 112, 50);
                Label(row, g.text + (g.have >= 0 ? $"（{g.have}/{g.need}）" : ""), FsSub, Ink, false, TextAlignmentOptions.Left).Pad(147, 31, 228, 6);
                string where = g.area == null ? "在面板里做" : g.area == session.Area?.Id ? "就在这个岛" : "在" + Goals.AreaName(g.area);
                Label(row, where, FsMin, Muted, false, TextAlignmentOptions.Left).LowL(148, 5, 420, 37);
                if (g.area == null)
                {
                    var captured = g;
                    Button(row, "看看", Yellow, WoodDark, FsSub, () => OpenGoalPanel(captured)).TopR(16, 23, 184, 76);
                }
                else if (on) Label(row, "正在指路", FsMin, GrassDark, true).TopR(18, 33, 177, 56);
                else
                {
                    string id = g.id;
                    Button(row, "指路", Yellow, WoodDark, FsSub,
                        () => { followGoal = id; followShip = false; Close(); RefreshGoal(); }).TopR(16, 23, 184, 76);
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
        void FlyToBag(string itemId, Vector3 world)
        {
            var cam = Camera.main; var sprite = Icon(itemId);
            if (!cam || !bagCell || !sprite || openPanel != null) return;
            var sp = cam.WorldToScreenPoint(world + Vector3.up * .8f); if (sp.z < 0) return;
            bagCell.GetWorldCorners(bagCorners);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(flyLayer, sp, null, out var from);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(flyLayer,
                RectTransformUtility.WorldToScreenPoint(null, (bagCorners[0] + bagCorners[2]) * .5f), null, out var to);
            from -= flyLayer.rect.min; to -= flyLayer.rect.min;
            var r = KitGlyph(flyLayer, "fly " + itemId, sprite).Dock(0, 0, .5f, .5f, from.x, from.y, 76, 76);
            flying.Add((r, from, to, Time.unscaledTime + flying.Count * .07f));
        }
        void UpdateFlying()
        {
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                var (r, from, to, t0) = flying[i];
                if (!r) { flying.RemoveAt(i); continue; }
                float k = Mathf.Clamp01((Time.unscaledTime - t0) / .7f), e = Mathf.SmoothStep(0, 1, k);
                r.anchoredPosition = Vector2.Lerp(from, to, e) + Vector2.up * (300 * e * (1 - e));
                r.localScale = Vector3.one * (k < .12f ? Mathf.Lerp(.4f, 1.05f, k / .12f) : Mathf.Lerp(1.05f, .55f, k));
                if (k < 1) continue;
                Destroy(r.gameObject); flying.RemoveAt(i); bagPunch = Time.unscaledTime;
            }
            if (bagPunch >= 0)
            {
                float t = (Time.unscaledTime - bagPunch) / .23f;
                bagCell.localScale = Vector3.one * Mathf.Lerp(1.09f, 1, t);
                if (t >= 1) bagPunch = -9;
            }
        }
    }
}
